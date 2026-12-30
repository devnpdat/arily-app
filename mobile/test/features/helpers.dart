import 'dart:convert';

import 'package:arily_mobile/api/rest_client.dart';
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

  late final client = RestClient(
    baseUrlProvider: () => 'https://test.arily.vn/',
    httpClient: MockClient((req) async {
      requests.add(req);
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

/// Body phân trang ABP.
Map<String, Object?> paged(List<Map<String, Object?>> items) => {'items': items, 'totalCount': items.length};
