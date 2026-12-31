import 'dart:async';
import 'dart:convert';

import 'package:arily_mobile/api/api_contract.dart';
import 'package:arily_mobile/api/rest_client.dart';
import 'package:arily_mobile/auth/auth_service.dart';
import 'package:arily_mobile/auth/token_store.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/data/models.dart';
import 'package:arily_mobile/receipt/receipt_printer.dart';
import 'package:arily_mobile/state/app_state.dart';
import 'package:arily_mobile/sync/sync_client.dart';
import 'package:arily_mobile/sync/sync_runner.dart';
import 'package:arily_mobile/ui/login_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:provider/provider.dart';
import 'package:shared_preferences/shared_preferences.dart';

http.Response _json(Object body, [int status = 200]) =>
    http.Response(jsonEncode(body), status, headers: {'content-type': 'application/json'});

/// Server token giả: login trả t/r; ghi lại mọi request /connect/token.
Future<({AuthService auth, AppState state, InMemoryLocalStore store, List<http.Request> calls})> _setup(
    {Map<String, Object> prefs = const {}}) async {
  SharedPreferences.setMockInitialValues(prefs);
  final p = await SharedPreferences.getInstance();
  final calls = <http.Request>[];
  final mock = MockClient((req) async {
    calls.add(req);
    if (req.url.path.endsWith('connect/token')) return _json({'access_token': 't', 'refresh_token': 'r'});
    return http.Response('{}', 500);
  });
  final auth = AuthService(p, InMemoryTokenStore(), mock, defaultBaseUrl: 'https://a.test/');
  await auth.init();
  final store = InMemoryLocalStore();
  final client = SyncClient(
      baseUrlProvider: () => auth.baseUrl, httpClient: mock, store: store, tokenProvider: auth.tokenProvider);
  final state = AppState(store: store, auth: auth, runner: SyncRunner(client), printer: FakeReceiptPrinter());
  return (auth: auth, state: state, store: store, calls: calls);
}

OutboxItem _pending(String id) => OutboxItem(
      clientRequestId: id,
      type: ApiContract.typeWeighingTicket,
      payloadJson: '{}',
      createdAt: DateTime.utc(2026, 12, 31),
    );

