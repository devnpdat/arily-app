import 'package:flutter/material.dart';

import '../common/common.dart';
import 'inventory_data.dart';
import 'loss_adjustments_screen.dart';
import 'lot_detail_screen.dart';
import 'warehouses_screen.dart';

class _Inv {
  _Inv(this.warehouses, this.items, this.total, this.lots, this.products);
  final List<Map<String, dynamic>> warehouses;
  final List<Map<String, dynamic>> items;
  final int total;
  final Map<String, Map<String, dynamic>> lots;
  final Map<String, Map<String, dynamic>> products;
}

/// Tab Kho: tồn theo lô, lọc theo kho; vào Kho / Hao hụt từ AppBar.
class InventoryTab extends StatefulWidget {
  const InventoryTab({super.key});

  @override
  State<InventoryTab> createState() => _InventoryTabState();
}

class _InventoryTabState extends State<InventoryTab> {
  String? _warehouseId;
  int _gen = 0;

  Future<_Inv> _load() async {
    final c = api(context);
    final r = await Future.wait<Object>([
      c.getPaged('api/app/warehouses', take: 100),
      c.getPaged('api/app/inventory-lots', query: {'WarehouseId': _warehouseId}, take: 200),
      loadById(c, 'api/app/lots'),
      loadById(c, 'api/app/products'),
    ]);
    final inv = r[1] as PagedResult;
    return _Inv(
      (r[0] as PagedResult).items,
      inv.items,
      inv.totalCount,
      r[2] as Map<String, Map<String, dynamic>>,
      r[3] as Map<String, Map<String, dynamic>>,
    );
  }

  Future<void> _open(Widget screen) async {
    await Navigator.push(context, MaterialPageRoute<void>(builder: (_) => screen));
    if (mounted) setState(() => _gen++);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Tồn kho'),
        actions: [
          TextButton.icon(
            onPressed: () => _open(const WarehousesScreen()),
            icon: const Icon(Icons.warehouse_outlined),
            label: const Text('Kho', style: TextStyle(fontSize: 18)),
          ),
          TextButton.icon(
            onPressed: () => _open(const LossAdjustmentsScreen()),
            icon: const Icon(Icons.trending_down),
            label: const Text('Hao hụt', style: TextStyle(fontSize: 18)),
          ),
        ],
      ),
      body: AsyncLoader<_Inv>(
        key: ValueKey('$_warehouseId-$_gen'),
        load: _load,
        builder: (context, d, reload) {
          final totalKg = d.items.fold<num>(0, (s, e) => s + (asNum(e['availableQuantityKg']) ?? 0));
          return RefreshIndicator(
            onRefresh: reload,
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(12),
              children: [
                DropdownButtonFormField<String?>(
                  initialValue: _warehouseId,
                  isExpanded: true,
                  decoration: const InputDecoration(labelText: 'Kho'),
                  style: const TextStyle(fontSize: 20, color: Colors.black),
                  items: [
                    const DropdownMenuItem<String?>(value: null, child: Text('Tất cả kho')),
                    for (final w in d.warehouses)
                      DropdownMenuItem<String?>(
                          value: '${w['id']}', child: Text('${w['name']}', overflow: TextOverflow.ellipsis)),
                  ],
                  onChanged: (v) => setState(() => _warehouseId = v),
                ),
                const SizedBox(height: 8),
                Row(children: [
                  Expanded(child: StatTile(label: 'Tổng tồn', value: '${formatQty(totalKg)} kg')),
                  Expanded(child: StatTile(label: 'Số lô đang có', value: '${d.total}')),
                ]),
                if (d.items.isEmpty)
                  const Padding(
                    padding: EdgeInsets.only(top: 48),
                    child: Center(child: Text('Chưa có hàng tồn', style: TextStyle(fontSize: 20))),
                  ),
                for (final e in d.items) _row(d, e),
              ],
            ),
          );
        },
      ),
    );
  }

  Widget _row(_Inv d, Map<String, dynamic> e) {
    final lot = d.lots['${e['lotId']}'];
    final wh = d.warehouses.where((w) => w['id'] == e['warehouseId']).firstOrNull;
    final code = lotLabel(d.lots, e['lotId']);
    return Card(
      child: InkWell(
        onTap: () => _open(LotDetailScreen(lotId: '${e['lotId']}', lotCode: code)),
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Row(children: [
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(code, style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w800)),
                Text(productLabel(d.products, e['productId']), style: const TextStyle(fontSize: 18)),
                Text('Kho: ${wh?['name'] ?? '-'}', style: const TextStyle(fontSize: 16)),
                if (lot != null)
                  Text('Nhập ngày ${formatDate(lot['receivedAt'])}', style: const TextStyle(fontSize: 16)),
              ]),
            ),
            Column(crossAxisAlignment: CrossAxisAlignment.end, children: [
              Text('${formatQty(asNum(e['availableQuantityKg']))} kg',
                  style: const TextStyle(fontSize: 24, fontWeight: FontWeight.w800)),
              const Text('còn lại', style: TextStyle(fontSize: 16)),
            ]),
          ]),
        ),
      ),
    );
  }
}
