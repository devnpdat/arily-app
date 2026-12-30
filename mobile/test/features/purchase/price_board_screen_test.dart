import 'package:arily_mobile/features/purchase/price_board_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers.dart';

FakeApi _api({int todayStatus = 200, Object? today}) => FakeApi({
      'GET /api/app/products': (_) => (
            200,
            paged([
              {'id': 'p1', 'name': 'Sầu riêng Ri6'}
            ])
          ),
      'GET /api/app/price-board/today': (_) => (
            todayStatus,
            today ??
                [
                  {
                    'id': 'e1',
                    'productId': 'p1',
                    'grade': 'Loại 1',
                    'unitPricePerKg': 28000,
                    'changeAmount': 2000,
                    'changePercent': 7.69,
                  }
                ]
          ),
      'GET /api/app/price-board/history': (_) => (
            200,
            [
              {'id': 'e0', 'effectiveDate': '2026-12-29', 'grade': 'Loại 1', 'unitPricePerKg': 26000, 'version': 1, 'publishedAt': '2026-12-29T01:00:00Z'},
            ]
          ),
      'POST /api/app/price-board': (_) => (200, {'id': 'e2'}),
    });

Future<void> _pickProduct(WidgetTester t) async {
  await t.tap(find.text('Chọn sản phẩm'));
  await t.pumpAndSettle();
  await t.tap(find.text('Sầu riêng Ri6'));
  await t.pumpAndSettle();
}

void main() {
  testWidgets('chọn sản phẩm thì hiện giá hôm nay theo loại', (t) async {
    final api = _api();
    await t.pumpWidget(wrap(api, const PriceBoardScreen()));
    expect(find.text('Chọn sản phẩm để xem giá hôm nay'), findsOneWidget);
    await _pickProduct(t);
    expect(find.text('Loại 1'), findsOneWidget);
    expect(find.text('28.000 đ/kg'), findsOneWidget);
    expect(api.last('GET', '/api/app/price-board/today').url.queryParameters['productId'], 'p1');
  });

  testWidgets('đặt giá gửi đúng body', (t) async {
    final api = _api();
    await t.pumpWidget(wrap(api, const PriceBoardScreen()));
    await _pickProduct(t);
    await t.tap(find.text('Đặt giá').first);
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Loại hàng (vd: Loại 1, Hàng xô)'), 'Loại 1');
    await t.enterText(find.widgetWithText(TextFormField, 'Giá (đồng/kg)'), '30.000');
    await t.tap(find.widgetWithText(FilledButton, 'Đặt giá'));
    await t.pumpAndSettle();
    final body = api.lastBody('POST', '/api/app/price-board');
    expect(body['productId'], 'p1');
    expect(body['grade'], 'Loại 1');
    expect(body['unitPricePerKg'], 30000);
    expect(body['confirmLargeChange'], false);
    expect((body['clientRequestId'] as String).length, 36);
    expect(find.text('Đã đặt giá'), findsOneWidget);
  });

  testWidgets('giá đổi hơn 50% phải xác nhận rồi gửi confirmLargeChange', (t) async {
    final api = _api();
    await t.pumpWidget(wrap(api, const PriceBoardScreen()));
    await _pickProduct(t);
    await t.tap(find.text('Đặt giá').first);
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Loại hàng (vd: Loại 1, Hàng xô)'), 'Loại 1');
    await t.enterText(find.widgetWithText(TextFormField, 'Giá (đồng/kg)'), '100000');
    await t.tap(find.widgetWithText(FilledButton, 'Đặt giá'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'POST'), isEmpty);
    await t.tap(find.widgetWithText(FilledButton, 'Vẫn đặt'));
    await t.pumpAndSettle();
    expect(api.lastBody('POST', '/api/app/price-board')['confirmLargeChange'], true);
  });

  testWidgets('giá sai định dạng thì báo lỗi, không gọi API', (t) async {
    final api = _api();
    await t.pumpWidget(wrap(api, const PriceBoardScreen()));
    await _pickProduct(t);
    await t.tap(find.text('Đặt giá').first);
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Giá (đồng/kg)'), '20000000');
    await t.tap(find.widgetWithText(FilledButton, 'Đặt giá'));
    await t.pumpAndSettle();
    expect(find.text('Giá tối đa 10.000.000 đồng/kg'), findsOneWidget);
    expect(api.requests.where((r) => r.method == 'POST'), isEmpty);
  });

  testWidgets('lịch sử giá hiện theo ngày', (t) async {
    final api = _api();
    await t.pumpWidget(wrap(api, const PriceBoardScreen()));
    await _pickProduct(t);
    await t.tap(find.byTooltip('Lịch sử giá'));
    await t.pumpAndSettle();
    expect(find.text('29/12/2026'), findsOneWidget);
    expect(find.text('26.000 đ/kg'), findsOneWidget);
  });

  testWidgets('lỗi API hiện thông báo và nút Thử lại', (t) async {
    final api = FakeApi({
      'GET /api/app/products': (_) => (200, paged([{'id': 'p1', 'name': 'Sầu riêng Ri6'}])),
      'GET /api/app/price-board/today': (_) => (500, {'error': {'message': 'Không tải được bảng giá'}}),
    });
    await t.pumpWidget(wrap(api, const PriceBoardScreen()));
    await _pickProduct(t);
    expect(find.text('Không tải được bảng giá'), findsOneWidget);
    expect(find.text('Thử lại'), findsOneWidget);
  });
}
