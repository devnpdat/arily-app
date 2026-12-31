import 'dart:async';
import 'dart:convert';

import 'package:arily_mobile/api/api_contract.dart';
import 'package:arily_mobile/auth/auth_service.dart';
import 'package:arily_mobile/auth/token_store.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/data/models.dart';
import 'package:arily_mobile/features/farmers/farmers_screen.dart';
import 'package:arily_mobile/receipt/receipt_printer.dart';
import 'package:arily_mobile/state/app_state.dart';
import 'package:arily_mobile/sync/sync_client.dart';
import 'package:arily_mobile/sync/sync_runner.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'features/helpers.dart';

OutboxItem _ticket(String id, [OutboxStatus status = OutboxStatus.pending]) => OutboxItem(
      clientRequestId: id,
      type: ApiContract.typeWeighingTicket,
      payloadJson: '{}',
      createdAt: DateTime.utc(2026, 12, 31),
      status: status,
    );

http.Response _json(Object body) =>
    http.Response(jsonEncode(body), 200, headers: {'content-type': 'application/json'});

void main() {
  group('W-18 #3: LocalStore gửi lại / bỏ bản ghi bị từ chối', () {
    test('resendRejected: Rejected → Pending, xoá lỗi; Pending/Synced/không có → false', () async {
      final st = InMemoryLocalStore();
      await st.insertOutbox(_ticket('a'));
      await st.insertOutbox(_ticket('b'));
      await st.markRejected('a', 'Trùng SĐT');
      await st.markSynced('b', 's1');

      expect(await st.resendRejected('a'), isTrue);
      final a = await st.getOutbox('a');
      expect(a!.status, OutboxStatus.pending);
      expect(a.error, isNull);
      expect((await st.pendingOutbox()).map((e) => e.clientRequestId), ['a']);

      expect(await st.resendRejected('a'), isFalse); // đã Pending
      expect(await st.resendRejected('b'), isFalse); // Synced
      expect(await st.resendRejected('x'), isFalse);
    });

    test('deleteRejected: chỉ xoá bản ghi Rejected', () async {
      final st = InMemoryLocalStore();
      await st.insertOutbox(_ticket('a'));
      await st.insertOutbox(_ticket('b'));
      await st.markRejected('a', 'lỗi');

      expect(await st.deleteRejected('b'), isFalse); // Pending: không xoá
      expect(await st.getOutbox('b'), isNotNull);
      expect(await st.deleteRejected('a'), isTrue);
      expect(await st.getOutbox('a'), isNull);
      expect(await st.deleteRejected('a'), isFalse);
    });
  });

  group('W-18 #3: AppState resendRejected / discardRejected', () {
    test('gửi lại đưa phiếu về Pending; bỏ thì gỡ khỏi danh sách', () async {
      final store = InMemoryLocalStore();
      final s = await makeAppState(store: store);
      await store.insertOutbox(_ticket('t1'));
      await store.markRejected('t1', 'Đơn đã đóng');
      await s.reload();

      expect(await s.resendRejected('t1'), isTrue);
      expect(s.tickets.single.status, OutboxStatus.pending);

      await store.markRejected('t1', 'Đơn đã đóng');
      await s.reload();
      expect(await s.discardRejected('t1'), isTrue);
      expect(s.tickets, isEmpty);
    });

    test('bỏ nông dân tạo offline bị từ chối: gỡ khỏi danh sách chờ, hết bị chặn', () async {
      final store = InMemoryLocalStore();
      final s = await makeAppState(store: store);
      final f = await s.createFarmer(fullName: 'Lê Văn Cường', phoneNumber: '0912345678');
      await store.markRejected(f.clientRequestId, 'Trùng số điện thoại');
      await s.reload();
      expect(s.pendingFarmers, hasLength(1));

      expect(await s.discardRejected(f.clientRequestId), isTrue);
      expect(s.pendingFarmers, isEmpty);
      expect(s.farmerOutbox, isEmpty);
      expect(s.isFarmerUnsynced(f.clientRequestId), isFalse);
    });

    test('bỏ nông dân còn phiếu trả tiền dùng id tạm → chặn, báo lý do, không xoá', () async {
      final store = InMemoryLocalStore();
      final s = await makeAppState(store: store);
      final f = await s.createFarmer(fullName: 'Lê Văn Cường', phoneNumber: '0912345678');
      await store.markRejected(f.clientRequestId, 'Trùng số điện thoại');
      await store.insertOutbox(buildPaymentOutboxItem(FarmerPaymentData(
        farmerId: f.clientRequestId,
        amount: 50000,
        paymentMethod: 'Cash',
        paidAt: DateTime.utc(2026, 12, 31),
      )));
      await s.reload();

      expect(s.dependentsOfFarmer(f.clientRequestId), hasLength(1));
      await expectLater(
        s.discardRejected(f.clientRequestId),
        throwsA(isA<ArgumentError>().having((e) => '${e.message}', 'message', contains('Còn 1 phiếu'))),
      );
      expect(await store.getOutbox(f.clientRequestId), isNotNull);
      expect(s.pendingFarmers, hasLength(1));
    });

    testWidgets('màn nông dân: hiện lý do, bấm → Bỏ phiếu này → xác nhận → gỡ khỏi danh sách', (t) async {
      final store = InMemoryLocalStore();
      final s = await makeAppState(store: store);
      final f = await s.createFarmer(fullName: 'Lê Văn Cường', phoneNumber: '0912345678');
      await store.markRejected(f.clientRequestId, 'Trùng số điện thoại');
      await s.reload();
      final api = FakeApi({'GET /api/app/farmers': (_) => (200, paged([]))});
      await t.pumpWidget(wrapWithState(api, s, const FarmersScreen()));
      await t.pumpAndSettle();

      expect(find.text('Bị từ chối'), findsOneWidget);
      expect(find.textContaining('Lý do: Trùng số điện thoại'), findsOneWidget);

      await t.tap(find.text('Lê Văn Cường'));
      await t.pumpAndSettle();
      expect(find.text('Gửi lại'), findsOneWidget);
      await t.tap(find.text('Bỏ phiếu này'));
      await t.pumpAndSettle();
      // Hỏi xác nhận; bấm "Thôi" thì giữ nguyên.
      await t.tap(find.text('Thôi'));
      await t.pumpAndSettle();
      expect(s.farmerOutbox, hasLength(1));

      await t.tap(find.text('Lê Văn Cường'));
      await t.pumpAndSettle();
      await t.tap(find.text('Bỏ phiếu này'));
      await t.pumpAndSettle();
      await t.tap(find.text('Bỏ phiếu'));
      await t.pumpAndSettle();

      expect(s.farmerOutbox, isEmpty);
      expect(find.text('Lê Văn Cường'), findsNothing);
      expect(find.text('Đã bỏ phiếu'), findsOneWidget);
    });
  });

  group('W-18 #5: syncNow gọi chồng khi đang sync', () {
    test('2 lần gọi chồng nhau → đúng 2 lượt, không chạy song song; phiếu tạo lúc đang pull được gửi', () async {
      SharedPreferences.setMockInitialValues({});
      final prefs = await SharedPreferences.getInstance();
      final store = InMemoryLocalStore();
      var pushes = 0, pulls = 0, active = 0, maxActive = 0;
      final pullGate = Completer<void>();
      final pushedIds = <String>[];

      final mock = MockClient((req) async {
        if (req.url.path.endsWith('connect/token')) return _json({'access_token': 't', 'refresh_token': 'r'});
        active++;
        if (active > maxActive) maxActive = active;
        try {
          if (req.url.path.endsWith(ApiContract.pushPath)) {
            pushes++;
            final items = (jsonDecode(req.body) as Map<String, dynamic>)[ApiContract.pushItemsKey] as List;
            final ids = [for (final i in items) (i as Map)[ApiContract.itemClientRequestIdKey] as String];
            pushedIds.addAll(ids);
            return _json({
              ApiContract.resultsKey: [
                for (final id in ids)
                  {ApiContract.resultClientRequestIdKey: id, ApiContract.resultStatusKey: ApiContract.statusCreated},
              ],
            });
          }
          pulls++;
          if (pulls == 1) await pullGate.future; // lượt 1 đứng ở bước pull
          return _json({ApiContract.pullServerTimeKey: '2026-12-31T00:00:0${pulls}Z', ApiContract.pullHasMoreKey: false});
        } finally {
          active--;
        }
      });
      final auth = AuthService(prefs, InMemoryTokenStore(), mock, defaultBaseUrl: 'https://a.test/');
      await auth.init();
      await auth.login(baseUrl: 'https://a.test/', userName: 'an', password: 'p');
      final client = SyncClient(
          baseUrlProvider: () => auth.baseUrl, httpClient: mock, store: store, tokenProvider: auth.tokenProvider);
      final s = AppState(store: store, auth: auth, runner: SyncRunner(client), printer: FakeReceiptPrinter());

      await store.insertOutbox(_ticket('a'));
      final first = s.syncNow();
      while (pulls == 0) {
        await Future<void>.delayed(Duration.zero);
      }
      // Phiếu tạo lúc lượt 1 đang pull (push đã đọc outbox xong).
      await store.insertOutbox(_ticket('b'));
      final second = s.syncNow();
      expect(s.syncing, isTrue);
      pullGate.complete();
      await Future.wait([first, second]);

      expect(pushes, 2);
      expect(pulls, 2);
      expect(maxActive, 1);
      expect(pushedIds, ['a', 'b']);
      expect((await store.getOutbox('b'))!.status, OutboxStatus.synced);
      expect(s.syncing, isFalse);

      // Không còn cờ chạy lại: gọi thêm 1 lần chỉ chạy đúng 1 lượt (không có Pending nên không push).
      await s.syncNow();
      expect(pulls, 3);
      expect(pushes, 2);
    });
  });
}
