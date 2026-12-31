import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../api/api_contract.dart';
import '../../data/models.dart';
import '../../state/app_state.dart';
import '../../ui/rejected_actions.dart';
import '../common/common.dart';
import 'payment_form_screen.dart';

/// Nhãn loại phát sinh (FarmerDebtLedgerType).
String ledgerTypeLabel(Object? type) => switch (type) {
      1 => 'Mua hàng',
      2 => 'Ứng tiền',
      3 => 'Trừ hao hụt',
      4 => 'Đã trả',
      5 => 'Trả hàng',
      6 => 'Điều chỉnh (huỷ dòng)',
      7 => 'Điều chỉnh khiếu nại',
      _ => 'Khác',
    };

/// Nhãn hình thức trả (PaymentMethod).
String paymentMethodName(Object? m) => switch (m) {
      1 => 'Tiền mặt',
      2 => 'Chuyển khoản',
      3 => 'VietQR',
      4 => 'Ví điện tử',
      _ => 'Khác',
    };

class _DebtDetail {
  _DebtDetail(this.ledger, this.payments, {this.cachedAt});
  final List<Map<String, dynamic>> ledger;
  final List<Map<String, dynamic>> payments;

  /// Khác null = đang xem bản lưu trên máy (mất mạng); lần trả chỉ có các khoản chưa gửi.
  final DateTime? cachedAt;
  // Dòng sổ mới nhất đứng đầu.
  num get balance => ledger.isEmpty ? 0 : (asNum(ledger.first['runningBalance']) ?? 0);
}

/// Sổ nợ của 1 nông dân: số còn nợ, các dòng sổ, ghi trả tiền, các lần trả.
class FarmerDebtScreen extends StatefulWidget {
  const FarmerDebtScreen({super.key, required this.farmerId, this.name = ''});
  final String farmerId;
  final String name;

  @override
  State<FarmerDebtScreen> createState() => _FarmerDebtScreenState();
}

class _FarmerDebtScreenState extends State<FarmerDebtScreen> {
  // Tăng _gen để AsyncLoader tạo lại và tải lại (AsyncLoaderState.reload của common đang lỗi setState trả Future).
  int _gen = 0;
  void _reload() => setState(() => _gen++);

  Future<_DebtDetail> _load() async {
    final c = api(context);
    final cache = context.read<AppState>().debtCache;
    final q = {'FarmerId': widget.farmerId};
    try {
      final r = await Future.wait([
        c.getPaged(ApiContract.debtLedgerPath, query: q, take: 100),
        c.getPaged('api/app/farmer-payments', query: q, take: 50),
      ]);
      await cache.saveLedger(widget.farmerId, r[0].items);
      return _DebtDetail(r[0].items, r[1].items);
    } on ApiException catch (e) {
      if (!e.isNetwork) rethrow;
      final snap = await cache.loadLedger(widget.farmerId);
      if (snap == null) rethrow; // chưa từng tải: hiện "Cần mạng"
      return _DebtDetail(snap.rows, const [], cachedAt: snap.updatedAt);
    }
  }

