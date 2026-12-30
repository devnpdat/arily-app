import 'package:arily_mobile/features/purchase/purchase_orders_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'package:arily_mobile/features/purchase/purchase_common.dart' show EntityField;

import '../helpers.dart';
import 'tall.dart';

Map<String, Object?> _order({int status = 0}) => {
      'id': 'o1',
      'sessionId': 's1',
      'farmerId': 'f1',
      'productId': 'p1',
      'orderNo': 'DM-001',
      'purchaseDate': '2026-12-30T00:00:00',
      'expectedQuantityKg': 120.5,
      'unitPrice': 28000,
      'grossAmount': 3374000,
      'advanceAmount': 0,
      'lossAmount': 0,
      'netPayableAmount': 3374000,
      'status': status,
    };

FakeApi _api({int status = 0}) => FakeApi({
      'GET /api/app/purchase-orders': (_) => (200, paged([_order(status: status)])),
      'GET /api/app/farmers': (_) => (
            200,
            paged([
              {'id': 'f1', 'fullName': 'Nguyễn Văn Ba', 'code': 'ND001'}
            ])
          ),
      'GET /api/app/products': (_) => (
            200,
            paged([
              {'id': 'p1', 'name': 'Sầu riêng Ri6'}
            ])
          ),
      'GET /api/app/collection-sessions': (_) => (
            200,
            paged([
              {'id': 's1', 'name': 'Phiên sáng', 'sessionDate': '2026-12-30T00:00:00'}
            ])
          ),
      'POST /api/app/purchase-orders': (_) => (200, _order()),
      'POST /api/app/purchase-orders/o1/confirm': (_) => (200, _order(status: 1)),
      'POST /api/app/purchase-orders/o1/complete': (_) => (200, _order(status: 2)),
      'POST /api/app/purchase-orders/o1/cancel': (_) => (200, _order(status: 3)),
      'DELETE /api/app/purchase-orders/o1': (_) => (204, null),
    });

Future<void> _pick(WidgetTester t, int index, String item) async {
  await t.tap(find.byType(EntityField).at(index));
  await t.pumpAndSettle();
  await t.tap(find.text(item));
  await t.pumpAndSettle();
}

