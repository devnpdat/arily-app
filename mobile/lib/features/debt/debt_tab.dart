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
  _DebtData(this.rows);
  final List<_DebtRow> rows;
  num get total => rows.fold<num>(0, (s, r) => s + r.balance);
}

/// Tab công nợ: tổng còn nợ + danh sách nông dân còn nợ, tìm theo tên.
class DebtTab extends StatefulWidget {
  const DebtTab({super.key});

  @override
  State<DebtTab> createState() => _DebtTabState();
}

class _DebtTabState extends State<DebtTab> {
  static const _pageSize = 200;
  static const _maxLedgerRows = 2000;

  // Tăng _gen để AsyncLoader tạo lại và tải lại (AsyncLoaderState.reload của common đang lỗi setState trả Future).
  int _gen = 0;
  void _reload() => setState(() => _gen++);
  final _search = TextEditingController();
  String _query = '';

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  /// Số dư hiện tại của mỗi nông dân = RunningBalance của dòng sổ mới nhất.
  /// API sổ nợ trả dòng mới nhất trước nên lấy dòng đầu tiên gặp của từng farmerId.
  Future<_DebtData> _load() async {
    final c = api(context);
    final farmers = await c.getPaged(
      'api/app/farmers',
      query: {'Filter': _query.isEmpty ? null : _query},
      take: _pageSize,
      sorting: 'FullName',
    );
    final byId = {for (final f in farmers.items) '${f['id']}': f};
    final balances = <String, num>{};
    var skip = 0;
    while (skip < _maxLedgerRows) {
      final page = await c.getPaged('api/app/farmer-debt-ledgers', skip: skip, take: _pageSize);
      for (final l in page.items) {
        balances.putIfAbsent('${l['farmerId']}', () => asNum(l['runningBalance']) ?? 0);
      }
      skip += _pageSize;
      if (page.items.isEmpty || skip >= page.totalCount) break;
    }
    final rows = <_DebtRow>[];
    balances.forEach((id, balance) {
      final f = byId[id];
      if (f == null || balance == 0) return;
      rows.add(_DebtRow(id, '${f['fullName'] ?? ''}', '${f['phoneNumber'] ?? ''}', balance));
    });
    rows.sort((a, b) => b.balance.compareTo(a.balance));
    return _DebtData(rows);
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
            key: ValueKey(_gen),
            load: _load,
            builder: (context, data, reload) => RefreshIndicator(
              onRefresh: () async => _reload(),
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
