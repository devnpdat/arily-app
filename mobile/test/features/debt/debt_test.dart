import 'package:arily_mobile/features/debt/debt_tab.dart';
import 'package:arily_mobile/features/debt/farmer_debt_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers.dart';

Map<String, Object?> ledger(String id, String farmerId, int type, num amount, num balance) => {
      'id': id,
      'farmerId': farmerId,
      'ledgerType': type,
      'amount': amount,
      'runningBalance': balance,
      'transactionDate': '2026-12-29T03:00:00Z',
    };

void main() {
  testWidgets('tab công nợ: tổng còn nợ và danh sách theo số dư mới nhất', (t) async {
    final api = FakeApi({
      // Server đã tổng hợp: totalOutstanding lấy từ JSON (cao hơn tổng 2 dòng hiển thị vì còn các dòng ngoài trang).
      'GET /api/app/farmer-debt-ledgers/balances': (_) => (
            200,
            {
              'totalCount': 2,
              'totalOutstanding': 9000000,
              'items': [
                {'farmerId': '1', 'farmerName': 'Nguyễn Văn An', 'phoneNumber': '0900***001', 'balance': 4000000},
                {'farmerId': '2', 'farmerName': 'Trần Thị Bình', 'phoneNumber': '0900***002', 'balance': 2000000},
              ],
            }
          ),
    });
    await t.pumpWidget(wrap(api, const DebtTab()));
    await t.pumpAndSettle();
    expect(find.text('9.000.000 đ'), findsOneWidget); // tổng từ server
    expect(find.text('4.000.000 đ'), findsOneWidget);
    expect(find.text('2.000.000 đ'), findsOneWidget);
    expect(find.text('Nguyễn Văn An'), findsOneWidget);

    final req = api.requests.singleWhere((r) => r.url.path.endsWith('/farmer-debt-ledgers/balances'));
    expect(req.url.queryParameters['OnlyOutstanding'], 'true');
    expect(req.url.queryParameters['Sorting'], 'Balance desc');
    expect(req.url.queryParameters['MaxResultCount'], '200');
    expect(req.url.queryParameters.containsKey('Filter'), isFalse);
  });

  testWidgets('tab công nợ: lỗi API hiện message', (t) async {
    final api = FakeApi({
      'GET /api/app/farmer-debt-ledgers/balances': (_) => (403, {'error': {'message': 'Bạn không có quyền xem công nợ'}}),
    });
    await t.pumpWidget(wrap(api, const DebtTab()));
    await t.pumpAndSettle();
    expect(find.text('Bạn không có quyền xem công nợ'), findsOneWidget);
  });

  testWidgets('sổ nợ nông dân: dòng sổ, ghi trả tiền gửi đúng body', (t) async {
    var paid = false;
    final api = FakeApi({
      'GET /api/app/farmer-debt-ledgers': (_) => (
            200,
            paged(paid
                ? [ledger('x', '1', 4, -1000000, 4000000), ledger('c', '1', 1, 5000000, 5000000)]
                : [ledger('c', '1', 1, 5000000, 5000000)])
          ),
      'GET /api/app/farmer-payments': (_) => (200, paged([])),
      'POST /api/app/farmer-payments': (_) {
        paid = true;
        return (200, {'id': 'p1'});
      },
    });
    await t.pumpWidget(wrap(api, const FarmerDebtScreen(farmerId: '1', name: 'Nguyễn Văn An')));
    await t.pumpAndSettle();
    expect(find.text('Mua hàng'), findsOneWidget);
    expect(find.text('+5.000.000 đ'), findsOneWidget);

    await t.tap(find.text('Ghi trả tiền'));
    await t.pumpAndSettle();
    // Sai số tiền: báo lỗi, không gọi API.
    await t.tap(find.widgetWithText(FilledButton, 'Ghi trả tiền'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'POST'), isEmpty);

    await t.enterText(find.widgetWithText(TextFormField, 'Số tiền trả (đ) *'), '1.000.000');
    await t.tap(find.text('Chuyển khoản'));
    await t.enterText(find.widgetWithText(TextFormField, 'Ghi chú'), 'Trả đợt 1');
    await t.tap(find.widgetWithText(FilledButton, 'Ghi trả tiền'));
    await t.pumpAndSettle();

    final body = api.lastBody('POST', '/api/app/farmer-payments');
    expect(body['farmerId'], '1');
    expect(body['amount'], 1000000);
    expect(body['paymentMethod'], 2);
    expect(body['note'], 'Trả đợt 1');
    expect(body['paidAt'], isA<String>());
    // Về lại sổ nợ và đã tải lại: có dòng "Đã trả".
    expect(find.text('Đã trả'), findsOneWidget);
    expect(find.text('-1.000.000 đ'), findsOneWidget);
  });

  testWidgets('xoá lần trả cần xác nhận rồi gọi DELETE', (t) async {
    final api = FakeApi({
      'GET /api/app/farmer-debt-ledgers': (_) => (200, paged([])),
      'GET /api/app/farmer-payments': (_) => (
            200,
            paged([
              {'id': 'p1', 'farmerId': '1', 'amount': 700000, 'paymentMethod': 1, 'paidAt': '2026-12-29T03:00:00Z'}
            ])
          ),
      'DELETE /api/app/farmer-payments/p1': (_) => (204, null),
    });
    await t.pumpWidget(wrap(api, const FarmerDebtScreen(farmerId: '1', name: 'An')));
    await t.pumpAndSettle();
    expect(find.text('700.000 đ'), findsOneWidget);

    await t.tap(find.byTooltip('Xoá lần trả'));
    await t.pumpAndSettle();
    await t.tap(find.text('Thôi'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'DELETE'), isEmpty);

    await t.tap(find.byTooltip('Xoá lần trả'));
    await t.pumpAndSettle();
    await t.tap(find.widgetWithText(FilledButton, 'Xoá'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.method == 'DELETE').length, 1);
  });
}
