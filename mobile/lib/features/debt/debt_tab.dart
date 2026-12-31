import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../api/api_contract.dart';
import '../../state/app_state.dart';
import '../common/common.dart';
import 'farmer_debt_screen.dart';

class _DebtRow {
  _DebtRow(this.farmerId, this.name, this.phone, this.balance);
  final String farmerId;
  final String name;
  final String phone;
  final num balance;
}

class _DebtData {
  _DebtData(this.rows, this.total, {this.cachedAt});
  final List<_DebtRow> rows;
  final num total;

  /// Khác null = đang xem bản lưu trên máy (mất mạng), giá trị là lúc cập nhật từ server.
  final DateTime? cachedAt;
}

List<_DebtRow> _rowsOf(List<Map<String, dynamic>> items) => [
      for (final b in items)
        _DebtRow('${b['farmerId']}', '${b['farmerName'] ?? ''}', '${b['phoneNumber'] ?? ''}', asNum(b['balance']) ?? 0),
    ];

/// Tab công nợ: tổng còn nợ + danh sách nông dân còn nợ, tìm theo tên.
class DebtTab extends StatefulWidget {
  const DebtTab({super.key});

  @override
  State<DebtTab> createState() => _DebtTabState();
}

class _DebtTabState extends State<DebtTab> {
  static const _pageSize = 200;

  final _loader = GlobalKey<AsyncLoaderState<_DebtData>>();
  void _reload() => _loader.currentState?.reload();
  final _search = TextEditingController();
  String _query = '';

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  /// Server đã tính số dư mỗi nông dân và tổng còn nợ (của mọi dòng khớp bộ lọc, không chỉ trang này).
  Future<_DebtData> _load() async {
    final c = api(context);
    final cache = context.read<AppState>().debtCache;
    final query = _query;
    try {
      final j = await c.getMap(ApiContract.debtBalancesPath, {
        'Filter': query.isEmpty ? null : query,
        'OnlyOutstanding': 'true',
        'SkipCount': 0,
        'MaxResultCount': _pageSize,
        'Sorting': 'Balance desc',
      });
      final items =
          (j['items'] is List ? j['items'] as List : const []).whereType<Map<String, dynamic>>().toList();
      final total = asNum(j['totalOutstanding']) ?? 0;
      // Chỉ lưu bản không lọc để bản lưu luôn là danh sách đầy đủ.
      if (query.isEmpty) await cache.saveBalances(items, total);
      return _DebtData(_rowsOf(items), total);
    } on ApiException catch (e) {
      if (!e.isNetwork) rethrow;
      final snap = await cache.loadBalances();
      if (snap == null) rethrow; // chưa từng tải: hiện "Cần mạng"
      var rows = _rowsOf(snap.items);
      if (query.isNotEmpty) {
        // Chỉ lọc hiển thị theo tên, số dư giữ nguyên như server đã trả.
        final q = query.toLowerCase();
        rows = rows.where((r) => r.name.toLowerCase().contains(q)).toList();
      }
      return _DebtData(rows, snap.total, cachedAt: snap.updatedAt);
    }
  }

  void _applySearch(String v) {
    _query = v.trim();
    _reload();
  }

  Future<void> _open(_DebtRow r) async {
    await Navigator.of(context)
        .push(MaterialPageRoute(builder: (_) => FarmerDebtScreen(farmerId: r.farmerId, name: r.name)));
    if (mounted) _reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Công nợ')),
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 12, 12, 0),
          child: TextField(
            controller: _search,
            textInputAction: TextInputAction.search,
            style: const TextStyle(fontSize: 20),
            decoration: InputDecoration(
              labelText: 'Tìm theo tên nông dân',
              prefixIcon: const Icon(Icons.search),
              suffixIcon: IconButton(
                tooltip: 'Xoá tìm kiếm',
                icon: const Icon(Icons.clear),
                onPressed: () {
                  _search.clear();
                  _applySearch('');
                },
              ),
            ),
            onSubmitted: _applySearch,
          ),
        ),
        Expanded(
          child: AsyncLoader<_DebtData>(
            key: _loader,
            load: _load,
            builder: (context, data, reload) => RefreshIndicator(
              onRefresh: reload,
              child: ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.only(bottom: 24),
                children: [
                  if (data.cachedAt != null) OfflineStamp(updatedAt: data.cachedAt!),
                  Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 8),
                    child: StatTile(
                      label: 'Tổng còn nợ nông dân',
                      value: formatVnd(data.total),
                      color: data.total > 0 ? Colors.red.shade700 : Colors.green.shade800,
                    ),
                  ),
                  if (data.rows.isEmpty)
                    const Padding(
                      padding: EdgeInsets.all(32),
                      child: Center(child: Text('Không có nông dân nào còn nợ', style: TextStyle(fontSize: 20))),
                    ),
                  for (final r in data.rows) ...[
                    ListTile(
                      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                      title: Text(r.name, style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w700)),
                      subtitle: Text(r.phone, style: const TextStyle(fontSize: 18)),
                      trailing: Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, children: [
                        const Text('Còn nợ', style: TextStyle(fontSize: 14)),
                        Text(formatVnd(r.balance),
                            style: TextStyle(
                                fontSize: 20,
                                fontWeight: FontWeight.w800,
                                color: r.balance > 0 ? Colors.red.shade700 : Colors.green.shade800)),
                      ]),
                      onTap: () => _open(r),
                    ),
                    const Divider(height: 1),
                  ],
                ],
              ),
            ),
          ),
        ),
      ]),
    );
  }
}
