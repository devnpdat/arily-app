import 'dart:convert';

import 'package:arily_mobile/api/rest_client.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

void main() {
  RestClient make(Future<http.Response> Function(http.Request) h, {Future<bool> Function()? refresh, String token = 't1'}) =>
      RestClient(
        baseUrlProvider: () => 'https://x.test/',
        httpClient: MockClient(h),
        tokenProvider: () async => token,
        refreshToken: refresh,
      );

  test('getPaged gửi SkipCount/MaxResultCount, đọc items/totalCount', () async {
    late Uri seen;
    final c = make((r) async {
      seen = r.url;
      expect(r.headers['Authorization'], 'Bearer t1');
      return http.Response(jsonEncode({'items': [{'id': 'a'}], 'totalCount': 7}), 200);
    });
    final p = await c.getPaged('api/app/farmers', query: {'Filter': 'An', 'Empty': ''}, take: 20);
    expect(p.items.single['id'], 'a');
    expect(p.totalCount, 7);
    expect(seen.queryParameters, {'Filter': 'An', 'SkipCount': '0', 'MaxResultCount': '20'});
  });

  test('path có / đầu vẫn giữ đường dẫn con của baseUrl', () {
    final c = RestClient(
        baseUrlProvider: () => 'https://x.test/arily/',
        httpClient: MockClient((r) async => http.Response('', 200)),
        tokenProvider: () async => null);
    expect(c.uri('/api/app/farmers').toString(), 'https://x.test/arily/api/app/farmers');
  });

  test('lỗi ABP trả message tiếng Việt từ server', () async {
    final c = make((r) async => http.Response.bytes(
        utf8.encode(jsonEncode({'error': {'message': 'Nông dân đã tồn tại'}})), 403));
    expect(() => c.post('api/app/farmers', {}),
        throwsA(isA<ApiException>().having((e) => e.message, 'message', 'Nông dân đã tồn tại')));
  });

  test('401 thì refresh 1 lần rồi gọi lại', () async {
    var calls = 0;
    final c = make((r) async => ++calls == 1 ? http.Response('', 401) : http.Response('{"ok":true}', 200),
        refresh: () async => true);
    expect(await c.getMap('api/x'), {'ok': true});
    expect(calls, 2);
  });

  test('mất mạng → ApiException isNetwork', () async {
    final c = make((r) async => throw http.ClientException('down'));
    expect(() => c.get('api/x'), throwsA(isA<ApiException>().having((e) => e.isNetwork, 'isNetwork', true)));
  });
}
