import 'package:flutter/material.dart';

import '../../data/models.dart' show parseVndAmount;
import '../common/common.dart';
import 'inventory_data.dart';

class _Loss {
  _Loss(this.orders, this.lots);
  final PagedResult orders;
  final Map<String, Map<String, dynamic>> lots;
}

/// Danh sách phiếu hao hụt, tạo phiếu mới, xoá phiếu.
class LossAdjustmentsScreen extends StatefulWidget {
  const LossAdjustmentsScreen({super.key});

  @override
  State<LossAdjustmentsScreen> createState() => _LossAdjustmentsScreenState();
}

class _LossAdjustmentsScreenState extends State<LossAdjustmentsScreen> {
  int _gen = 0;

  Future<_Loss> _load() async {
    final c = api(context);
    final r = await Future.wait<Object>([
      c.getPaged('api/app/loss-adjustment-orders', take: 100),
      loadById(c, 'api/app/lots'),
    ]);
    return _Loss(r[0] as PagedResult, r[1] as Map<String, Map<String, dynamic>>);
  }

  Future<void> _create() async {
    final ok = await Navigator.push<bool>(
        context, MaterialPageRoute(builder: (_) => const LossAdjustmentFormScreen()));
    if (ok == true && mounted) setState(() => _gen++);
  }

