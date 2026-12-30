import 'package:flutter/material.dart';

import '../common/common.dart';
import 'expenses_screen.dart' show expenseCategoryLabel;

enum ReportPeriod { today, week, thisMonth, lastMonth }

String _periodLabel(ReportPeriod p) => switch (p) {
      ReportPeriod.today => 'Hôm nay',
      ReportPeriod.week => '7 ngày',
      ReportPeriod.thisMonth => 'Tháng này',
      ReportPeriod.lastMonth => 'Tháng trước',
    };

/// Khoảng ngày (gồm hai đầu) của kỳ báo cáo, tính theo [now].
(DateTime, DateTime) periodRange(ReportPeriod p, DateTime now) {
  final today = DateTime(now.year, now.month, now.day);
  return switch (p) {
    ReportPeriod.today => (today, today),
    ReportPeriod.week => (today.subtract(const Duration(days: 6)), today),
    ReportPeriod.thisMonth => (DateTime(now.year, now.month, 1), today),
    ReportPeriod.lastMonth => (DateTime(now.year, now.month - 1, 1), DateTime(now.year, now.month, 0)),
  };
}

/// Báo cáo tiền mua / bán / chi phí / lãi theo kỳ (GET /api/app/business-ledger/summary).
class ReportsScreen extends StatefulWidget {
  const ReportsScreen({super.key});

  @override
  State<ReportsScreen> createState() => _ReportsScreenState();
}

class _ReportsScreenState extends State<ReportsScreen> {
  ReportPeriod _period = ReportPeriod.thisMonth;
  // Đổi _gen để tải lại (tránh AsyncLoaderState.reload: setState trả về Future).
  int _gen = 0;

  Future<Map<String, dynamic>> _load() {
    final (from, to) = periodRange(_period, DateTime.now());
    return api(context).getMap('/api/app/business-ledger/summary', {'from': isoDate(from), 'to': isoDate(to)});
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Báo cáo')),
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 12, 12, 4),
          child: Wrap(spacing: 8, runSpacing: 8, children: [
            for (final p in ReportPeriod.values)
              ChoiceChip(
                label: Text(_periodLabel(p), style: const TextStyle(fontSize: 18)),
                selected: _period == p,
                onSelected: (_) => setState(() => _period = p),
              ),
          ]),
        ),
        Expanded(
          child: AsyncLoader<Map<String, dynamic>>(
            key: ValueKey((_period, _gen)),
            load: _load,
            builder: (context, data, reload) => RefreshIndicator(
              onRefresh: () async => setState(() => _gen++),
              child: _SummaryBody(data: data),
            ),
          ),
        ),
      ]),
    );
  }
}

class _SummaryBody extends StatelessWidget {
  const _SummaryBody({required this.data});
  final Map<String, dynamic> data;

  @override
  Widget build(BuildContext context) {
    final total = (data['total'] as Map?)?.cast<String, dynamic>() ?? const <String, dynamic>{};
    num n(String k) => asNum(total[k]) ?? 0;
    final profit = n('grossProfit');
    final months = ((data['months'] as List?) ?? const []).whereType<Map>().map((m) => m.cast<String, dynamic>()).toList();
    final cats = ((total['expensesByCategory'] as List?) ?? const [])
        .whereType<Map>()
        .map((m) => m.cast<String, dynamic>())
        .where((m) => (asNum(m['amount']) ?? 0) > 0)
        .toList();

    return ListView(
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.all(12),
      children: [
        Row(children: [
          Expanded(child: StatTile(label: 'Tiền bán', value: formatVnd(n('salesRevenue')))),
          Expanded(child: StatTile(label: 'Tiền mua', value: formatVnd(n('purchaseCost')))),
        ]),
        Row(children: [
          Expanded(child: StatTile(label: 'Chi phí', value: formatVnd(n('expenses')))),
          Expanded(
            child: StatTile(
              label: 'Lãi',
              value: formatVnd(profit),
              color: profit >= 0 ? Colors.green.shade700 : Colors.red.shade700,
            ),
          ),
        ]),
        if (months.length > 1) ...[
          const _SectionTitle('Lãi theo tháng'),
          _Bars(
            rows: [for (final m in months) ('${m['month']}/${m['year']}', asNum(m['grossProfit']) ?? 0)],
          ),
        ],
        if (cats.isNotEmpty) ...[
          const _SectionTitle('Chi phí theo loại'),
          _Bars(
            rows: [
              for (final c in cats) (expenseCategoryLabel(asNum(c['category'])?.toInt()), asNum(c['amount']) ?? 0),
            ],
          ),
        ],
        const SizedBox(height: 24),
      ],
    );
  }
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.text);
  final String text;
  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.fromLTRB(4, 16, 4, 8),
        child: Text(text, style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
      );
}

/// Cột ngang đơn giản: nhãn, thanh theo tỉ lệ giá trị lớn nhất, số tiền.
class _Bars extends StatelessWidget {
  const _Bars({required this.rows});
  final List<(String, num)> rows;

  @override
  Widget build(BuildContext context) {
    final maxV = rows.fold<num>(0, (m, r) => r.$2.abs() > m ? r.$2.abs() : m);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(children: [
          for (final (label, v) in rows)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 6),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Row(mainAxisAlignment: MainAxisAlignment.spaceBetween, children: [
                  Text(label, style: const TextStyle(fontSize: 16)),
                  Text(formatVnd(v), style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w600)),
                ]),
                const SizedBox(height: 4),
                Container(
                  height: 14,
                  alignment: Alignment.centerLeft,
                  decoration: BoxDecoration(color: Colors.grey.shade200, borderRadius: BorderRadius.circular(4)),
                  child: FractionallySizedBox(
                    widthFactor: maxV == 0 ? 0 : (v.abs() / maxV).toDouble().clamp(0.0, 1.0),
                    child: Container(
                      decoration: BoxDecoration(
                        color: v >= 0 ? Colors.green.shade600 : Colors.red.shade600,
                        borderRadius: BorderRadius.circular(4),
                      ),
                    ),
                  ),
                ),
              ]),
            ),
        ]),
      ),
    );
  }
}