void main() {
  group('Finding 1: đổi tài khoản / máy chủ', () {
    test('còn phiếu Pending của tài khoản cũ → chặn đăng nhập, không gửi mật khẩu', () async {
      final h = await _setup();
      await h.state.login('https://a.test/', 'an', 'p');
      await h.store.insertOutbox(_pending('x1'));
      await h.store.insertOutbox(_pending('x2'));
      await h.state.logout();
      h.calls.clear();

      await expectLater(
        h.state.login('https://a.test/', 'binh', 'p'),
        throwsA(isA<AuthException>().having((e) => e.message, 'message',
            'Máy còn 2 phiếu chưa gửi của tài khoản an. Đăng nhập lại tài khoản đó để gửi trước.')),
      );
      expect(h.calls.where((r) => r.url.path.endsWith('connect/token')), isEmpty);
      expect(h.auth.isLoggedIn, isFalse);
      expect(h.auth.outboxOwner?.user, 'an');

      // Đổi máy chủ cũng bị chặn như vậy.
      await expectLater(h.state.login('https://b.test/', 'an', 'p'), throwsA(isA<AuthException>()));
      // Đúng tài khoản cũ thì vẫn đăng nhập được.
      await h.state.login('https://a.test/', 'AN', 'p');
      expect(h.auth.isLoggedIn, isTrue);
    });

    test('không còn Pending → xoá cache tham chiếu, công nợ và lastPullServerTime', () async {
      final h = await _setup();
      await h.state.login('https://a.test/', 'an', 'p');
      await h.store.upsertReference(ApiContract.tFarmers, [
        {'id': 'f1', 'fullName': 'Nông dân A', 'isActive': true}
      ]);
      await h.store.upsertReference(ApiContract.tPurchaseOrders, [
        {'id': 'o1'}
      ]);
      await h.store.setLastPullServerTime('2026-12-30T00:00:00Z');
      await h.store.setState(ApiContract.stateDebtBalances, '{"total":1}');
      await h.store.setState(ApiContract.stateDebtLedger('f1'), '{"rows":[]}');
      await h.store.insertOutbox(_pending('x1'));
      await h.store.markSynced('x1', 's1');
      await h.state.logout();

      await h.state.login('https://b.test/', 'binh', 'p');

      expect(await h.store.listReference(ApiContract.tFarmers), isEmpty);
      expect(await h.store.listReference(ApiContract.tPurchaseOrders), isEmpty);
      expect(await h.store.getLastPullServerTime(), anyOf(isNull, isEmpty));
      expect(await h.store.getState(ApiContract.stateDebtBalances), anyOf(isNull, isEmpty));
      expect(await h.store.getState(ApiContract.stateDebtLedger('f1')), anyOf(isNull, isEmpty));
      expect(h.state.farmers, isEmpty);
      expect(h.auth.outboxOwner, (user: 'binh', baseUrl: 'https://b.test/'));
    });

    test('cùng tài khoản đăng nhập lại → giữ cache', () async {
      final h = await _setup();
      await h.state.login('https://a.test/', 'an', 'p');
      await h.store.upsertReference(ApiContract.tFarmers, [
        {'id': 'f1', 'fullName': 'A', 'isActive': true}
      ]);
      await h.store.setLastPullServerTime('2026-12-30T00:00:00Z');
      await h.state.logout();
      await h.state.login('https://a.test', 'an', 'p');
      expect(await h.store.listReference(ApiContract.tFarmers), hasLength(1));
      expect(await h.store.getLastPullServerTime(), '2026-12-30T00:00:00Z');
    });
  });

  group('Finding 2: refresh single-flight', () {
    test('2 lượt song song chỉ gửi 1 request; server từ chối lượt thừa cũng không logout', () async {
      SharedPreferences.setMockInitialValues({});
      final p = await SharedPreferences.getInstance();
      final tokens = InMemoryTokenStore();
      await tokens.write('accessToken', 'old-a');
      await tokens.write('refreshToken', 'r1');
      final gate = Completer<void>();
      var n = 0;
      final mock = MockClient((req) async {
        n++;
        // Server xoay vòng: r1 chỉ dùng được 1 lần.
        if (req.bodyFields['refresh_token'] != 'r1' || n > 1) return _json({'error': 'invalid_grant'}, 400);
        await gate.future;
        return _json({'access_token': 'new-a', 'refresh_token': 'r2'});
      });
      final auth = AuthService(p, tokens, mock, defaultBaseUrl: 'https://a.test/');
      await auth.init();

      final f1 = auth.refresh();
      final f2 = auth.refresh();
      gate.complete();
      expect(await Future.wait([f1, f2]), [true, true]);
      expect(n, 1);
      expect(auth.accessToken, 'new-a');
      expect(auth.refreshToken, 'r2');
      expect(auth.isLoggedIn, isTrue);
    });

    test('refresh bị 400 nhưng token đang lưu đã đổi (lượt khác/đăng nhập lại) → không logout', () async {
      SharedPreferences.setMockInitialValues({});
      final p = await SharedPreferences.getInstance();
      final tokens = InMemoryTokenStore();
      await tokens.write('accessToken', 'a');
      await tokens.write('refreshToken', 'r1');
      final gate = Completer<void>();
      late AuthService auth;
      final mock = MockClient((req) async {
        if (req.bodyFields['grant_type'] == ApiContract.grantRefresh) {
          await gate.future;
          return _json({'error': 'invalid_grant'}, 400);
        }
        return _json({'access_token': 'a2', 'refresh_token': 'r9'});
      });
      auth = AuthService(p, tokens, mock, defaultBaseUrl: 'https://a.test/');
      await auth.init();

      final f = auth.refresh();
      await auth.login(baseUrl: 'https://a.test/', userName: 'an', password: 'p'); // đổi sang r9
      gate.complete();
      expect(await f, isFalse);
      expect(auth.refreshToken, 'r9');
      expect(auth.isLoggedIn, isTrue);
    });

    test('refresh bị 400 với đúng token đang lưu → logout như cũ', () async {
      SharedPreferences.setMockInitialValues({});
      final p = await SharedPreferences.getInstance();
      final tokens = InMemoryTokenStore();
      await tokens.write('accessToken', 'a');
      await tokens.write('refreshToken', 'r1');
      final auth = AuthService(p, tokens, MockClient((_) async => _json({'error': 'invalid_grant'}, 400)),
          defaultBaseUrl: 'https://a.test/');
      await auth.init();
      expect(await auth.refresh(), isFalse);
      expect(auth.isLoggedIn, isFalse);
    });
  });

  group('Finding 4: timeout POST/PUT', () {
    RestClient slow() => RestClient(
          baseUrlProvider: () => 'https://a.test/',
          httpClient: MockClient((_) => Completer<http.Response>().future),
          tokenProvider: () async => 't',
          timeout: const Duration(milliseconds: 10),
        );

    test('POST/PUT timeout → báo có thể đã lưu; GET giữ câu cũ', () async {
      final c = slow();
      await expectLater(c.post('api/app/x', {}),
          throwsA(isA<ApiException>().having((e) => e.message, 'message', RestClient.writeTimeoutMessage)));
      await expectLater(c.put('api/app/x/1', {}),
          throwsA(isA<ApiException>().having((e) => e.message, 'message', RestClient.writeTimeoutMessage)));
      await expectLater(c.get('api/app/x'),
          throwsA(isA<ApiException>().having((e) => e.message, 'message', 'Máy chủ phản hồi chậm, thử lại sau')));
      expect(RestClient.writeTimeoutMessage,
          'Máy chủ phản hồi chậm — có thể đã lưu. Tải lại danh sách để kiểm tra trước khi lưu lại.');
    });
  });

  group('Finding 6/7: release', () {
    Future<AuthService> mk({String? def, required bool https}) async {
      SharedPreferences.setMockInitialValues({});
      final p = await SharedPreferences.getInstance();
      final a = AuthService(p, InMemoryTokenStore(), MockClient((_) async => _json({'access_token': 't'})),
          defaultBaseUrl: def, isRelease: https);
      await a.init();
      return a;
    }

    test('release chỉ nhận https', () async {
      final a = await mk(def: 'https://a.test/', https: true);
      await expectLater(a.login(baseUrl: 'http://192.168.1.5/', userName: 'u', password: 'p'),
          throwsA(isA<AuthException>().having((e) => e.message, 'message', 'Địa chỉ máy chủ phải dùng https')));
      await a.login(baseUrl: 'https://a.test/', userName: 'u', password: 'p');
      expect(a.isLoggedIn, isTrue);
    });

    test('debug vẫn cho http', () async {
      final a = await mk(def: 'http://localhost/', https: false);
      await a.login(baseUrl: 'http://192.168.1.5/', userName: 'u', password: 'p');
      expect(a.isLoggedIn, isTrue);
    });

    test('không có địa chỉ mặc định → baseUrl rỗng, login yêu cầu nhập', () async {
      final a = await mk(def: null, https: true);
      expect(a.baseUrl, '');
      expect(a.isLoggedIn, isFalse);
      await expectLater(a.login(baseUrl: '', userName: 'u', password: 'p'),
          throwsA(isA<AuthException>().having((e) => e.message, 'message', contains('Địa chỉ máy chủ chưa đúng'))));
    });

    testWidgets('màn đăng nhập mở sẵn ô địa chỉ máy chủ khi bản build không có mặc định', (tester) async {
      SharedPreferences.setMockInitialValues({});
      final p = await SharedPreferences.getInstance();
      final mock = MockClient((_) async => http.Response('{}', 500));
      final auth = AuthService(p, InMemoryTokenStore(), mock, defaultBaseUrl: null, isRelease: true);
      await auth.init();
      final store = InMemoryLocalStore();
      final state = AppState(
        store: store,
        auth: auth,
        runner: SyncRunner(SyncClient(
            baseUrlProvider: () => auth.baseUrl, httpClient: mock, store: store, tokenProvider: auth.tokenProvider)),
        printer: FakeReceiptPrinter(),
      );
      await tester.pumpWidget(ChangeNotifierProvider<AppState>.value(
          value: state, child: const MaterialApp(home: LoginScreen())));
      await tester.pumpAndSettle();
      expect(find.text('Địa chỉ máy chủ'), findsOneWidget);
      expect(find.text('Cần nhập địa chỉ máy chủ (https) để đăng nhập'), findsOneWidget);
    });
  });
}
