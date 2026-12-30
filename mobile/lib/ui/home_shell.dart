import 'package:flutter/material.dart';

import '../features/debt/debt_tab.dart';
import '../features/inventory/inventory_tab.dart';
import '../features/more/more_tab.dart';
import '../features/sales/sales_tab.dart';
import 'ticket_list_screen.dart';

/// Khung chính sau đăng nhập: 5 tab dưới, mỗi tab giữ trạng thái riêng.
class HomeShell extends StatefulWidget {
  const HomeShell({super.key});

  @override
  State<HomeShell> createState() => _HomeShellState();
}

class _HomeShellState extends State<HomeShell> {
  int _index = 0;
  // Tab chỉ dựng khi mở lần đầu (đỡ gọi API khi chưa cần).
  final _built = <int>{0};

  static const _tabs = <Widget>[
    TicketListScreen(),
    InventoryTab(),
    SalesTab(),
    DebtTab(),
    MoreTab(),
  ];

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: IndexedStack(
        index: _index,
        children: [
          for (var i = 0; i < _tabs.length; i++) _built.contains(i) ? _tabs[i] : const SizedBox.shrink(),
        ],
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _index,
        onDestinationSelected: (i) => setState(() {
          _index = i;
          _built.add(i);
        }),
        destinations: const [
          NavigationDestination(icon: Icon(Icons.scale), label: 'Thu mua'),
          NavigationDestination(icon: Icon(Icons.warehouse), label: 'Kho'),
          NavigationDestination(icon: Icon(Icons.local_shipping), label: 'Bán hàng'),
          NavigationDestination(icon: Icon(Icons.account_balance_wallet), label: 'Công nợ'),
          NavigationDestination(icon: Icon(Icons.menu), label: 'Thêm'),
        ],
      ),
    );
  }
}
