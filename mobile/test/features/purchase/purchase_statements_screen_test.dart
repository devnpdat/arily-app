import 'package:arily_mobile/features/purchase/purchase_statements_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers.dart';
import 'tall.dart';

Map<String, Object?> _stmt({int status = 0, bool lines = false}) => {
      'id': 'b1',
      'no': 'BK-001',
      'periodFrom': '2026-12-01',
      'periodTo': '2026-12-15',
      'status': status,
      'placeOfPurchase': 'Chợ đầu mối',
      'totalAmount': 3000000,
      'lineCount': 1,
      'lines': lines
          ? [
              {
                'lineNo': 1,
                'purchaseOrderId': 'o1',
                'purchaseDate': '2026-12-05',
                'sellerName': 'Nguyễn Văn Ba',
                'itemName': 'Sầu riêng Ri6',
                'quantityKg': 100,
                'unitPrice': 30000,
                'amount': 3000000,
              }
            ]
          : [],
    };

FakeApi _api({int status = 0}) {
  var current = status;
  return FakeApi({
    'GET /api/app/purchase-statements': (_) => (200, paged([_stmt(status: current)])),
    'GET /api/app/purchase-statements/b1': (_) => (200, _stmt(status: current, lines: true)),
    'POST /api/app/purchase-statements': (_) => (200, _stmt()),
    'PUT /api/app/purchase-statements/b1/regenerate': (_) => (200, _stmt(lines: true)),
    'POST /api/app/purchase-statements/b1/lock': (_) {
      current = 1;
      return (200, _stmt(status: 1, lines: true));
    },
    'DELETE /api/app/purchase-statements/b1': (_) => (204, null),
  });
}

void main() {
  testWidgets('hiện danh sách bảng kê', (t) async {
    tall(t);
    await t.pumpWidget(wrap(_api(), const PurchaseStatementsScreen()));
    await t.pumpAndSettle();
    expect(find.text('01/12/2026 → 15/12/2026'), findsOneWidget);
    expect(find.textContaining('BK-001'), findsOneWidget);
    expect(find.textContaining('3.000.000 đ'), findsOneWidget);
  });

  testWidgets('tạo bảng kê gửi đúng body', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseStatementsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Tạo bảng kê'));
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Nơi thu mua (không bắt buộc)'), 'Chợ đầu mối');
    await t.tap(find.widgetWithText(FilledButton, 'Tạo bảng kê'));
    await t.pumpAndSettle();
    final body = api.lastBody('POST', '/api/app/purchase-statements');
    expect(body['periodFrom'], matches(RegExp(r'^\d{4}-\d{2}-\d{2}$')));
    expect(body['periodTo'], matches(RegExp(r'^\d{4}-\d{2}-\d{2}$')));
    expect(body['placeOfPurchase'], 'Chợ đầu mối');
    expect(find.text('Đã tạo bảng kê'), findsOneWidget);
    expect(find.text('Bảng kê thu mua'), findsOneWidget);
  });

  testWidgets('chi tiết hiện các dòng và tổng', (t) async {
    tall(t);
    await t.pumpWidget(wrap(_api(), const PurchaseStatementsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('01/12/2026 → 15/12/2026'));
    await t.pumpAndSettle();
    expect(find.textContaining('Nguyễn Văn Ba'), findsOneWidget);
    expect(find.text('Tổng tiền (1 dòng)'), findsOneWidget);
    expect(find.widgetWithText(FilledButton, 'Khoá bảng kê'), findsOneWidget);
  });

  testWidgets('tính lại gọi PUT regenerate với kỳ cũ', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseStatementsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('01/12/2026 → 15/12/2026'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(OutlinedButton, 'Tính lại'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(FilledButton, 'Tính lại'));
    await t.pumpAndSettle();
    final body = api.lastBody('PUT', '/api/app/purchase-statements/b1/regenerate');
    expect(body['periodFrom'], '2026-12-01');
    expect(body['periodTo'], '2026-12-15');
    expect(body['placeOfPurchase'], 'Chợ đầu mối');
  });

  testWidgets('khoá bảng kê phải confirm; sau khoá mất nút sửa/xoá', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseStatementsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('01/12/2026 → 15/12/2026'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(FilledButton, 'Khoá bảng kê'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.url.path.endsWith('/lock')), isEmpty);
    await t.tap(find.widgetWithText(FilledButton, 'Khoá'));
    await t.pumpAndSettle();
    expect(api.requests.any((r) => r.method == 'POST' && r.url.path.endsWith('/b1/lock')), isTrue);
    expect(find.text('Xoá bảng kê'), findsNothing);
    expect(find.text('Đã khoá'), findsOneWidget);
  });

  testWidgets('xoá bảng kê nháp có confirm', (t) async {
    tall(t);
    final api = _api();
    await t.pumpWidget(wrap(api, const PurchaseStatementsScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('01/12/2026 → 15/12/2026'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(OutlinedButton, 'Xoá bảng kê'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'DELETE'), isEmpty);
    await t.tap(find.widgetWithText(FilledButton, 'Xoá'));
    await t.pumpAndSettle();
    expect(api.requests.any((r) => r.method == 'DELETE' && r.url.path.endsWith('/b1')), isTrue);
    expect(find.text('Bảng kê thu mua'), findsOneWidget);
  });

  testWidgets('lỗi API hiện message', (t) async {
    tall(t);
    final api = FakeApi({
      'GET /api/app/purchase-statements': (_) => (400, {'error': {'message': 'Kỳ bảng kê không hợp lệ'}}),
    });
    await t.pumpWidget(wrap(api, const PurchaseStatementsScreen()));
    await t.pumpAndSettle();
    expect(find.text('Kỳ bảng kê không hợp lệ'), findsOneWidget);
  });
}
