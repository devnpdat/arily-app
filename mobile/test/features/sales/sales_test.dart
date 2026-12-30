import 'package:arily_mobile/features/sales/customers_screen.dart';
import 'package:arily_mobile/features/sales/sales_tab.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers.dart';

const _cid = '11111111-1111-1111-1111-111111111111';
const _pid = '22222222-2222-2222-2222-222222222222';

final _customer = {'id': _cid, 'code': 'KH1', 'fullName': 'Vựa Tư Béo', 'phoneNumber': '0900000001', 'customerType': 'yard', 'status': 1};

void tall(WidgetTester t) {
  t.view.physicalSize = const Size(800, 1800);
  t.view.devicePixelRatio = 1;
  addTearDown(t.view.reset);
}

void main() {
  testWidgets('Tab bán hàng hiện danh sách đơn với tên khách, tổng tiền và trạng thái', (t) async {
    final api = FakeApi({
      'GET /api/app/sales-orders': (_) => (
            200,
            paged([
              {'id': 'o1', 'orderNo': 'BH1', 'customerId': _cid, 'orderDate': '2026-12-30T00:00:00', 'netAmount': 1500000, 'status': 0},
            ])
          ),
      'GET /api/app/customers': (_) => (200, paged([_customer])),
    });
    await t.pumpWidget(wrap(api, const SalesTab()));
    await t.pumpAndSettle();
    expect(find.text('Vựa Tư Béo'), findsOneWidget);
    expect(find.textContaining('1.500.000'), findsOneWidget);
    expect(find.text('Nháp'), findsWidgets);
    expect(find.text('Khách hàng'), findsOneWidget);
  });

  testWidgets('Tab bán hàng hiện lỗi API', (t) async {
    final api = FakeApi({
      'GET /api/app/sales-orders': (_) => (500, {'error': {'message': 'Lỗi máy chủ thử'}}),
    });
    await t.pumpWidget(wrap(api, const SalesTab()));
    await t.pumpAndSettle();
    expect(find.textContaining('Lỗi máy chủ thử'), findsOneWidget);
    expect(find.text('Thử lại'), findsOneWidget);
  });

  testWidgets('Tạo đơn bán gửi đúng body', (t) async {
    tall(t);
    final api = FakeApi({
      'GET /api/app/sales-orders': (_) => (200, paged([])),
      'GET /api/app/customers': (_) => (200, paged([_customer])),
      'GET /api/app/products': (_) => (200, paged([{'id': _pid, 'name': 'Sầu riêng Ri6'}])),
      'GET /api/app/lots': (_) => (200, paged([])),
      'GET /api/app/inventory-lots': (_) => (200, paged([])),
      'POST /api/app/sales-orders': (_) => (200, {'id': 'o9'}),
    });
    await t.pumpWidget(wrap(api, const SalesTab()));
    await t.pumpAndSettle();
    await t.tap(find.text('Tạo đơn bán'));
    await t.pumpAndSettle();

    await t.tap(find.text('Chọn khách hàng *'));
    await t.pumpAndSettle();
    await t.tap(find.text('Vựa Tư Béo'));
    await t.pumpAndSettle();

    await t.tap(find.text('Thêm dòng hàng'));
    await t.pumpAndSettle();
    await t.tap(find.text('Sản phẩm *'));
    await t.pumpAndSettle();
    await t.tap(find.text('Sầu riêng Ri6').last);
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Số kg *'), '10,5');
    await t.enterText(find.widgetWithText(TextFormField, 'Giá mỗi kg (đồng) *'), '50.000');
    await t.pump();
    expect(find.textContaining('525.000'), findsOneWidget);
    await t.tap(find.text('Xong'));
    await t.pumpAndSettle();

    await t.tap(find.text('Lưu đơn'));
    await t.pumpAndSettle();

    final body = api.lastBody('POST', '/api/app/sales-orders');
    expect(body['customerId'], _cid);
    expect(body['paymentMethod'], 1);
    final d = (body['details'] as List).single as Map;
    expect(d['productId'], _pid);
    expect(d['lotId'], isNull);
    expect(d['quantityKg'], 10.5);
    expect(d['unitPrice'], 50000);
  });

  testWidgets('Danh sách khách hiện khách và lọc bằng Filter', (t) async {
    final api = FakeApi({'GET /api/app/customers': (_) => (200, paged([_customer]))});
    await t.pumpWidget(wrap(api, const CustomersScreen()));
    await t.pumpAndSettle();
    expect(find.text('Vựa Tư Béo'), findsOneWidget);
    await t.enterText(find.byType(TextField), 'Tư');
    await t.testTextInput.receiveAction(TextInputAction.search);
    await t.pumpAndSettle();
    expect(api.requests.last.url.queryParameters['Filter'], 'Tư');
  });

  testWidgets('Thêm khách gửi đúng body', (t) async {
    tall(t);
    final api = FakeApi({
      'GET /api/app/customers': (_) => (200, paged([])),
      'POST /api/app/customers': (_) => (200, {'id': _cid}),
    });
    await t.pumpWidget(wrap(api, const CustomersScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Thêm khách'));
    await t.pumpAndSettle();

    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();
    expect(find.text('Nhập tên khách hàng'), findsOneWidget);

    await t.enterText(find.widgetWithText(TextFormField, 'Tên khách hàng *'), 'Chợ Bình Điền');
    await t.enterText(find.widgetWithText(TextFormField, 'Số điện thoại'), '0911222333');
    await t.enterText(find.widgetWithText(TextFormField, 'Mã số thuế'), '0123456789');
    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();

    final b = api.lastBody('POST', '/api/app/customers');
    expect(b['fullName'], 'Chợ Bình Điền');
    expect(b['phoneNumber'], '0911222333');
    expect(b['taxCode'], '0123456789');
    expect((b['code'] as String).isNotEmpty, true);
    expect(b['status'], 1);
  });

  testWidgets('Thêm khách lỗi API hiện message', (t) async {
    tall(t);
    final api = FakeApi({
      'GET /api/app/customers': (_) => (200, paged([])),
      'POST /api/app/customers': (_) => (400, {'error': {'message': 'Mã khách đã tồn tại'}}),
    });
    await t.pumpWidget(wrap(api, const CustomersScreen()));
    await t.pumpAndSettle();
    await t.tap(find.text('Thêm khách'));
    await t.pumpAndSettle();
    await t.enterText(find.widgetWithText(TextFormField, 'Tên khách hàng *'), 'A');
    await t.tap(find.text('Lưu'));
    await t.pumpAndSettle();
    expect(find.text('Mã khách đã tồn tại'), findsOneWidget);
  });

  testWidgets('Chi tiết khách hiện công nợ còn phải thu và đơn bán', (t) async {
    final api = FakeApi({
      'GET /api/app/customers/$_cid': (_) => (200, _customer),
      'GET /api/app/customer-debt-ledgers': (_) => (
            200,
            paged([
              {'id': 'l1', 'ledgerType': 1, 'amount': 2000000, 'runningBalance': 2000000, 'transactionDate': '2026-12-29T00:00:00', 'referenceNo': 'BH1'},
            ])
          ),
      'GET /api/app/sales-orders': (_) => (
            200,
            paged([
              {'id': 'o1', 'orderNo': 'BH1', 'customerId': _cid, 'orderDate': '2026-12-29T00:00:00', 'netAmount': 2000000, 'status': 2},
            ])
          ),
    });
    await t.pumpWidget(wrap(api, const CustomerDetailScreen(customerId: _cid)));
    await t.pumpAndSettle();
    expect(find.text('Còn phải thu'), findsOneWidget);
    expect(find.text('2.000.000 đ'), findsOneWidget);
    expect(find.text('Đã giao'), findsOneWidget);
    expect(api.last('GET', '/api/app/customer-debt-ledgers').url.queryParameters['CustomerId'], _cid);
  });

  testWidgets('Huỷ đơn có hỏi xác nhận rồi gọi cancel', (t) async {
    final api = FakeApi({
      'GET /api/app/sales-orders/o1': (_) => (
            200,
            {'id': 'o1', 'orderNo': 'BH1', 'customerId': _cid, 'orderDate': '2026-12-30T00:00:00', 'status': 1, 'details': []}
          ),
      'GET /api/app/customers/$_cid': (_) => (200, _customer),
      'GET /api/app/products': (_) => (200, paged([])),
      'GET /api/app/lots': (_) => (200, paged([])),
      'POST /api/app/sales-orders/o1/cancel': (_) => (200, {'id': 'o1'}),
    });
    await t.pumpWidget(wrap(api, const OrderDetailScreen(orderId: 'o1')));
    await t.pumpAndSettle();
    await t.tap(find.text('Huỷ đơn'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.url.path.endsWith('/cancel')), isEmpty);
    await t.tap(find.widgetWithText(FilledButton, 'Huỷ đơn'));
    await t.pumpAndSettle();
    expect(api.requests.where((r) => r.url.path.endsWith('/cancel')), hasLength(1));
  });
}
