import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../state/app_state.dart';
import '../../ui/printer_select_screen.dart';
import '../farmers/farmers_screen.dart';
import '../purchase/collection_sessions_screen.dart';
import '../purchase/price_board_screen.dart';
import '../purchase/purchase_orders_screen.dart';
import '../purchase/purchase_statements_screen.dart';
import '../reports/expenses_screen.dart';
import '../reports/notifications_screen.dart';
import '../reports/reports_screen.dart';
import '../sales/customers_screen.dart';

/// Tab "Thêm": lối vào các màn ít dùng hằng ngày.
class MoreTab extends StatelessWidget {
  const MoreTab({super.key});

  @override
  Widget build(BuildContext context) {
    void go(Widget w) => Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => w));
    Widget item(IconData icon, String title, Widget screen) => ListTile(
          leading: Icon(icon, size: 32),
          title: Text(title, style: const TextStyle(fontSize: 20)),
          trailing: const Icon(Icons.chevron_right),
          minVerticalPadding: 16,
          onTap: () => go(screen),
        );
    return Scaffold(
      appBar: AppBar(title: const Text('Thêm')),
      body: ListView(children: [
        item(Icons.bar_chart, 'Báo cáo lãi lỗ', const ReportsScreen()),
        item(Icons.price_change, 'Bảng giá hôm nay', const PriceBoardScreen()),
        item(Icons.people, 'Nông dân', const FarmersScreen()),
        item(Icons.receipt_long, 'Đơn mua', const PurchaseOrdersScreen()),
        item(Icons.event_note, 'Phiên thu mua', const CollectionSessionsScreen()),
        item(Icons.description, 'Bảng kê thu mua', const PurchaseStatementsScreen()),
        item(Icons.storefront, 'Khách hàng', const CustomersScreen()),
        item(Icons.payments, 'Chi phí', const ExpensesScreen()),
        item(Icons.notifications, 'Thông báo', const NotificationsScreen()),
        item(Icons.print, 'Máy in', const PrinterSelectScreen()),
        const Divider(),
        ListTile(
          leading: const Icon(Icons.logout, size: 32),
          title: const Text('Đăng xuất', style: TextStyle(fontSize: 20)),
          minVerticalPadding: 16,
          onTap: () => context.read<AppState>().logout(),
        ),
      ]),
    );
  }
}
