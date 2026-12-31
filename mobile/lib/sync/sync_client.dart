import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:http/http.dart' as http;

import '../api/api_contract.dart';
import '../data/local_store.dart';
import 'pull_page.dart';

enum SyncFailure {
  none,

  /// Mất mạng, timeout, 5xx, 408, 429: giữ Pending và thử lại lùi thời gian.
  network,

  /// 401: cần đăng nhập lại.
  auth,

  /// 4xx khác hoặc phản hồi sai định dạng: giữ Pending, báo lỗi.
  server,
}

class PushOutcome {
  int created = 0;
  int duplicate = 0;
  int rejected = 0;
  SyncFailure failure = SyncFailure.none;
  String? message;

  int get synced => created + duplicate;
  bool get ok => failure == SyncFailure.none;
}

class PullOutcome {
  int pages = 0;
  int upserted = 0;
  int deleted = 0;
  List<String> restrictedTypes = const [];
  SyncFailure failure = SyncFailure.none;
  String? message;

  bool get ok => failure == SyncFailure.none;
}

typedef TokenProvider = Future<String?> Function();

class SyncClient {
  SyncClient({
    String? baseUrl,
    String Function()? baseUrlProvider,
    required http.Client httpClient,
    required this.store,
    required this.tokenProvider,
    this.timeout = const Duration(seconds: 30),
  })  : assert(baseUrl != null || baseUrlProvider != null),
        _baseUrlProvider = baseUrlProvider ?? (() => baseUrl!),
        _http = httpClient;

  final String Function() _baseUrlProvider;
  String get baseUrl => _baseUrlProvider();
  final http.Client _http;
  final LocalStore store;
  final TokenProvider tokenProvider;
  final Duration timeout;

  Future<Map<String, String>> _headers() async {
    final token = await tokenProvider();
    return {
      'Content-Type': 'application/json',
      'Accept': 'application/json',
      if (token != null && token.isNotEmpty) 'Authorization': 'Bearer $token',
    };
  }

  SyncFailure? _failureForStatus(int code) {
    if (code >= 200 && code < 300) return null;
    if (code == 401) return SyncFailure.auth;
    if (code >= 500 || code == 408 || code == 429) return SyncFailure.network;
    return SyncFailure.server;
  }

  /// Lấy bytes ESC/POS (server trả base64) của phiếu đã đồng bộ. Trả null nếu không lấy được
  /// (mất mạng, lỗi, phản hồi sai): nơi gọi quay về dựng phiếu cục bộ.
  Future<Uint8List?> fetchReceipt(String serverId, {required int width, required bool noDiacritics}) async {
    final uri = ApiContract.buildUri(baseUrl, ApiContract.receiptPath(serverId), {
      ApiContract.receiptWidthParam: '$width',
      ApiContract.receiptCharsetParam:
          noDiacritics ? ApiContract.charsetNoDiacritics : ApiContract.charsetUnicode,
    });
    try {
      final res = await _http.get(uri, headers: await _headers()).timeout(timeout);
      if (res.statusCode != 200) return null;
      return decodeReceiptBody(utf8.decode(res.bodyBytes));
    } on Exception catch (_) {
      return null;
    }
  }

  /// Body là JSON WeighingTicketReceiptDto: {"lines":[...], "escPosBase64":"...", ...}.
  /// Chỉ đọc khoá `escPosBase64`; sai dạng thì trả null (nơi gọi dựng phiếu cục bộ).
  static Uint8List? decodeReceiptBody(String body) {
    try {
      final j = jsonDecode(body);
      if (j is! Map<String, dynamic>) return null;
      final v = j[ApiContract.receiptBase64Key];
      if (v is! String || v.isEmpty) return null;
      final bytes = base64.decode(v);
      return bytes.isEmpty ? null : Uint8List.fromList(bytes);
    } on FormatException catch (_) {
      return null;
    }
  }