  /// Khoản trả đã ghi trên máy nhưng chưa lên server (hoặc bị từ chối).
  List<Widget> _pendingPayments(AppState s) => [
        for (final p in s.unsyncedPaymentsOf(widget.farmerId))
          Card(
            color: Colors.amber.shade50,
            child: ListTile(
              title: Text(formatVnd(FarmerPaymentData.fromPayload(p.payload).amount),
                  style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w700)),
              subtitle: Text(
                '${formatDateTime(FarmerPaymentData.fromPayload(p.payload).paidAt.toIso8601String())} · '
                '${paymentMethodLabel(FarmerPaymentData.fromPayload(p.payload).paymentMethod)}\n'
                '${p.status == OutboxStatus.rejected ? 'Bị từ chối: ${p.error ?? ''}' : 'Chưa gửi, sẽ gửi khi có mạng'}',
                style: const TextStyle(fontSize: 18),
              ),
              isThreeLine: true,
              onTap: p.status == OutboxStatus.rejected ? () => showRejectedActions(context, p) : null,
            ),
          ),
      ];

  Future<void> _pay() async {
    final ok = await Navigator.of(context).push<bool>(MaterialPageRoute(
        builder: (_) => PaymentFormScreen(farmerId: widget.farmerId, farmerName: widget.name)));
    if (ok == true && mounted) _reload();
  }

  Future<void> _deletePayment(Map<String, dynamic> p) async {
    final ok = await confirm(
      context,
      'Xoá lần trả ${formatVnd(asNum(p['amount']) ?? 0)} ngày ${formatDate(p['paidAt'])}? Số nợ sẽ được cộng lại.',
      confirmText: 'Xoá',
    );
    if (!ok || !mounted) return;
    final client = api(context);
    final done = await runAction(
      context,
      () => client.delete('api/app/farmer-payments/${p['id']}'),
      success: 'Đã xoá lần trả',
    );
    if (done && mounted) _reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(widget.name.isEmpty ? 'Công nợ nông dân' : 'Công nợ: ${widget.name}')),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _pay,
        icon: const Icon(Icons.payments),
        label: const Text('Ghi trả tiền', style: TextStyle(fontSize: 18)),
      ),
      body: AsyncLoader<_DebtDetail>(
        key: ValueKey(_gen),
        load: _load,
        builder: (context, d, reload) => RefreshIndicator(
          onRefresh: () async => _reload(),
          child: ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(8, 8, 8, 96),
            children: [
              if (d.cachedAt != null) OfflineStamp(updatedAt: d.cachedAt!),
              StatTile(
                label: 'Còn nợ nông dân',
                value: formatVnd(d.balance),
                color: d.balance > 0 ? Colors.red.shade700 : Colors.green.shade800,
              ),
              const Padding(
                padding: EdgeInsets.fromLTRB(8, 16, 8, 8),
                child: Text('Các lần trả tiền', style: TextStyle(fontSize: 24, fontWeight: FontWeight.w700)),
              ),
              ..._pendingPayments(context.watch<AppState>()),
              if (d.payments.isEmpty && context.watch<AppState>().unsyncedPaymentsOf(widget.farmerId).isEmpty)
                const Padding(
                  padding: EdgeInsets.all(12),
                  child: Text('Chưa trả lần nào', style: TextStyle(fontSize: 20)),
                ),
              for (final p in d.payments)
                Card(
                  child: ListTile(
                    title: Text(formatVnd(asNum(p['amount']) ?? 0),
                        style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w700)),
                    subtitle: Text(
                      [
                        '${formatDateTime(p['paidAt'])} · ${paymentMethodName(p['paymentMethod'])}',
                        if ('${p['note'] ?? ''}'.isNotEmpty) '${p['note']}',
                      ].join('\n'),
                      style: const TextStyle(fontSize: 18),
                    ),
                    isThreeLine: '${p['note'] ?? ''}'.isNotEmpty,
                    trailing: IconButton(
                      tooltip: 'Xoá lần trả',
                      icon: const Icon(Icons.delete_outline, size: 28),
                      onPressed: () => _deletePayment(p),
                    ),
                  ),
                ),
              const Padding(
                padding: EdgeInsets.fromLTRB(8, 16, 8, 8),
                child: Text('Sổ nợ', style: TextStyle(fontSize: 24, fontWeight: FontWeight.w700)),
              ),
              if (d.ledger.isEmpty)
                const Padding(
                  padding: EdgeInsets.all(12),
                  child: Text('Chưa có phát sinh', style: TextStyle(fontSize: 20)),
                ),
              for (final l in d.ledger) _LedgerTile(l),
            ],
          ),
        ),
      ),
    );
  }
}

class _LedgerTile extends StatelessWidget {
  const _LedgerTile(this.l);
  final Map<String, dynamic> l;

  @override
  Widget build(BuildContext context) {
    final amount = asNum(l['amount']) ?? 0;
    // Số dương = nợ tăng (đỏ); số âm = nợ giảm (xanh).
    final color = amount >= 0 ? Colors.red.shade700 : Colors.green.shade800;
    final note = '${l['note'] ?? ''}';
    return Card(
      child: ListTile(
        title: Text(ledgerTypeLabel(l['ledgerType']), style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
        subtitle: Text(
          [formatDate(l['transactionDate']), if (note.isNotEmpty) note].join('\n'),
          style: const TextStyle(fontSize: 18),
        ),
        isThreeLine: note.isNotEmpty,
        trailing: Column(mainAxisAlignment: MainAxisAlignment.center, crossAxisAlignment: CrossAxisAlignment.end, children: [
          Text('${amount >= 0 ? '+' : '-'}${formatVnd(amount.abs())}',
              style: TextStyle(fontSize: 20, fontWeight: FontWeight.w800, color: color)),
          Text('Còn nợ ${formatVnd(asNum(l['runningBalance']) ?? 0)}', style: const TextStyle(fontSize: 14)),
        ]),
      ),
    );
  }
}
