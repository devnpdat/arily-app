import 'package:flutter/material.dart';

import '../common/common.dart';
import '../debt/farmer_debt_screen.dart';
import 'farmer_form_screen.dart';
import 'farmers_screen.dart' show farmerStatusChip;
import 'garden_form_screen.dart';

class _Detail {
  _Detail(this.farmer, this.gardens, this.balance);
  final Map<String, dynamic> farmer;
  final List<Map<String, dynamic>> gardens;
  final num? balance;
}

/// Chi tiết nông dân: thông tin, sửa, vườn, số nợ hiện tại, nút xem công nợ.
class FarmerDetailScreen extends StatefulWidget {
  const FarmerDetailScreen({super.key, required this.farmerId, this.name = ''});
  final String farmerId;
  final String name;

  @override
  State<FarmerDetailScreen> createState() => _FarmerDetailScreenState();
}

class _FarmerDetailScreenState extends State<FarmerDetailScreen> {
  // Tăng _gen để AsyncLoader tạo lại và tải lại (AsyncLoaderState.reload của common đang lỗi setState trả Future).
  int _gen = 0;
  void _reload() => setState(() => _gen++);

  Future<_Detail> _load() async {
    final c = api(context);
    final id = widget.farmerId;
    final results = await Future.wait<Object?>([
      c.getMap('api/app/farmers/$id'),
      c.getPaged('api/app/farmers/$id/gardens', take: 100),
      // Dòng sổ mới nhất mang số dư hiện tại (backend sắp theo ngày giảm dần).
      c.getPaged('api/app/farmer-debt-ledgers', query: {'FarmerId': id}, take: 1),
    ]);
    final ledger = (results[2] as PagedResult).items;
    return _Detail(
      results[0] as Map<String, dynamic>,
      (results[1] as PagedResult).items,
      ledger.isEmpty ? 0 : asNum(ledger.first['runningBalance']),
    );
  }

  Future<void> _edit(Map<String, dynamic> farmer) async {
    final ok = await Navigator.of(context)
        .push<bool>(MaterialPageRoute(builder: (_) => FarmerFormScreen(farmer: farmer)));
    if (ok == true && mounted) _reload();
  }

  Future<void> _addGarden() async {
    final ok = await Navigator.of(context)
        .push<bool>(MaterialPageRoute(builder: (_) => GardenFormScreen(farmerId: widget.farmerId)));
    if (ok == true && mounted) _reload();
  }

  Future<void> _openDebt(String name) async {
    await Navigator.of(context)
        .push(MaterialPageRoute(builder: (_) => FarmerDebtScreen(farmerId: widget.farmerId, name: name)));
    if (mounted) _reload();
  }

  Widget _line(String label, String value) => value.isEmpty
      ? const SizedBox.shrink()
      : Padding(
          padding: const EdgeInsets.symmetric(vertical: 4),
          child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            SizedBox(width: 120, child: Text(label, style: const TextStyle(fontSize: 18, color: Colors.black54))),
            Expanded(child: Text(value, style: const TextStyle(fontSize: 20))),
          ]),
        );

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(widget.name.isEmpty ? 'Nông dân' : widget.name)),
      body: AsyncLoader<_Detail>(
        key: ValueKey(_gen),
        load: _load,
        builder: (context, d, reload) {
          final f = d.farmer;
          final name = (f['fullName'] ?? '') as String;
          final balance = d.balance;
          return RefreshIndicator(
            onRefresh: () async => _reload(),
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(16),
              children: [
                Row(children: [
                  Expanded(child: Text(name, style: const TextStyle(fontSize: 26, fontWeight: FontWeight.w800))),
                  farmerStatusChip(f['status']),
                ]),
                const SizedBox(height: 8),
                _line('Điện thoại', '${f['phoneNumber'] ?? ''}'),
                _line('Địa chỉ', '${f['address'] ?? ''}'),
                _line('Tên gọi khác', '${f['nickName'] ?? ''}'),
                _line('Mã', '${f['code'] ?? ''}'),
                _line('Ghi chú', '${f['note'] ?? ''}'),
                const SizedBox(height: 8),
                OutlinedButton.icon(
                  onPressed: () => _edit(f),
                  icon: const Icon(Icons.edit),
                  label: const Text('Sửa thông tin'),
                ),
                const SizedBox(height: 16),
                StatTile(
                  label: 'Còn nợ nông dân',
                  value: balance == null ? 'Chưa rõ' : formatVnd(balance),
                  color: (balance ?? 0) > 0 ? Colors.red.shade700 : Colors.green.shade800,
                  onTap: () => _openDebt(name),
                ),
                FilledButton.icon(
                  onPressed: () => _openDebt(name),
                  icon: const Icon(Icons.receipt_long),
                  label: const Text('Xem công nợ'),
                ),
                const SizedBox(height: 24),
                Row(children: [
                  const Expanded(
                      child: Text('Vườn', style: TextStyle(fontSize: 24, fontWeight: FontWeight.w700))),
                  FilledButton.icon(
                    style: FilledButton.styleFrom(minimumSize: const Size(140, 52)),
                    onPressed: _addGarden,
                    icon: const Icon(Icons.add),
                    label: const Text('Thêm vườn'),
                  ),
                ]),
                const SizedBox(height: 8),
                if (d.gardens.isEmpty)
                  const Padding(
                    padding: EdgeInsets.symmetric(vertical: 16),
                    child: Text('Chưa có vườn nào', style: TextStyle(fontSize: 20)),
                  ),
                for (final g in d.gardens)
                  Card(
                    child: ListTile(
                      title: Text('${g['gardenName'] ?? ''}',
                          style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
                      subtitle: Text(
                        asNum(g['areaHectare']) == null ? 'Chưa nhập diện tích' : '${formatQty(asNum(g['areaHectare']))} ha',
                        style: const TextStyle(fontSize: 18),
                      ),
                      trailing: g['status'] == 0
                          ? const Chip(label: Text('Ngừng'), visualDensity: VisualDensity.compact)
                          : null,
                    ),
                  ),
                const SizedBox(height: 24),
              ],
            ),
          );
        },
      ),
    );
  }
}
