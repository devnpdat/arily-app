import 'package:arily_mobile/features/reports/expenses_screen.dart';
import 'package:arily_mobile/features/reports/notifications_screen.dart';
import 'package:arily_mobile/features/reports/reports_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../helpers.dart';

void main() {
  group('ReportsScreen', () {
    testWidgets('hiện tiền mua, bán, chi phí, lãi và gọi summary với from/to', (t) async {
      final api = FakeApi({
        'GET /api/app/business-ledger/summary': (req) => (
              200,
              {
                'total': {
                  'salesRevenue': 10000000,
                  'purchaseCost': 7000000,
                  'expenses': 500000,
                  'grossProfit': 2500000,
                  'expensesByCategory': [
                    {'category': 1, 'amount': 500000}
                  ],
                },
                'months': <Object>[],
              }
            ),
      });
      await t.pumpWidget(wrap(api, const ReportsScreen()));
      await t.pumpAndSettle();
      expect(find.text('10.000.000 đ'), findsOneWidget);
      expect(find.text('7.000.000 đ'), findsOneWidget);
      expect(find.text('2.500.000 đ'), findsOneWidget);
      expect(find.text('Vận chuyển'), findsOneWidget);
      final q = api.last('GET', '/api/app/business-ledger/summary').url.queryParameters;
      expect(q.containsKey('from'), isTrue);
      expect(q.containsKey('to'), isTrue);
    });

    testWidgets('lỗi API hiện message', (t) async {
      final api = FakeApi({
        'GET /api/app/business-ledger/summary': (req) => (500, {'error': {'message': 'Lỗi máy chủ báo cáo'}}),
      });
      await t.pumpWidget(wrap(api, const ReportsScreen()));
      await t.pumpAndSettle();
      expect(find.text('Lỗi máy chủ báo cáo'), findsOneWidget);
    });

    test('periodRange tháng trước', () {
      final (from, to) = periodRange(ReportPeriod.lastMonth, DateTime(2026, 1, 15));
      expect(from, DateTime(2025, 12, 1));
      expect(to, DateTime(2025, 12, 31));
    });
  });

  group('ExpensesScreen', () {
    final item = {
      'id': 'a1',
      'expenseDate': '2026-12-20',
      'category': 2,
      'amount': 300000,
      'note': 'Tiền công bốc xếp',
    };

    testWidgets('hiện danh sách và tổng', (t) async {
      final api = FakeApi({'GET /api/app/business-expenses': (req) => (200, paged([item]))});
      await t.pumpWidget(wrap(api, const ExpensesScreen()));
      await t.pumpAndSettle();
      expect(find.text('Nhân công · 300.000 đ'), findsOneWidget);
      expect(find.text('300.000 đ'), findsOneWidget); // tổng
      expect(find.textContaining('Tiền công bốc xếp'), findsOneWidget);
    });

    testWidgets('thêm mới gửi đúng body', (t) async {
      final api = FakeApi({
        'GET /api/app/business-expenses': (req) => (200, paged([item])),
        'POST /api/app/business-expenses': (req) => (200, item),
      });
      await t.pumpWidget(wrap(api, const ExpensesScreen()));
      await t.pumpAndSettle();
      await t.tap(find.text('Thêm chi phí'));
      await t.pumpAndSettle();
      await t.enterText(find.byType(EditableText).first, '50.000');
      await t.tap(find.text('Lưu'));
      await t.pumpAndSettle();
      final body = api.lastBody('POST', '/api/app/business-expenses');
      expect(body['amount'], 50000);
      expect(body['category'], 1);
      expect(body['expenseDate'], matches(RegExp(r'^\d{4}-\d{2}-\d{2}$')));
    });

    testWidgets('số tiền sai hiện lỗi, không gọi API', (t) async {
      final api = FakeApi({'GET /api/app/business-expenses': (req) => (200, paged([item]))});
      await t.pumpWidget(wrap(api, const ExpensesScreen()));
      await t.pumpAndSettle();
      await t.tap(find.text('Thêm chi phí'));
      await t.pumpAndSettle();
      await t.tap(find.text('Lưu'));
      await t.pumpAndSettle();
      expect(find.text('Nhập số tiền tạm ứng'), findsOneWidget);
      expect(api.requests.where((r) => r.method == 'POST'), isEmpty);
    });

    testWidgets('xoá phải xác nhận rồi gọi DELETE', (t) async {
      final api = FakeApi({
        'GET /api/app/business-expenses': (req) => (200, paged([item])),
        'DELETE /api/app/business-expenses/a1': (req) => (204, null),
      });
      await t.pumpWidget(wrap(api, const ExpensesScreen()));
      await t.pumpAndSettle();
      await t.tap(find.byTooltip('Xoá'));
      await t.pumpAndSettle();
      expect(api.requests.where((r) => r.method == 'DELETE'), isEmpty);
      await t.tap(find.text('Xoá').last);
      await t.pumpAndSettle();
      expect(api.requests.where((r) => r.method == 'DELETE'), hasLength(1));
    });

    testWidgets('lỗi API hiện message', (t) async {
      final api = FakeApi({
        'GET /api/app/business-expenses': (req) => (500, {'error': {'message': 'Không tải được chi phí'}}),
      });
      await t.pumpWidget(wrap(api, const ExpensesScreen()));
      await t.pumpAndSettle();
      expect(find.text('Không tải được chi phí'), findsOneWidget);
    });
  });

  group('NotificationsScreen', () {
    testWidgets('hiện danh sách, lỗi có nút gửi lại', (t) async {
      final api = FakeApi({
        'GET /api/app/notifications': (req) => (
              200,
              paged([
                {
                  'id': 'n1',
                  'templateCode': 'ticket',
                  'status': 3,
                  'channel': 1,
                  'lastError': 'Người nhận chưa đồng ý',
                  'creationTime': '2026-12-30T01:00:00Z',
                },
                {'id': 'n2', 'templateCode': 'debt-link', 'status': 2, 'channel': 1, 'creationTime': '2026-12-29T01:00:00Z'},
              ])
            ),
        'POST /api/app/notifications/n1/resend': (req) => (200, {'id': 'n1'}),
      });
      await t.pumpWidget(wrap(api, const NotificationsScreen()));
      await t.pumpAndSettle();
      expect(find.text('Phiếu cân gửi nông dân'), findsOneWidget);
      expect(find.text('Link công nợ gửi nông dân'), findsOneWidget);
      await t.tap(find.byTooltip('Gửi lại'));
      await t.pumpAndSettle();
      await t.tap(find.text('Gửi lại').last);
      await t.pumpAndSettle();
      expect(api.requests.where((r) => r.url.path == '/api/app/notifications/n1/resend'), hasLength(1));
    });

    testWidgets('lỗi API hiện message', (t) async {
      final api = FakeApi({
        'GET /api/app/notifications': (req) => (403, {'error': {'message': 'Bạn không có quyền xem thông báo'}}),
      });
      await t.pumpWidget(wrap(api, const NotificationsScreen()));
      await t.pumpAndSettle();
      expect(find.text('Bạn không có quyền xem thông báo'), findsOneWidget);
    });
  });
}
