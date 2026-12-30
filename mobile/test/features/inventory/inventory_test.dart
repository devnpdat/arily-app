import 'package:arily_mobile/features/inventory/inventory_tab.dart';
import 'package:arily_mobile/features/inventory/loss_adjustments_screen.dart';
import 'package:arily_mobile/features/inventory/lot_detail_screen.dart';
import 'package:arily_mobile/features/inventory/warehouses_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers.dart';

const _wh = 'aaaaaaaa-0000-0000-0000-000000000001';
const _lot = 'bbbbbbbb-0000-0000-0000-000000000001';
const _prod = 'cccccccc-0000-0000-0000-000000000001';
const _farmer = 'dddddddd-0000-0000-0000-000000000001';
const _po = 'eeeeeeee-0000-0000-0000-000000000001';

Map<String, Object?> warehouse() =>
    {'id': _wh, 'code': 'K1', 'name': 'Kho Buôn Ma Thuột', 'address': 'Đắk Lắk', 'status': 1};

Map<String, Object?> lot() => {
      'id': _lot,
      'lotCode': 'L-001',
      'purchaseOrderId': _po,
      'farmerId': _farmer,
      'productId': _prod,
      'warehouseId': _wh,
      'receivedQuantityKg': 1000,
      'currentQuantityKg': 800,
      'receivedAt': '2026-12-20T00:00:00Z',
      'status': 1,
      'growingAreaCode': 'VN-001',
    };

void _bigScreen(WidgetTester t) {
  t.view.physicalSize = const Size(1200, 2400);
  t.view.devicePixelRatio = 1;
  addTearDown(t.view.reset);
}

