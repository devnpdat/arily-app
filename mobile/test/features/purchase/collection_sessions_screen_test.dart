import 'package:arily_mobile/features/purchase/collection_sessions_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers.dart';
import 'tall.dart';

Map<String, Object?> _session({int status = 0, bool totals = false}) => {
      'id': 's1',
      'code': 'PT-001',
      'name': 'Phiên sáng Cái Bè',
      'sessionDate': '2026-12-30T00:00:00',
      'productCategoryId': 'c1',
      'regionProvinceCode': 'Tiền Giang',
      'status': status,
      if (totals) ...{'totalQuantityKg': 77.5, 'totalAmount': 1550000, 'orderCount': 2},
    };

FakeApi _api({int status = 0, bool totals = false}) => FakeApi({
      'GET /api/app/collection-sessions': (_) => (200, paged([_session(status: status, totals: totals)])),
      'GET /api/app/product-categories': (_) => (
            200,
            paged([
              {'id': 'c1', 'name': 'Trái cây'}
            ])
          ),
      'GET /api/app/purchase-orders': (_) => (
            200,
            paged([
              {'id': 'o1', 'expectedQuantityKg': 100, 'grossAmount': 2000000, 'status': 1},
              {'id': 'o2', 'expectedQuantityKg': 50.5, 'grossAmount': 1000000, 'status': 0},
              {'id': 'o3', 'expectedQuantityKg': 999, 'grossAmount': 9999999, 'status': 3},
            ])
          ),
      'POST /api/app/collection-sessions': (_) => (200, _session()),
      'POST /api/app/collection-sessions/s1/open': (_) => (200, _session(status: 1)),
      'POST /api/app/collection-sessions/s1/close': (_) => (200, _session(status: 2)),
    });

void main() {
  testWidgets('hiện danh sách phiên: ngày, địa điểm, trạng thái', (t) async {
    tall(t);
    await t.pumpWidget(wrap(_api(), const CollectionSessionsScreen()));
    await t.pumpAndSettle();
    expect(find.text('Phiên sáng Cái Bè'), findsOneWidget);
    expect(find.textContaining('30/12/2026'), findsOneWidget);
    expect(find.textContaining('Tiền Giang'), findsOneWidget);
    expect(find.text('Nháp'), findsWidgets);
  });

  testWidgets('tạo phiên gửi đúng body', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const CollectionSessionsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Tạo phiên'));
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Tên phiên (vd: Thu mua sầu riêng Cái Bè)'), 'Phiên chiều');
    await t.tap(find.text('Bấm để chọn'));
    await t.pumpAndSettle();
    await t.tap(find.text('Trái cây'));
    await t.pumpAndSettle();
    await t.ensureVisible(find.widgetWithText(FilledButton, 'Tạo phiên'));
    await t.tap(find.widgetWithText(FilledButton, 'Tạo phiên'));
    await t.pumpAndSettle();
    final body = api.lastBody('POST', '/api/app/collection-sessions');
    expect(body['name'], 'Phiên chiều');
    expect(body['productCategoryId'], 'c1');
    expect((body['code'] as String).startsWith('PT'), isTrue);
    expect(body['sessionDate'], matches(RegExp(r'^\d{4}-\d{2}-\d{2}$')));
    expect(find.text('Đã tạo phiên thu mua'), findsOneWidget);
    expect(find.text('Phiên thu mua'), findsOneWidget);
  });

  testWidgets('thiếu tên phiên thì báo lỗi, không gọi API', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const CollectionSessionsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Tạo phiên'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(FilledButton, 'Tạo phiên'));
    await t.pumpAndSettle();
    expect(find.text('Nhập tên phiên'), findsOneWidget);
    expect(api.requests.where((r) => r.method == 'POST'), isEmpty);
  });

  testWidgets('chi tiết phiên: dùng tổng do server tính, không gọi purchase-orders', (t) async {
    tall(t);
    final api = _api(totals: true);
    await t.pumpWidget(wrap(api, const CollectionSessionsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Phiên sáng Cái Bè'));
    await t.pumpAndSettle();
    expect(find.text('77,5 kg'), findsOneWidget);
    expect(find.text('1.550.000 đ'), findsOneWidget);
    expect(api.requests.where((r) => r.url.path.endsWith('/purchase-orders')), isEmpty);
  });

  testWidgets('chi tiết phiên (backend cũ, thiếu tổng): tự cộng từ đơn, bỏ đơn huỷ, nút Mở phiên', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const CollectionSessionsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Phiên sáng Cái Bè'));
    await t.pumpAndSettle();
    expect(find.text('150,5 kg'), findsOneWidget);
    expect(find.text('3.000.000 đ'), findsOneWidget);
    expect(api.last('GET', '/api/app/purchase-orders').url.queryParameters['SessionId'], 's1');
    await t.tap(find.widgetWithText(FilledButton, 'Mở phiên'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(FilledButton, 'Đồng ý'));
    await t.pumpAndSettle();
    expect(api.requests.any((r) => r.method == 'POST' && r.url.path.endsWith('/s1/open')), isTrue);
    expect(find.widgetWithText(FilledButton, 'Đóng phiên'), findsOneWidget);
  });

  testWidgets('đóng phiên phải confirm', (t) async {
    tall(t);
    final api = _api(status: 1);
    await t.pumpWidget(wrap(api, const CollectionSessionsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Phiên sáng Cái Bè'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(FilledButton, 'Đóng phiên'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.url.path.endsWith('/close')), isEmpty);
    await t.tap(find.text('Thôi'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.url.path.endsWith('/close')), isEmpty);
  });

  testWidgets('lỗi API hiện message tiếng Việt', (t) async {
    tall(t);
    final api = FakeApi({
      'GET /api/app/collection-sessions': (_) => (403, {'error': {'message': 'Bạn không có quyền xem phiên thu mua'}}),
    });
    await t.pumpWidget(wrap(api, const CollectionSessionsScreen()));
    await t.pumpAndSettle();
    expect(find.text('Bạn không có quyền xem phiên thu mua'), findsOneWidget);
  });
}
