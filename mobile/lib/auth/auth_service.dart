import 'dart:convert';

import 'package:flutter/foundation.dart';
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
  /// [isRelease] mặc định = kReleaseMode; test truyền vào để giả lập bản release.
  AuthService(this._prefs, this._tokens, this._http, {String? defaultBaseUrl, bool? isRelease})
      : defaultBaseUrl = defaultBaseUrl ??
            ServerConfig.resolveDefault(ServerConfig.defineValue, isRelease: isRelease ?? kReleaseMode),
        requireHttps = isRelease ?? kReleaseMode;

  /// Địa chỉ mặc định của bản build (dart-define ARILY_API_BASE_URL; debug thì local).
  /// null = bản release build thiếu dart-define, người dùng phải tự nhập.
  final String? defaultBaseUrl;

  /// true (mặc định ở release) = chỉ nhận địa chỉ https.
  final bool requireHttps;
  final SharedPreferences _prefs;
  final TokenStore _tokens;
  final http.Client _http;

  static const _kBaseUrl = 'baseUrl';
  static const _kToken = 'accessToken';
  static const _kRefresh = 'refreshToken';
  static const _kUser = 'userName';
  static const _kOwnerUser = 'outboxOwnerUser';
  static const _kOwnerBaseUrl = 'outboxOwnerBaseUrl';

  String? _accessToken;
  String? _refreshToken;
  Future<bool>? _refreshing;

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

  /// URL đang dùng: đã lưu > mặc định của bản build; rỗng nếu chưa có cả hai.
  String get baseUrl => savedBaseUrl ?? defaultBaseUrl ?? '';

  /// Tài khoản + máy chủ sở hữu outbox / cache trên máy (đăng nhập thành công gần nhất).
  /// Máy cài bản cũ chưa có khoá riêng thì lấy tên đăng nhập + URL đang lưu.
  ({String user, String baseUrl})? get outboxOwner {
    final u = _prefs.getString(_kOwnerUser) ?? _prefs.getString(_kUser);
    if (u == null || u.isEmpty) return null;
    return (user: u, baseUrl: _prefs.getString(_kOwnerBaseUrl) ?? baseUrl);
  }

  Future<void> setOutboxOwner(String user, String baseUrl) async {
    await _prefs.setString(_kOwnerUser, user);
    await _prefs.setString(_kOwnerBaseUrl, baseUrl.trim());
  }

  /// Cùng tài khoản và cùng máy chủ (bỏ hoa/thường, khoảng trắng, '/' cuối).
  static bool sameAccount(String userA, String urlA, String userB, String urlB) =>
      userA.trim().toLowerCase() == userB.trim().toLowerCase() &&
      _normUrl(urlA).toLowerCase() == _normUrl(urlB).toLowerCase();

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
    if (requireHttps && !parsed.isScheme('https')) {
      throw AuthException('Địa chỉ máy chủ phải dùng https');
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
    final def = defaultBaseUrl;
    if (def != null && _sameUrl(baseUrl, def)) {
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
  /// Single-flight: các lượt gọi trùng lúc (SyncRunner + RestClient) dùng chung một request,
  /// tránh gửi cùng một refresh_token hai lần khi server xoay vòng token.
  Future<bool> refresh() {
    return _refreshing ??= _refreshOnce().whenComplete(() => _refreshing = null);
  }

  /// Refresh bị từ chối (400/401) thì xoá token, buộc đăng nhập lại — trừ khi refresh token
  /// đang lưu đã khác token vừa gửi (đã đăng nhập lại / lượt khác đã đổi). Lỗi mạng giữ nguyên.
  Future<bool> _refreshOnce() async {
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
      if (_refreshToken == rt) await logout();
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

  static String _normUrl(String s) => s.trim().replaceAll(RegExp(r'/+$'), '');

  static bool _sameUrl(String a, String b) => _normUrl(a) == _normUrl(b);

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