void main() {
  testWidgets('hiện danh sách đơn mua và lọc theo trạng thái', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    expect(find.text('Nguyễn Văn Ba'), findsOneWidget);
    expect(find.textContaining('120,5 kg'), findsOneWidget);
    await t.tap(find.widgetWithText(ChoiceChip, 'Hoàn tất'));
    await t.pumpAndSettle();
    final gets = api.requests.where((r) => r.method == 'GET' && r.url.path == '/api/app/purchase-orders');
    expect(gets.last.url.queryParameters['Status'], '2');
  });

  testWidgets('tạo đơn mua gửi đúng body', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Tạo đơn mua'));
    await t.pumpAndSettle();
    await _pick(t, 0, 'Phiên sáng');
    await _pick(t, 1, 'Nguyễn Văn Ba');
    await _pick(t, 2, 'Sầu riêng Ri6');
    await t.enterText(find.widgetWithText(TextFormField, 'Khối lượng dự kiến (kg)'), '120,5');
    await t.enterText(find.widgetWithText(TextFormField, 'Giá (đồng/kg)'), '28.000');
    await t.ensureVisible(find.widgetWithText(FilledButton, 'Tạo đơn mua'));
    await t.tap(find.widgetWithText(FilledButton, 'Tạo đơn mua'));
    await t.pumpAndSettle();
    final body = api.lastBody('POST', '/api/app/purchase-orders');
    expect(body['sessionId'], 's1');
    expect(body['farmerId'], 'f1');
    expect(body['productId'], 'p1');
    expect(body['expectedQuantityKg'], 120.5);
    expect(body['unitPrice'], 28000);
    expect((body['orderNo'] as String).startsWith('DM'), isTrue);
    expect(find.text('Đã tạo đơn mua'), findsOneWidget);
    // pop về danh sách và tải lại
    expect(find.text('Đơn mua'), findsOneWidget);
  });

  testWidgets('form thiếu dữ liệu thì báo lỗi, không gọi API', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Tạo đơn mua'));
    await t.pumpAndSettle();
    await t.ensureVisible(find.widgetWithText(FilledButton, 'Tạo đơn mua'));
    await t.tap(find.widgetWithText(FilledButton, 'Tạo đơn mua'));
    await t.pumpAndSettle();
    expect(find.text('Chọn nông dân'), findsOneWidget);
    expect(api.requests.where((r) => r.method == 'POST'), isEmpty);
  });

  testWidgets('đơn nháp: xác nhận gọi /confirm', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Nguyễn Văn Ba'));
    await t.pumpAndSettle();
    expect(find.text('Xoá đơn nháp'), findsOneWidget);
    await t.tap(find.text('Xác nhận đơn'));
    await t.pumpAndSettle();
    expect(api.requests.any((r) => r.method == 'POST' && r.url.path == '/api/app/purchase-orders/o1/confirm'), isTrue);
    expect(find.text('Hoàn tất'), findsWidgets);
    expect(find.text('Xoá đơn nháp'), findsNothing);
  });

  testWidgets('huỷ đơn phải xác nhận và nhập lý do', (t) async {
    tall(t);
    final api = _api(status: 1);
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Nguyễn Văn Ba'));
    await t.pumpAndSettle();
    await t.tap(find.text('Huỷ đơn'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(FilledButton, 'Đồng ý'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(FilledButton, 'Đồng ý'));
    await t.pumpAndSettle();
    expect(find.text('Nhập lý do'), findsOneWidget);
    expect(api.requests.where((r) => r.url.path.endsWith('/cancel')), isEmpty);
    await t.enterText(find.widgetWithText(TextFormField, 'Lý do'), 'Nông dân bán cho người khác');
    await t.tap(find.widgetWithText(FilledButton, 'Đồng ý'));
    await t.pumpAndSettle();
    expect(api.lastBody('POST', '/api/app/purchase-orders/o1/cancel')['reason'], 'Nông dân bán cho người khác');
  });

  testWidgets('xoá đơn nháp có confirm rồi quay về danh sách', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Nguyễn Văn Ba'));
    await t.pumpAndSettle();
    await t.tap(find.text('Xoá đơn nháp'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'DELETE'), isEmpty);
    await t.tap(find.widgetWithText(FilledButton, 'Xoá'));
    await t.pumpAndSettle();
    expect(api.requests.any((r) => r.method == 'DELETE' && r.url.path == '/api/app/purchase-orders/o1'), isTrue);
    expect(find.text('Đơn mua'), findsOneWidget);
  });

  testWidgets('danh sách rỗng hiện thông báo', (t) async {
    tall(t);
    final api = FakeApi({
      'GET /api/app/purchase-orders': (_) => (200, paged([])),
      'GET /api/app/farmers': (_) => (200, paged([])),
      'GET /api/app/products': (_) => (200, paged([])),
    });
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    expect(find.text('Chưa có đơn mua'), findsOneWidget);
  });

  testWidgets('lỗi API khi tải danh sách hiện thông báo của server', (t) async {
    tall(t);
    final api = FakeApi({
      'GET /api/app/purchase-orders': (_) => (400, {'error': {'message': 'Không tải được đơn mua'}}),
      'GET /api/app/farmers': (_) => (200, paged([])),
      'GET /api/app/products': (_) => (200, paged([])),
    });
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    expect(find.text('Không tải được đơn mua'), findsOneWidget);
  });

  testWidgets('lỗi API khi xác nhận đơn hiện message, đơn vẫn là nháp', (t) async {
    tall(t);
    final api = FakeApi({
      'GET /api/app/purchase-orders': (_) => (200, paged([_order()])),
      'GET /api/app/farmers': (_) => (200, paged([{'id': 'f1', 'fullName': 'Nguyễn Văn Ba'}])),
      'GET /api/app/products': (_) => (200, paged([{'id': 'p1', 'name': 'Sầu riêng Ri6'}])),
      'POST /api/app/purchase-orders/o1/confirm': (_) => (403, {'error': {'message': 'Phiên thu mua chưa mở'}}),
    });
    await t.pumpWidget(wrap(api, const PurchaseOrdersScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Nguyễn Văn Ba'));
    await t.pumpAndSettle();
    await t.tap(find.text('Xác nhận đơn'));
    await t.pumpAndSettle();
    expect(find.text('Phiên thu mua chưa mở'), findsOneWidget);
    expect(find.text('Xoá đơn nháp'), findsOneWidget);
  });
}
