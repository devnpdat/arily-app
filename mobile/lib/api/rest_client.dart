import 'dart:async';
import 'dart:convert';

import 'package:http/http.dart' as http;

import 'api_contract.dart';

/// Lỗi gọi API, [message] là câu tiếng Việt hiển thị thẳng cho người dùng.
class ApiException implements Exception {
  ApiException(this.message, {this.statusCode});
  final String message;
  final int? statusCode;
  bool get isNetwork => statusCode == null;
  @override
  String toString() => message;
}

/// Kết quả phân trang kiểu ABP: {"items": [...], "totalCount": n}.
class PagedResult {
  PagedResult(this.items, this.totalCount);
  final List<Map<String, dynamic>> items;
  final int totalCount;
}

/// Client REST cho các màn online (nông dân, công nợ, kho, bán hàng, báo cáo...).
/// Phiếu cân / tạm ứng offline vẫn đi qua SyncClient, không qua đây.
///
/// - Tự gắn Bearer token; gặp 401 thì refresh 1 lần rồi gọi lại.
/// - Lỗi ABP {"error":{"message":"..."}} → ApiException(message) để hiện thẳng.
/// - Không log body / token / SĐT.
class RestClient {
  RestClient({
    required String Function() baseUrlProvider,
    required http.Client httpClient,
    required Future<String?> Function() tokenProvider,
    Future<bool> Function()? refreshToken,
    this.timeout = const Duration(seconds: 30),
  })  : _baseUrl = baseUrlProvider,
        _http = httpClient,
        _token = tokenProvider,
        _refresh = refreshToken;

  final String Function() _baseUrl;
  final http.Client _http;
  final Future<String?> Function() _token;
  final Future<bool> Function()? _refresh;
  final Duration timeout;

  static const writeTimeoutMessage =
      'Máy chủ phản hồi chậm — có thể đã lưu. Tải lại danh sách để kiểm tra trước khi lưu lại.';

  Future<Map<String, String>> _headers() async {
    final t = await _token();
    return {
      'Content-Type': 'application/json',
      'Accept': 'application/json',
      'Accept-Language': 'vi',
      if (t != null && t.isNotEmpty) 'Authorization': 'Bearer $t',
    };
  }

  Uri uri(String path, [Map<String, Object?>? query]) {
    final q = <String, String>{
      for (final e in (query ?? const <String, Object?>{}).entries)
        if (e.value != null && '${e.value}'.isNotEmpty) e.key: '${e.value}',
    };
    // Bỏ '/' đầu để không mất đường dẫn con của baseUrl (vd https://x.vn/arily/).
    final rel = path.startsWith('/') ? path.substring(1) : path;
    return ApiContract.buildUri(_baseUrl(), rel, q);
  }

  Future<http.Response> _send(String method, Uri u, Object? body) async {
    Future<http.Response> once() async {
      final h = await _headers();
      final encoded = body == null ? null : jsonEncode(body);
      final f = switch (method) {
        'GET' => _http.get(u, headers: h),
        'POST' => _http.post(u, headers: h, body: encoded),
        'PUT' => _http.put(u, headers: h, body: encoded),
        'DELETE' => _http.delete(u, headers: h),
        _ => throw ArgumentError(method),
      };
      return f.timeout(timeout);
    }

    http.Response res;
    try {
      res = await once();
      if (res.statusCode == 401 && _refresh != null && await _refresh()) {
        res = await once();
      }
    } on TimeoutException catch (_) {
      // POST/PUT có thể đã ghi xong phía server: không xui người dùng bấm lưu lại ngay (W-18 #4).
      if (method == 'POST' || method == 'PUT') throw ApiException(writeTimeoutMessage);
      throw ApiException('Máy chủ phản hồi chậm, thử lại sau');
    } on Exception catch (_) {
      throw ApiException('Không kết nối được máy chủ. Kiểm tra mạng rồi thử lại');
    }
    if (res.statusCode >= 200 && res.statusCode < 300) return res;
    throw ApiException(_errorMessage(res), statusCode: res.statusCode);
  }

  static String _errorMessage(http.Response res) {
    try {
      final j = jsonDecode(utf8.decode(res.bodyBytes));
      if (j is Map && j['error'] is Map) {
        final e = j['error'] as Map;
        final msg = e['message'];
        final details = e['details'];
        if (msg is String && msg.isNotEmpty) {
          return details is String && details.isNotEmpty ? '$msg\n$details' : msg;
        }
      }
    } on FormatException catch (_) {}
    return switch (res.statusCode) {
      401 => 'Phiên đăng nhập hết hạn, đăng nhập lại',
      403 => 'Tài khoản không có quyền làm việc này',
      404 => 'Không tìm thấy dữ liệu',
      >= 500 => 'Máy chủ đang lỗi, thử lại sau',
      _ => 'Yêu cầu không hợp lệ (mã ${res.statusCode})',
    };
  }

  static Object? _decode(http.Response res) {
    if (res.bodyBytes.isEmpty) return null;
    try {
      return jsonDecode(utf8.decode(res.bodyBytes));
    } on FormatException catch (_) {
      return null;
    }
  }

  Future<Object?> get(String path, [Map<String, Object?>? query]) async =>
      _decode(await _send('GET', uri(path, query), null));

  Future<Map<String, dynamic>> getMap(String path, [Map<String, Object?>? query]) async {
    final j = await get(path, query);
    if (j is Map<String, dynamic>) return j;
    throw ApiException('Máy chủ trả dữ liệu sai định dạng');
  }

  /// GET danh sách phân trang ABP. [query] thêm filter riêng; mặc định 50 dòng đầu.
  Future<PagedResult> getPaged(String path,
      {Map<String, Object?>? query, int skip = 0, int take = 50, String? sorting}) async {
    final j = await get(path, {
      ...?query,
      'SkipCount': skip,
      'MaxResultCount': take,
      'Sorting': sorting,
    });
    if (j is Map<String, dynamic> && j['items'] is List) {
      final items = (j['items'] as List).whereType<Map<String, dynamic>>().toList();
      return PagedResult(items, (j['totalCount'] as num?)?.toInt() ?? items.length);
    }
    if (j is List) {
      final items = j.whereType<Map<String, dynamic>>().toList();
      return PagedResult(items, items.length);
    }
    throw ApiException('Máy chủ trả dữ liệu sai định dạng');
  }

  Future<Object?> post(String path, [Object? body, Map<String, Object?>? query]) async =>
      _decode(await _send('POST', uri(path, query), body ?? const <String, Object?>{}));

  Future<Object?> put(String path, [Object? body]) async =>
      _decode(await _send('PUT', uri(path), body ?? const <String, Object?>{}));

  Future<void> delete(String path) async {
    await _send('DELETE', uri(path), null);
  }
}
