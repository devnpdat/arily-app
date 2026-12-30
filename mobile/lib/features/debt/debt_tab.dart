import 'package:flutter/material.dart';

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
  _DebtData(this.rows, this.total);
  final List<_DebtRow> rows;
  final num total;
}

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
    final j = await c.getMap('api/app/farmer-debt-ledgers/balances', {
      'Filter': _query.isEmpty ? null : _query,
      'OnlyOutstanding': 'true',
      'SkipCount': 0,
      'MaxResultCount': _pageSize,
      'Sorting': 'Balance desc',
    });
    final items = (j['items'] is List ? j['items'] as List : const []).whereType<Map<String, dynamic>>();
    final rows = [
      for (final b in items)
        _DebtRow('${b['farmerId']}', '${b['farmerName'] ?? ''}', '${b['phoneNumber'] ?? ''}', asNum(b['balance']) ?? 0),
    ];
    return _DebtData(rows, asNum(j['totalOutstanding']) ?? 0);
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