  /// Đẩy toàn bộ outbox Pending (từng lô ≤ 200). Dừng ở lỗi đầu tiên.
  Future<PushOutcome> push() async {
    final out = PushOutcome();
    final uri = ApiContract.buildUri(baseUrl, ApiContract.pushPath);
    while (true) {
      final batch = await store.pendingOutbox(limit: ApiContract.maxPushBatch);
      if (batch.isEmpty) break;

      final body = jsonEncode({
        ApiContract.pushItemsKey: [
          for (final i in batch)
            {
              ApiContract.itemClientRequestIdKey: i.clientRequestId,
              ApiContract.itemTypeKey: i.type,
              ApiContract.itemPayloadKey: i.payload,
              ApiContract.itemClientCreatedAtKey: i.createdAt.toUtc().toIso8601String(),
            }
        ],
      });

      http.Response res;
      try {
        res = await _http.post(uri, headers: await _headers(), body: body).timeout(timeout);
      } on Exception catch (_) {
        out.failure = SyncFailure.network;
        out.message = 'Không kết nối được máy chủ';
        break;
      }

      final f = _failureForStatus(res.statusCode);
      if (f != null) {
        out.failure = f;
        out.message = 'Máy chủ trả mã ${res.statusCode}';
        break;
      }

      List<dynamic> results;
      try {
        final json = jsonDecode(utf8.decode(res.bodyBytes)) as Map<String, dynamic>;
        results = (json[ApiContract.resultsKey] as List<dynamic>?) ?? const [];
      } on Exception catch (_) {
        out.failure = SyncFailure.server;
        out.message = 'Phản hồi đồng bộ không hợp lệ';
        break;
      }

      final batchIds = {for (final i in batch) i.clientRequestId};
      var progress = 0;
      for (final r in results) {
        if (r is! Map<String, dynamic>) continue;
        final id = r[ApiContract.resultClientRequestIdKey]?.toString();
        if (id == null || !batchIds.contains(id)) continue;
        switch (r[ApiContract.resultStatusKey]) {
          case ApiContract.statusCreated:
            await store.markSynced(id, r[ApiContract.resultServerIdKey]?.toString());
            if (r[ApiContract.resultCashOverKey] == true) {
              await store.setState('${ApiContract.stateCashWarnPrefix}$id', '1');
            }
            out.created++;
            progress++;
          case ApiContract.statusDuplicate:
            await store.markSynced(id, r[ApiContract.resultServerIdKey]?.toString());
            out.duplicate++;
            progress++;
          case ApiContract.statusRejected:
            final msg = (r[ApiContract.resultErrorMessageKey] ?? r[ApiContract.resultErrorCodeKey] ?? 'Bị từ chối')
                .toString();
            await store.markRejected(id, msg);
            out.rejected++;
            progress++;
        }
      }

      if (progress == 0) {
        // Server không xử lý được bản ghi nào: tránh vòng lặp vô hạn.
        out.failure = SyncFailure.server;
        out.message = 'Máy chủ không xác nhận phiếu nào';
        break;
      }
    }
    return out;
  }

  /// Kéo dữ liệu tham chiếu, lặp tới hết hasMore, áp tombstone, lưu serverTime sau mỗi trang.
  Future<PullOutcome> pull() async {
    final out = PullOutcome();
    var since = await store.getLastPullServerTime();
    if (since != null && since.isEmpty) since = null; // đã reset khi đổi tài khoản
    const maxPages = 1000;

    while (out.pages < maxPages) {
      final uri = ApiContract.buildUri(baseUrl, ApiContract.pullPath, {
        ApiContract.pullSinceParam: ?since,
        ApiContract.pullTakeParam: '${ApiContract.pullTake}',
      });

      http.Response res;
      try {
        res = await _http.get(uri, headers: await _headers()).timeout(timeout);
      } on Exception catch (_) {
        out.failure = SyncFailure.network;
        out.message = 'Không kết nối được máy chủ';
        break;
      }

      final f = _failureForStatus(res.statusCode);
      if (f != null) {
        out.failure = f;
        out.message = 'Máy chủ trả mã ${res.statusCode}';
        break;
      }

      PullPage page;
      try {
        page = PullPage.fromJson(jsonDecode(utf8.decode(res.bodyBytes)) as Map<String, dynamic>);
      } on Exception catch (_) {
        out.failure = SyncFailure.server;
        out.message = 'Phản hồi đồng bộ không hợp lệ';
        break;
      }

      for (final e in page.rows.entries) {
        await store.upsertReference(e.key, e.value);
        out.upserted += e.value.length;
      }

      final tombstones = <String, List<String>>{};
      for (final d in page.deleted) {
        tombstones.putIfAbsent(d.table, () => []).add(d.id);
      }
      for (final e in tombstones.entries) {
        await store.deleteReference(e.key, e.value);
        out.deleted += e.value.length;
      }
      out.restrictedTypes = page.restrictedTypes;
      final threshold = page.nonCashThresholdVnd;
      if (threshold != null) {
        await store.setState(ApiContract.stateNonCashThreshold, '$threshold');
      }

      out.pages++;
      // Mốc kế tiếp: nextSince; thiếu thì dùng serverTime.
      final next = page.nextSince ?? page.serverTime;
      if (next != null) {
        await store.setLastPullServerTime(next);
      }
      if (!page.hasMore) break;
      if (next == null || next == since) {
        // Còn trang nhưng mốc không tiến: dừng để khỏi lặp vô hạn.
        out.failure = SyncFailure.server;
        out.message = 'Mốc nextSince không tiến khi còn trang tiếp';
        break;
      }
      since = next;
    }
    return out;
  }
}