void main() {
  testWidgets('tab Kho hiện tổng tồn và danh sách lô', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/warehouses': (_) => (200, paged([warehouse()])),
      'GET /api/app/inventory-lots': (_) => (
            200,
            paged([
              {'id': 'i1', 'warehouseId': _wh, 'lotId': _lot, 'productId': _prod, 'availableQuantityKg': 800}
            ])
          ),
      'GET /api/app/lots': (_) => (200, paged([lot()])),
      'GET /api/app/products': (_) => (200, paged([{'id': _prod, 'name': 'Cà phê nhân'}])),
    });
    await t.pumpWidget(wrap(api, const InventoryTab()));
    await t.pumpAndSettle();
    expect(find.text('800 kg'), findsNWidgets(2)); // ô tổng + dòng lô
    expect(find.text('L-001'), findsOneWidget);
    expect(find.text('Cà phê nhân'), findsOneWidget);
    expect(find.text('Hao hụt'), findsWidgets);
  });

  testWidgets('tab Kho hiện lỗi API', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/warehouses': (_) => (500, {'error': {'message': 'Máy chủ đang bận'}}),
    });
    await t.pumpWidget(wrap(api, const InventoryTab()));
    await t.pumpAndSettle();
    expect(find.text('Máy chủ đang bận'), findsOneWidget);
  });

  testWidgets('thêm kho gửi đúng body', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/warehouses': (_) => (200, paged([warehouse()])),
      'POST /api/app/warehouses': (_) => (200, warehouse()),
    });
    await t.pumpWidget(wrap(api, const WarehousesScreen()));
    await t.pumpAndSettle();
    expect(find.text('Kho Buôn Ma Thuột'), findsOneWidget);

    await t.tap(find.text('Thêm kho'));
    await t.pumpAndSettle();
    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();
    expect(find.text('Nhập tên kho'), findsOneWidget);

    await t.enterText(find.widgetWithText(TextFormField, 'Tên kho'), 'Kho Pleiku');
    await t.enterText(find.widgetWithText(TextFormField, 'Mã kho (ví dụ KHO1)'), 'K2');
    await t.enterText(find.widgetWithText(TextFormField, 'Địa chỉ ngắn'), 'Gia Lai');
    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();

    final body = api.lastBody('POST', '/api/app/warehouses');
    expect(body['name'], 'Kho Pleiku');
    expect(body['code'], 'K2');
    expect(body['address'], 'Gia Lai');
    expect(body['status'], 1);
    expect(find.text('Thêm kho'), findsOneWidget); // đã pop về danh sách (nút FAB)
  });

  testWidgets('xoá kho phải confirm rồi gọi DELETE', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/warehouses': (_) => (200, paged([warehouse()])),
      'DELETE /api/app/warehouses/$_wh': (_) => (204, null),
    });
    await t.pumpWidget(wrap(api, const WarehousesScreen()));
    await t.pumpAndSettle();
    await t.tap(find.byIcon(Icons.delete_outline));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'DELETE'), isEmpty);
    await t.tap(find.text('Xoá'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'DELETE'), hasLength(1));
  });

  testWidgets('lỗi khi thêm kho hiện message của server', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/warehouses': (_) => (200, paged([])),
      'POST /api/app/warehouses': (_) => (400, {'error': {'message': 'Mã kho đã tồn tại'}}),
    });
    await t.pumpWidget(wrap(api, const WarehousesScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Thêm kho'));
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Tên kho'), 'Kho A');
    await t.enterText(find.widgetWithText(TextFormField, 'Mã kho (ví dụ KHO1)'), 'K1');
    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();
    expect(find.text('Mã kho đã tồn tại'), findsOneWidget);
  });

  testWidgets('chi tiết lô hiện điều kiện EUDR chưa đạt', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/lots/$_lot': (_) => (200, lot()),
      'GET /api/app/lots/$_lot/eudr-readiness': (_) => (
            200,
            {
              'lotId': _lot,
              'lotCode': 'L-001',
              'isReady': false,
              'issues': [
                {'code': 'NO_GEO', 'severity': 1, 'message': 'Vườn chưa có toạ độ'}
              ],
            }
          ),
      'GET /api/app/warehouses/$_wh': (_) => (200, warehouse()),
      'GET /api/app/products/$_prod': (_) => (200, {'id': _prod, 'name': 'Cà phê nhân'}),
    });
    await t.pumpWidget(wrap(api, const LotDetailScreen(lotId: _lot, lotCode: 'L-001')));
    await t.pumpAndSettle();
    expect(find.text('Chưa đủ hồ sơ'), findsOneWidget);
    expect(find.text('Vườn chưa có toạ độ'), findsOneWidget);
    expect(find.text('Cà phê nhân'), findsOneWidget);
  });

  testWidgets('sửa nguồn gốc gửi PUT origin', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'PUT /api/app/lots/$_lot/origin': (_) => (200, lot()),
    });
    await t.pumpWidget(wrap(api, LotOriginScreen(lot: lot())));
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Thị trường đến (2 chữ cái, ví dụ DE)'), 'de');
    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();
    final body = api.lastBody('PUT', '/api/app/lots/$_lot/origin');
    expect(body['destinationMarket'], 'de');
    expect(body['growingAreaCode'], 'VN-001');
    expect(body['clearGrowingAreaCode'], false);
  });

  testWidgets('danh sách và tạo phiếu hao hụt', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/loss-adjustment-orders': (_) => (
            200,
            paged([
              {
                'id': 'l1',
                'lotId': _lot,
                'adjustmentNo': 'HH001',
                'lossQuantityKg': 12.5,
                'lossAmount': 0,
                'reasonCode': 'DRYING',
                'status': 1,
              }
            ])
          ),
      'GET /api/app/lots': (_) => (200, paged([lot()])),
      'POST /api/app/loss-adjustment-orders': (_) => (200, {'id': 'l2'}),
    });
    await t.pumpWidget(wrap(api, const LossAdjustmentsScreen()));
    await t.pumpAndSettle();
    expect(find.textContaining('HH001'), findsOneWidget);
    expect(find.textContaining('Hao do phơi, sấy'), findsOneWidget);

    await t.tap(find.text('Tạo phiếu'));
    await t.pumpAndSettle();
    await t.tap(find.text('Lưu phiếu'));
    await t.pumpAndSettle();
    expect(find.text('Chọn lô hàng'), findsWidgets);

    await t.tap(find.byType(DropdownButtonFormField<String>).first);
    await t.pumpAndSettle();
    await t.tap(find.textContaining('L-001').last);
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Số kg hao hụt'), '5,5');
    await t.tap(find.byType(DropdownButtonFormField<String>).last);
    await t.pumpAndSettle();
    await t.tap(find.text('Rơi vãi, đổ vỡ').last);
    await t.pumpAndSettle();
    await t.tap(find.text('Lưu phiếu'));
    await t.pumpAndSettle();

    final body = api.lastBody('POST', '/api/app/loss-adjustment-orders');
    expect(body['lotId'], _lot);
    expect(body['farmerId'], _farmer);
    expect(body['purchaseOrderId'], _po);
    expect(body['lossQuantityKg'], 5.5);
    expect(body['lossAmount'], 0);
    expect(body['reasonCode'], 'SPILL');
    expect((body['adjustmentNo'] as String).startsWith('HH'), isTrue);
  });

  testWidgets('form hao hụt lấy lý do từ server', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/loss-adjustment-orders/reason-codes': (_) => (
            200,
            [
              {'code': 'DRYING', 'displayName': 'Hao do phơi sấy'},
              {'code': 'SPILL', 'displayName': 'Rơi vãi (server)'},
            ]
          ),
      'GET /api/app/lots': (_) => (200, paged([lot()])),
    });
    await t.pumpWidget(wrap(api, const LossAdjustmentFormScreen()));
    await t.pumpAndSettle();
    await t.tap(find.byType(DropdownButtonFormField<String>).last);
    await t.pumpAndSettle();
    expect(find.text('Rơi vãi (server)'), findsWidgets);
    expect(find.text('Rơi vãi, đổ vỡ'), findsNothing);
  });

  testWidgets('form hao hụt: server lỗi thì dùng danh sách dự phòng', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/loss-adjustment-orders/reason-codes': (_) => (500, {'error': {'message': 'lỗi'}}),
      'GET /api/app/lots': (_) => (200, paged([lot()])),
    });
    await t.pumpWidget(wrap(api, const LossAdjustmentFormScreen()));
    await t.pumpAndSettle();
    await t.tap(find.byType(DropdownButtonFormField<String>).last);
    await t.pumpAndSettle();
    expect(find.text('Rơi vãi, đổ vỡ'), findsWidgets);
  });

  testWidgets('lỗi tạo phiếu hao hụt hiện message', (t) async {
    _bigScreen(t);
    final api = FakeApi({
      'GET /api/app/loss-adjustment-orders': (_) => (500, {'error': {'message': 'Không tải được phiếu'}}),
      'GET /api/app/lots': (_) => (200, paged([lot()])),
    });
    await t.pumpWidget(wrap(api, const LossAdjustmentsScreen()));
    await t.pumpAndSettle();
    expect(find.text('Không tải được phiếu'), findsOneWidget);
  });
}
