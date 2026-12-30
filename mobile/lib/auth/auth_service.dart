import 'dart:convert';

import 'package:http/http.dart' as http;
import 'package:shared_preferences/shared_preferences.dart';

import '../api/api_contract.dart';
import 'server_config.dart';
import 'token_store.dart';

class AuthException implements Exception {
  AuthException(this.message);
  final String message;
  @override
  String toString() => message;
}

/// Đăng nhập password grant (client công khai Arily_Mobile, không client_secret) và refresh token.
/// Token lưu trong [TokenStore] (Keystore/Keychain); địa chỉ máy chủ và tên đăng nhập
/// (không nhạy cảm) lưu ở shared_preferences. Gọi [init] một lần trước khi dùng.
/// Không bao giờ log token / mật khẩu.
class AuthService {
  AuthService(this._prefs, this._tokens, this._http, {String? defaultBaseUrl})
      : defaultBaseUrl = defaultBaseUrl ?? ServerConfig.defaultBaseUrl;

  /// Địa chỉ mặc định của bản build (dart-define ARILY_API_BASE_URL hoặc local).
  final String defaultBaseUrl;
  final SharedPreferences _prefs;
  final TokenStore _tokens;
  final http.Client _http;

  static const _kBaseUrl = 'baseUrl';
  static const _kToken = 'accessToken';
  static const _kRefresh = 'refreshToken';
  static const _kUser = 'userName';

  String? _accessToken;
  String? _refreshToken;

  /// Đọc token từ secure storage vào bộ nhớ. Nếu shared_preferences còn token bản cũ
  /// (chưa mã hoá) thì chuyển sang secure storage rồi xoá khỏi prefs (chạy một lần).
  Future<void> init() async {
    final legacyAccess = _prefs.getString(_kToken);
    final legacyRefresh = _prefs.getString(_kRefresh);
    if (legacyAccess != null || legacyRefresh != null) {
      if (legacyAccess != null && legacyAccess.isNotEmpty && (await _tokens.read(_kToken)) == null) {
        await _tokens.write(_kToken, legacyAccess);
      }
      if (legacyRefresh != null && legacyRefresh.isNotEmpty && (await _tokens.read(_kRefresh)) == null) {
        await _tokens.write(_kRefresh, legacyRefresh);
      }
      // Chỉ xoá khỏi prefs sau khi đã ghi xong vào secure storage.
      await _prefs.remove(_kToken);
      await _prefs.remove(_kRefresh);
    }
    _accessToken = await _tokens.read(_kToken);
    _refreshToken = await _tokens.read(_kRefresh);
  }

  /// URL người dùng đã lưu ở mục Nâng cao (null nếu đang dùng mặc định).
  String? get savedBaseUrl {
    final v = _prefs.getString(_kBaseUrl);
    return (v == null || v.trim().isEmpty) ? null : v;
  }

  /// URL đang dùng: đã lưu > mặc định của bản build.
  String get baseUrl => savedBaseUrl ?? defaultBaseUrl;

  /// Xoá URL tuỳ chỉnh, quay về mặc định.
  Future<void> resetBaseUrl() async {
    await _prefs.remove(_kBaseUrl);
  }

  /// http.Client dùng chung (RestClient gọi API online).
  http.Client get httpClient => _http;
  String? get accessToken => _accessToken;
  String? get refreshToken => _refreshToken;
  String? get userName => _prefs.getString(_kUser);
  bool get isLoggedIn => (accessToken ?? '').isNotEmpty && baseUrl.isNotEmpty;
  bool get canRefresh => (refreshToken ?? '').isNotEmpty && baseUrl.isNotEmpty;

  Future<String?> tokenProvider() async => accessToken;

  Future<http.Response> _postToken(String baseUrl, Map<String, String> form) async {
    final uri = ApiContract.buildUri(baseUrl, ApiContract.tokenPath);
    return _http.post(uri, body: form).timeout(const Duration(seconds: 30));
  }

