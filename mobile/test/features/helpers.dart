import 'dart:convert';

import 'package:arily_mobile/api/rest_client.dart';
import 'package:arily_mobile/auth/auth_service.dart';
import 'package:arily_mobile/auth/token_store.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/receipt/receipt_printer.dart';
import 'package:arily_mobile/state/app_state.dart';
import 'package:arily_mobile/sync/sync_client.dart';
import 'package:arily_mobile/sync/sync_runner.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:flutter/material.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:provider/provider.dart';

/// Backend giả cho widget test: [routes] khoá "METHOD /path" (không query) → (status, body).
/// Mọi request lưu vào [requests] để assert body/query.
class FakeApi {
  FakeApi(this.routes);
  final Map<String, (int, Object?) Function(http.Request req)> routes;
  final requests = <http.Request>[];

  /// true = mọi request ném lỗi kết nối (giả lập mất mạng).
  bool offline = false;

  late final client = RestClient(
    baseUrlProvider: () => 'https://test.arily.vn/',
    httpClient: MockClient((req) async {
      requests.add(req);
      if (offline) throw http.ClientException('mất mạng');
      final key = '${req.method} ${req.url.path}';
      final h = routes[key];
      if (h == null) {
        return http.Response(jsonEncode({'error': {'message': 'Không có route giả: $key'}}), 404,
            headers: {'content-type': 'application/json; charset=utf-8'});
      }
      final (status, body) = h(req);
      return http.Response.bytes(utf8.encode(body == null ? '' : jsonEncode(body)), status,
          headers: {'content-type': 'application/json; charset=utf-8'});
    }),
    tokenProvider: () async => 'test-token',
  );

  /// Request cuối cùng tới "METHOD /path".
  http.Request last(String method, String path) =>
      requests.lastWhere((r) => r.method == method && r.url.path == path);

  Map<String, dynamic> lastBody(String method, String path) =>
      jsonDecode(last(method, path).body) as Map<String, dynamic>;
}

/// Bọc màn hình với RestClient giả + MaterialApp.
Widget wrap(FakeApi api, Widget child) => Provider<RestClient>.value(
      value: api.client,
      child: MaterialApp(home: child),
    );

/// AppState thật chạy trên InMemoryLocalStore, chưa đăng nhập nên không tự đồng bộ; không gọi init().
Future<AppState> makeAppState({InMemoryLocalStore? store}) async {
  SharedPreferences.setMockInitialValues({});
  final prefs = await SharedPreferences.getInstance();
  final mock = MockClient((_) async => http.Response('{}', 500));
  final auth = AuthService(prefs, InMemoryTokenStore(), mock, defaultBaseUrl: 'https://test.arily.vn/');
  await auth.init();
  final st = store ?? InMemoryLocalStore();
  final client = SyncClient(
    baseUrlProvider: () => auth.baseUrl,
    httpClient: mock,
    store: st,
    tokenProvider: auth.tokenProvider,
  );
  return AppState(store: st, auth: auth, runner: SyncRunner(client), printer: FakeReceiptPrinter());
}

/// Như [wrap] nhưng có thêm AppState (màn công nợ, trả tiền).
Widget wrapWithState(FakeApi api, AppState state, Widget child) => MultiProvider(
      providers: [
        Provider<RestClient>.value(value: api.client),
        ChangeNotifierProvider<AppState>.value(value: state),
      ],
      child: MaterialApp(home: child),
    );

/// Body phân trang ABP.
Map<String, Object?> paged(List<Map<String, Object?>> items) => {'items': items, 'totalCount': items.length};
