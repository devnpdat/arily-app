import 'package:arily_mobile/api/api_contract.dart';
import 'package:arily_mobile/data/in_memory_store.dart';
import 'package:arily_mobile/features/farmers/farmer_detail_screen.dart';
import 'package:arily_mobile/features/farmers/farmers_screen.dart';
import 'package:arily_mobile/state/app_state.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers.dart';

Map<String, Object?> farmer(String id, String name) =>
    {'id': id, 'fullName': name, 'phoneNumber': '0900000001', 'address': 'Xã A', 'status': 1, 'code': 'ND$id'};

Future<Widget> wrapFarmers(FakeApi api, {AppState? state}) async =>
    wrapWithState(api, state ?? await makeAppState(), const FarmersScreen());

void main() {
  testWidgets('hiện danh sách nông dân', (t) async {
    final api = FakeApi({
      'GET /api/app/farmers': (_) => (200, paged([farmer('1', 'Nguyễn Văn An'), farmer('2', 'Trần Thị Bình')])),
    });
    await t.pumpWidget(await wrapFarmers(api));
    await t.pumpAndSettle();
    expect(find.text('Nguyễn Văn An'), findsOneWidget);
    expect(find.text('Trần Thị Bình'), findsOneWidget);
  });

  testWidgets('tìm kiếm gửi Filter', (t) async {
    final api = FakeApi({'GET /api/app/farmers': (_) => (200, paged([]))});
    await t.pumpWidget(await wrapFarmers(api));
    await t.pumpAndSettle();
    await t.enterText(find.byType(TextField), 'An');
    await t.testTextInput.receiveAction(TextInputAction.search);
    await t.pumpAndSettle();
    expect(api.last('GET', '/api/app/farmers').url.queryParameters['Filter'], 'An');
  });

  testWidgets('thêm nông dân gửi đúng body rồi tải lại', (t) async {
    // Màn đủ cao để cả form (kể cả nút Lưu) được dựng trong ListView.
    t.view.physicalSize = const Size(800, 3000);
    t.view.devicePixelRatio = 1;
    addTearDown(t.view.reset);
    final api = FakeApi({
      'GET /api/app/farmers': (_) => (200, paged([])),
    });
    final state = await makeAppState();
    await t.pumpWidget(await wrapFarmers(api, state: state));
    await t.pumpAndSettle();
    await t.tap(find.text('Thêm nông dân'));
    await t.pumpAndSettle();

    // Chưa nhập: báo lỗi, không gọi API.
    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();
    expect(find.text('Nhập họ và tên'), findsOneWidget);
    expect(api.requests.where((r) => r.method == 'POST'), isEmpty);

    await t.enterText(find.widgetWithText(TextFormField, 'Họ và tên *'), 'Lê Văn Cường');
    await t.enterText(find.widgetWithText(TextFormField, 'Số điện thoại *'), '0912345678');
    await t.enterText(find.widgetWithText(TextFormField, 'Xã / địa chỉ'), 'Xã B');
    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();

    // Tạo mới không gọi REST: ghi vào outbox.
    expect(api.requests.where((r) => r.method == 'POST'), isEmpty);
    expect(state.farmerOutbox, hasLength(1));
    final item = state.farmerOutbox.single;
    expect(item.type, 'Farmer');
    expect(item.payload['fullName'], 'Lê Văn Cường');
    expect(item.payload['phoneNumber'], '0912345678');
    expect(item.payload['address'], 'Xã B');
    expect(item.payload['status'], 1);
    // Để trống mã: gửi '' để server tự sinh.
    expect(item.payload['code'], '');
    // Đã pop về danh sách, hiện dòng "Chờ đồng bộ".
    expect(find.text('Thêm nông dân'), findsOneWidget);
    expect(find.text('Lê Văn Cường'), findsOneWidget);
    expect(find.text('Chờ đồng bộ'), findsOneWidget);
  });

  test('nông dân chưa đồng bộ: chặn tạo tạm ứng và khoản trả', () async {
    final state = await makeAppState();
    final item = await state.createFarmer(fullName: 'Lê Văn Cường', phoneNumber: '0912345678');
    expect(state.isFarmerUnsynced(item.clientRequestId), isTrue);
    expect(state.pendingFarmers.single.id, item.clientRequestId);
    await expectLater(
      state.createFarmerPayment(farmerId: item.clientRequestId, amount: 1000),
      throwsA(isA<ArgumentError>().having((e) => e.message, 'message', 'Nông dân chưa đồng bộ — cần mạng')),
    );
    expect(state.payments, isEmpty);
    expect(state.isFarmerUnsynced('khac'), isFalse);
  });

  test('nông dân chưa đồng bộ: chặn tạo tạm ứng theo đơn của họ', () async {
    final store = InMemoryLocalStore();
    final state = await makeAppState(store: store);
    final item = await state.createFarmer(fullName: 'Lê Văn Cường', phoneNumber: '0912345678');
    await store.upsertReference(ApiContract.tPurchaseOrders, [
      {'id': 'po1', 'orderNo': 'PO1', 'farmerId': item.clientRequestId, 'productId': 'p1', 'status': 'Confirmed'},
    ]);
    await state.reload();
    await expectLater(
      state.createAdvance(purchaseOrderId: 'po1', amount: 1000),
      throwsA(isA<ArgumentError>().having((e) => e.message, 'message', ApiContract.farmerNotSyncedMessage)),
    );
    expect(state.advances, isEmpty);

    // Đồng bộ xong thì hết chặn.
    await store.markSynced(item.clientRequestId, 'srv-1');
    await state.reload();
    expect(state.isFarmerUnsynced(item.clientRequestId), isFalse);
  });

  testWidgets('nông dân vừa đồng bộ: rời danh sách chờ thì tải lại danh sách server', (t) async {
    final store = InMemoryLocalStore();
    final state = await makeAppState(store: store);
    final item = await state.createFarmer(fullName: 'Lê Văn Cường', phoneNumber: '0912345678');
    var synced = false;
    final api = FakeApi({
      'GET /api/app/farmers': (_) => (200, paged(synced ? [farmer('srv-1', 'Lê Văn Cường')] : [])),
    });
    await t.pumpWidget(await wrapFarmers(api, state: state));
    await t.pumpAndSettle();
    expect(find.text('Chờ đồng bộ'), findsOneWidget);
    final before = api.requests.where((r) => r.url.path == '/api/app/farmers').length;

    synced = true;
    await store.markSynced(item.clientRequestId, 'srv-1');
    await state.reload();
    await t.pumpAndSettle();

    expect(api.requests.where((r) => r.url.path == '/api/app/farmers').length, before + 1);
    expect(find.text('Chờ đồng bộ'), findsNothing);
    expect(find.text('Lê Văn Cường'), findsOneWidget);
  });

  testWidgets('lỗi API hiện message', (t) async {
    final api = FakeApi({
      'GET /api/app/farmers': (_) => (500, {'error': {'message': 'Máy chủ đang bận'}}),
    });
    await t.pumpWidget(await wrapFarmers(api));
    await t.pumpAndSettle();
    expect(find.text('Máy chủ đang bận'), findsOneWidget);
    expect(find.text('Thử lại'), findsOneWidget);
  });

  testWidgets('chi tiết: thông tin, vườn, số nợ; thêm vườn gửi đúng body', (t) async {
    final api = FakeApi({
      'GET /api/app/farmers/1': (_) => (200, farmer('1', 'Nguyễn Văn An')),
      'GET /api/app/farmers/1/gardens': (_) => (
            200,
            {
              'items': [
                {'id': 'g1', 'gardenName': 'Vườn sầu riêng', 'areaHectare': 2.5, 'status': 1}
              ]
            }
          ),
      'GET /api/app/farmer-debt-ledgers': (_) => (
            200,
            paged([
              {'id': 'l1', 'farmerId': '1', 'ledgerType': 1, 'amount': 5000000, 'runningBalance': 5000000}
            ])
          ),
      'GET /api/app/product-categories': (_) => (
            200,
            paged([
              {'id': 'c1', 'name': 'Sầu riêng'}
            ])
          ),
      'POST /api/app/farmers/1/gardens': (_) => (200, {'id': 'g2'}),
    });
    await t.pumpWidget(wrap(api, const FarmerDetailScreen(farmerId: '1', name: 'Nguyễn Văn An')));
    await t.pumpAndSettle();
    expect(find.text('Vườn sầu riêng'), findsOneWidget);
    expect(find.text('5.000.000 đ'), findsOneWidget);
    expect(find.text('Xem công nợ'), findsOneWidget);

    await t.tap(find.text('Thêm vườn'));
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Tên vườn *'), 'Vườn mới');
    await t.enterText(find.widgetWithText(TextFormField, 'Diện tích (ha)'), '1,5');
    await t.tap(find.byType(DropdownButtonFormField<String>));
    await t.pumpAndSettle();
    await t.tap(find.text('Sầu riêng').last);
    await t.pumpAndSettle();
    await t.tap(find.text('Lưu vườn'));
    await t.pumpAndSettle();

    final body = api.lastBody('POST', '/api/app/farmers/1/gardens');
    expect(body['gardenName'], 'Vườn mới');
    expect(body['areaHectare'], 1.5);
    expect(body['productCategoryId'], 'c1');
  });
}