  Map<String, dynamic>? _decode(http.Response res) {
    try {
      return jsonDecode(utf8.decode(res.bodyBytes)) as Map<String, dynamic>;
    } on Exception catch (_) {
      return null;
    }
  }

  Future<void> login({
    required String baseUrl,
    required String userName,
    required String password,
  }) async {
    final parsed = Uri.tryParse(baseUrl.trim());
    if (parsed == null || !(parsed.isScheme('http') || parsed.isScheme('https')) || parsed.host.isEmpty) {
      throw AuthException('Địa chỉ máy chủ chưa đúng, ví dụ: https://arily.vn');
    }
    http.Response res;
    try {
      res = await _postToken(baseUrl, {
        'grant_type': ApiContract.grantPassword,
        'client_id': ApiContract.clientId,
        'username': userName,
        'password': password,
        'scope': ApiContract.scope,
      });
    } on Exception catch (_) {
      throw AuthException('Không kết nối được máy chủ. Cần có mạng để đăng nhập lần đầu.');
    }
    if (res.statusCode != 200) {
      throw AuthException(res.statusCode == 400 || res.statusCode == 401
          ? 'Sai tài khoản hoặc mật khẩu'
          : 'Đăng nhập thất bại (mã ${res.statusCode})');
    }
    final json = _decode(res);
    final token = json?[ApiContract.tokenAccessTokenKey] as String?;
    if (token == null || token.isEmpty) {
      throw AuthException('Máy chủ không trả token');
    }
    // Trùng mặc định thì không lưu, để bản build sau đổi mặc định vẫn có hiệu lực.
    if (_sameUrl(baseUrl, defaultBaseUrl)) {
      await _prefs.remove(_kBaseUrl);
    } else {
      await _prefs.setString(_kBaseUrl, baseUrl.trim());
    }
    await _setAccess(token);
    final refresh = json?[ApiContract.tokenRefreshTokenKey] as String?;
    if (refresh != null && refresh.isNotEmpty) {
      await _setRefresh(refresh);
    } else {
      await _clearRefresh();
    }
    await _prefs.setString(_kUser, userName);
  }

  /// Đổi refresh_token lấy access token mới. Trả true nếu thành công.
  /// Refresh bị từ chối (400/401) thì xoá token, buộc đăng nhập lại; lỗi mạng giữ nguyên.
  Future<bool> refresh() async {
    final base = baseUrl;
    final rt = refreshToken;
    if (base.isEmpty || rt == null || rt.isEmpty) return false;
    http.Response res;
    try {
      res = await _postToken(base, {
        'grant_type': ApiContract.grantRefresh,
        'client_id': ApiContract.clientId,
        'refresh_token': rt,
      });
    } on Exception catch (_) {
      return false;
    }
    if (res.statusCode == 400 || res.statusCode == 401) {
      await logout();
      return false;
    }
    if (res.statusCode != 200) return false;
    final json = _decode(res);
    final token = json?[ApiContract.tokenAccessTokenKey] as String?;
    if (token == null || token.isEmpty) return false;
    await _setAccess(token);
    final newRefresh = json?[ApiContract.tokenRefreshTokenKey] as String?;
    if (newRefresh != null && newRefresh.isNotEmpty) {
      await _setRefresh(newRefresh);
    }
    return true;
  }

  /// Xoá token, giữ địa chỉ máy chủ. Dữ liệu outbox không bị xoá.
  Future<void> logout() async {
    _accessToken = null;
    _refreshToken = null;
    await _tokens.delete(_kToken);
    await _tokens.delete(_kRefresh);
  }

  static bool _sameUrl(String a, String b) =>
      a.trim().replaceAll(RegExp(r'/+$'), '') == b.trim().replaceAll(RegExp(r'/+$'), '');

  Future<void> _setAccess(String v) async {
    await _tokens.write(_kToken, v);
    _accessToken = v;
  }

  Future<void> _setRefresh(String v) async {
    await _tokens.write(_kRefresh, v);
    _refreshToken = v;
  }

  Future<void> _clearRefresh() async {
    await _tokens.delete(_kRefresh);
    _refreshToken = null;
  }
}
