import 'package:arily_mobile/api/api_contract.dart';
import 'package:arily_mobile/data/models.dart';
import 'package:arily_mobile/features/debt/debt_tab.dart';
import 'package:arily_mobile/features/debt/farmer_debt_screen.dart';
import 'package:arily_mobile/features/debt/payment_form_screen.dart';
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

(int, Object?) _balances(Object? _) => (
      200,
      {
        'totalCount': 2,
        'totalOutstanding': 9000000,
        'items': [
          {'farmerId': '1', 'farmerName': 'Nguyễn Văn An', 'phoneNumber': '0900***001', 'balance': 4000000},
          {'farmerId': '2', 'farmerName': 'Trần Thị Bình', 'phoneNumber': '0900***002', 'balance': 2000000},
        ],
      }
    );

void main() {
  testWidgets('tab công nợ: tổng còn nợ và danh sách theo số dư mới nhất', (t) async {
    final api = FakeApi({'GET /api/app/farmer-debt-ledgers/balances': _balances});
    final state = await makeAppState();
    await t.pumpWidget(wrapWithState(api, state, const DebtTab()));
    await t.pumpAndSettle();
    expect(find.text('9.000.000 đ'), findsOneWidget); // tổng từ server
    expect(find.text('4.000.000 đ'), findsOneWidget);
    expect(find.text('2.000.000 đ'), findsOneWidget);
    expect(find.text('Nguyễn Văn An'), findsOneWidget);
    expect(find.textContaining('Cập nhật lúc'), findsNothing);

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
    final state = await makeAppState();
    await t.pumpWidget(wrapWithState(api, state, const DebtTab()));
    await t.pumpAndSettle();
    expect(find.text('Bạn không có quyền xem công nợ'), findsOneWidget);
  });

  testWidgets('tab công nợ: mất mạng thì hiện bản đã lưu kèm "Cập nhật lúc", số dư giữ nguyên', (t) async {
    final api = FakeApi({'GET /api/app/farmer-debt-ledgers/balances': _balances});
    final state = await makeAppState();
    await t.pumpWidget(wrapWithState(api, state, const DebtTab()));
    await t.pumpAndSettle();

    // Mở lại màn khi mất mạng.
    api.offline = true;
    await t.pumpWidget(wrapWithState(api, state, const SizedBox()));
    await t.pumpWidget(wrapWithState(api, state, const DebtTab()));
    await t.pumpAndSettle();
    expect(find.textContaining('Cập nhật lúc'), findsOneWidget);
    expect(find.text('9.000.000 đ'), findsOneWidget);
    expect(find.text('4.000.000 đ'), findsOneWidget);
    expect(find.text('Cần mạng'), findsNothing);
  });

  testWidgets('tab công nợ: mất mạng và chưa từng tải thì hiện "Cần mạng"', (t) async {
    final api = FakeApi({})..offline = true;
    final state = await makeAppState();
    await t.pumpWidget(wrapWithState(api, state, const DebtTab()));
    await t.pumpAndSettle();
    expect(find.text('Cần mạng'), findsOneWidget);
    expect(find.text('Thử lại'), findsOneWidget);
  });

  testWidgets('ghi trả tiền: lưu vào hàng đợi offline, không POST trực tiếp', (t) async {
    final api = FakeApi({
      'GET /api/app/farmer-debt-ledgers': (_) => (200, paged([ledger('c', '1', 1, 5000000, 5000000)])),
      'GET /api/app/farmer-payments': (_) => (200, paged([])),
    });
    final state = await makeAppState();
    await t.pumpWidget(wrapWithState(api, state, const FarmerDebtScreen(farmerId: '1', name: 'Nguyễn Văn An')));
    await t.pumpAndSettle();
    expect(find.text('Mua hàng'), findsOneWidget);
    expect(find.text('+5.000.000 đ'), findsOneWidget);

    await t.tap(find.text('Ghi trả tiền'));
    await t.pumpAndSettle();
    // Sai số tiền: báo lỗi, chưa lưu gì.
    await t.tap(find.widgetWithText(FilledButton, 'Ghi trả tiền'));
    await t.pumpAndSettle();
    expect(find.text('Nhập số tiền trả'), findsOneWidget);
    expect(state.payments, isEmpty);

    await t.enterText(find.widgetWithText(TextFormField, 'Số tiền trả (đ) *'), '1.000.000');
    await t.tap(find.text('Chuyển khoản'));
    await t.enterText(find.widgetWithText(TextFormField, 'Ghi chú'), 'Trả đợt 1');
    await t.tap(find.widgetWithText(FilledButton, 'Ghi trả tiền'));
    await t.pumpAndSettle();

    expect(api.requests.where((r) => r.method == 'POST'), isEmpty);
    expect(state.payments.length, 1);
    final item = state.payments.single;
    expect(item.type, ApiContract.typeFarmerPayment);
    expect(item.clientRequestId, matches(RegExp(r'^[0-9a-f]{32}$')));
    final d = FarmerPaymentData.fromPayload(item.payload);
    expect(d.farmerId, '1');
    expect(d.amount, 1000000);
    expect(d.paymentMethod, 'BankTransfer');
    expect(d.note, 'Trả đợt 1');
    // Về sổ nợ: khoản chưa gửi hiện riêng, số dư vẫn do server tính.
    expect(find.text('1.000.000 đ'), findsOneWidget);
    expect(find.textContaining('Chưa gửi'), findsOneWidget);
    expect(find.text('Còn nợ nông dân'), findsOneWidget);
  });

  testWidgets('sổ nợ nông dân: mất mạng thì hiện bản đã lưu và các khoản trả chưa gửi', (t) async {
    final api = FakeApi({
      'GET /api/app/farmer-debt-ledgers': (_) => (200, paged([ledger('c', '1', 1, 5000000, 5000000)])),
      'GET /api/app/farmer-payments': (_) => (200, paged([])),
    });
    final state = await makeAppState();
    await t.pumpWidget(wrapWithState(api, state, const FarmerDebtScreen(farmerId: '1', name: 'An')));
    await t.pumpAndSettle();

    api.offline = true;
    await state.createFarmerPayment(farmerId: '1', amount: 700000);
    await t.pumpWidget(wrapWithState(api, state, const SizedBox()));
    await t.pumpWidget(wrapWithState(api, state, const FarmerDebtScreen(farmerId: '1', name: 'An')));
    await t.pumpAndSettle();
    expect(find.textContaining('Cập nhật lúc'), findsOneWidget);
    expect(find.text('+5.000.000 đ'), findsOneWidget);
    expect(find.text('700.000 đ'), findsOneWidget);
    expect(find.textContaining('Chưa gửi'), findsOneWidget);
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
    final state = await makeAppState();
    await t.pumpWidget(wrapWithState(api, state, const FarmerDebtScreen(farmerId: '1', name: 'An')));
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

  testWidgets('ghi trả tiền cho nông dân chưa đồng bộ: báo SnackBar, ở lại form', (t) async {
    final state = await makeAppState();
    final item = await state.createFarmer(fullName: 'Lê Văn Cường', phoneNumber: '0912345678');
    await t.pumpWidget(wrapWithState(
        FakeApi({}), state, PaymentFormScreen(farmerId: item.clientRequestId, farmerName: 'Lê Văn Cường')));
    await t.pumpAndSettle();

    await t.enterText(find.widgetWithText(TextFormField, 'Số tiền trả (đ) *'), '100000');
    await t.tap(find.widgetWithText(FilledButton, 'Ghi trả tiền'));
    await t.pumpAndSettle();

    expect(find.text(ApiContract.farmerNotSyncedMessage), findsOneWidget);
    expect(find.widgetWithText(FilledButton, 'Ghi trả tiền'), findsOneWidget);
    expect(t.takeException(), isNull);
    expect(state.payments, isEmpty);
  });
}