  Future<void> _delete(Map<String, dynamic> o) async {
    if (!await confirm(context, 'Xoá phiếu hao hụt ${o['adjustmentNo']}? Công nợ liên quan sẽ được hoàn lại.',
        confirmText: 'Xoá')) {
      return;
    }
    if (!mounted) return;
    final ok = await runAction(
        context, () => api(context).delete('api/app/loss-adjustment-orders/${o['id']}'),
        success: 'Đã xoá phiếu');
    if (ok && mounted) setState(() => _gen++);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Hao hụt')),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _create,
        icon: const Icon(Icons.add),
        label: const Text('Tạo phiếu', style: TextStyle(fontSize: 18)),
      ),
      body: AsyncLoader<_Loss>(
        key: ValueKey(_gen),
        load: _load,
        isEmpty: (d) => d.orders.items.isEmpty,
        emptyText: 'Chưa có phiếu hao hụt',
        builder: (context, d, reload) => RefreshIndicator(
          onRefresh: reload,
          child: ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(12, 12, 12, 96),
            children: [
              for (final o in d.orders.items)
                Card(
                  child: ListTile(
                    contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                    title: Text('${o['adjustmentNo']} · Lô ${lotLabel(d.lots, o['lotId'])}',
                        style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                    subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text('Hao hụt ${formatQty(asNum(o['lossQuantityKg']))} kg · ${formatVnd(asNum(o['lossAmount'])?.toInt() ?? 0)}',
                          style: const TextStyle(fontSize: 18)),
                      if (o['reasonCode'] != null)
                        Text('Lý do: ${lossReasonLabel(o['reasonCode'])}', style: const TextStyle(fontSize: 16)),
                      Text(formatDateTime(o['creationTime']), style: const TextStyle(fontSize: 16)),
                      Align(
                        alignment: Alignment.centerLeft,
                        child: isActive(o['status'])
                            ? statusChip('Đã ghi sổ', Colors.green.shade700)
                            : statusChip('Đã huỷ', Colors.grey.shade700),
                      ),
                    ]),
                    trailing: IconButton(
                      tooltip: 'Xoá phiếu',
                      iconSize: 32,
                      icon: const Icon(Icons.delete_outline),
                      onPressed: () => _delete(o),
                    ),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Tạo phiếu hao hụt. Nông dân và phiếu mua lấy từ chính lô được chọn.
class LossAdjustmentFormScreen extends StatefulWidget {
  const LossAdjustmentFormScreen({super.key});

  @override
  State<LossAdjustmentFormScreen> createState() => _LossAdjustmentFormScreenState();
}

class _LossAdjustmentFormScreenState extends State<LossAdjustmentFormScreen> {
  final _form = GlobalKey<FormState>();
  final _kg = TextEditingController();
  final _amount = TextEditingController();
  final _note = TextEditingController();
  String? _lotId;
  String? _reason;
  bool _saving = false;
  late final Future<PagedResult> _lots = api(context).getPaged('api/app/lots', take: 200);
  late final Future<Map<String, String>> _reasons = _loadReasons();

  /// Lấy danh mục lý do từ server; lỗi hoặc rỗng thì dùng danh sách cứng [lossReasons].
  Future<Map<String, String>> _loadReasons() async {
    try {
      final r = await api(context).get('api/app/loss-adjustment-orders/reason-codes');
      final out = <String, String>{};
      if (r is List) {
        for (final e in r) {
          if (e is Map && e['code'] != null) {
            out['${e['code']}'] = '${e['displayName'] ?? e['code']}';
          }
        }
      }
      return out.isEmpty ? lossReasons : out;
    } catch (_) {
      return lossReasons;
    }
  }

  @override
  void dispose() {
    _kg.dispose();
    _amount.dispose();
    _note.dispose();
    super.dispose();
  }

  String _newNo() {
    final n = DateTime.now();
    String p(int v, [int w = 2]) => v.toString().padLeft(w, '0');
    return 'HH${n.year}${p(n.month)}${p(n.day)}${p(n.hour)}${p(n.minute)}${p(n.second)}';
  }

  Future<void> _save(List<Map<String, dynamic>> lots) async {
    if (!_form.currentState!.validate()) return;
    final lot = lots.firstWhere((l) => '${l['id']}' == _lotId);
    final amountText = _amount.text.trim();
    final body = {
      'lotId': lot['id'],
      'farmerId': lot['farmerId'],
      'purchaseOrderId': lot['purchaseOrderId'],
      'adjustmentNo': _newNo(),
      'lossQuantityKg': parseDecimal(_kg.text),
      'lossAmount': amountText.isEmpty ? 0 : parseVndAmount(amountText).value,
      'reasonCode': _reason,
      'note': _note.text.trim().isEmpty ? null : _note.text.trim(),
    };
    setState(() => _saving = true);
    final ok = await runAction(context, () async {
      await api(context).post('api/app/loss-adjustment-orders', body);
    }, success: 'Đã tạo phiếu hao hụt');
    if (!mounted) return;
    if (ok) {
      Navigator.pop(context, true);
    } else {
      setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Tạo phiếu hao hụt')),
      body: FutureBuilder<PagedResult>(
        future: _lots,
        builder: (context, snap) {
          if (snap.connectionState != ConnectionState.done) {
            return const Center(child: CircularProgressIndicator());
          }
          if (snap.hasError) {
            return ErrorRetry(message: '${snap.error}', onRetry: () => setState(() {}));
          }
          final lots = snap.data!.items;
          return Form(
            key: _form,
            child: ListView(padding: const EdgeInsets.all(16), children: [
              DropdownButtonFormField<String>(
                initialValue: _lotId,
                isExpanded: true,
                decoration: const InputDecoration(labelText: 'Lô hàng'),
                style: const TextStyle(fontSize: 20, color: Colors.black),
                items: [
                  for (final l in lots)
                    DropdownMenuItem(
                      value: '${l['id']}',
                      child: Text('${l['lotCode']} · còn ${formatQty(asNum(l['currentQuantityKg']))} kg',
                          overflow: TextOverflow.ellipsis),
                    ),
                ],
                onChanged: (v) => setState(() => _lotId = v),
                validator: (v) => v == null ? 'Chọn lô hàng' : null,
              ),
              const SizedBox(height: 16),
              TextFormField(
                controller: _kg,
                keyboardType: const TextInputType.numberWithOptions(decimal: true),
                decoration: const InputDecoration(labelText: 'Số kg hao hụt', suffixText: 'kg'),
                style: const TextStyle(fontSize: 20),
                validator: (v) {
                  final q = parseDecimal(v ?? '');
                  if (q == null) return 'Nhập số kg hao hụt';
                  if (q <= 0) return 'Số kg phải lớn hơn 0';
                  if (q > 100000) return 'Số kg quá lớn';
                  return null;
                },
              ),
              const SizedBox(height: 16),
              TextFormField(
                controller: _amount,
                keyboardType: TextInputType.number,
                decoration: const InputDecoration(
                    labelText: 'Số tiền trừ nông dân (để trống = 0)', suffixText: 'đ'),
                style: const TextStyle(fontSize: 20),
                validator: (v) {
                  if ((v ?? '').trim().isEmpty) return null;
                  return parseVndAmount(v!).error;
                },
              ),
              const SizedBox(height: 16),
              FutureBuilder<Map<String, String>>(
                future: _reasons,
                initialData: lossReasons,
                builder: (context, rs) => DropdownButtonFormField<String>(
                  initialValue: _reason,
                  isExpanded: true,
                  decoration: const InputDecoration(labelText: 'Lý do'),
                  style: const TextStyle(fontSize: 20, color: Colors.black),
                  items: [
                    for (final e in (rs.data ?? lossReasons).entries)
                      DropdownMenuItem(value: e.key, child: Text(e.value)),
                  ],
                  onChanged: (v) => setState(() => _reason = v),
                  validator: (v) => v == null ? 'Chọn lý do' : null,
                ),
              ),
              const SizedBox(height: 16),
              TextFormField(
                controller: _note,
                decoration: const InputDecoration(labelText: 'Ghi chú'),
                style: const TextStyle(fontSize: 20),
                maxLines: 2,
                validator: (v) => (v?.trim().length ?? 0) > 1000 ? 'Tối đa 1000 ký tự' : null,
              ),
              const SizedBox(height: 24),
              FilledButton(
                  onPressed: _saving ? null : () => _save(lots), child: Text(_saving ? 'Đang lưu...' : 'Lưu phiếu')),
            ]),
          );
        },
      ),
    );
  }
}
