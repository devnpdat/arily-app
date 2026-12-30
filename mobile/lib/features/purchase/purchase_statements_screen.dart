import 'package:flutter/material.dart';

import '../common/common.dart';
import 'purchase_common.dart';

const _base = 'api/app/purchase-statements';

/// Danh sách bảng kê thu mua. GET api/app/purchase-statements?Status=
class PurchaseStatementsScreen extends StatefulWidget {
  const PurchaseStatementsScreen({super.key});

  @override
  State<PurchaseStatementsScreen> createState() => _PurchaseStatementsScreenState();
}

class _PurchaseStatementsScreenState extends State<PurchaseStatementsScreen> {
  int? _status;
  int _rev = 0;

  Future<List<Json>> _load() async => (await api(context).getPaged(_base, query: {'Status': _status})).items;

  Future<void> _open(Widget screen) async {
    final changed = await Navigator.push<bool>(context, MaterialPageRoute(builder: (_) => screen));
    if (changed == true && mounted) setState(() => _rev++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Bảng kê thu mua')),
        body: Column(children: [
          StatusFilterBar(
            styles: statementStatuses,
            selected: _status,
            onChanged: (v) => setState(() {
              _status = v;
              _rev++;
            }),
          ),
          Expanded(
            child: AsyncLoader<List<Json>>(
              key: ValueKey('$_status-$_rev'),
              load: _load,
              isEmpty: (d) => d.isEmpty,
              emptyText: 'Chưa có bảng kê',
              builder: (context, data, reload) => RefreshIndicator(
                onRefresh: reload,
                child: ListView.builder(
                  padding: const EdgeInsets.fromLTRB(12, 0, 12, 100),
                  itemCount: data.length,
                  itemBuilder: (_, i) {
                    final s = data[i];
                    return Card(
                      child: ListTile(
                        contentPadding: const EdgeInsets.all(16),
                        onTap: () => _open(_StatementDetailScreen(id: '${s['id']}', no: '${s['no']}')),
                        title: Text('${formatDate(s['periodFrom'])} → ${formatDate(s['periodTo'])}',
                            style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                        subtitle: Text(
                          '${s['no']} · ${s['lineCount'] ?? 0} dòng\nTổng: ${formatVnd(asNum(s['totalAmount']) ?? 0)}',
                          style: const TextStyle(fontSize: 16),
                        ),
                        isThreeLine: true,
                        trailing: statusChipOf(statementStatuses, s['status']),
                      ),
                    );
                  },
                ),
              ),
            ),
          ),
        ]),
        floatingActionButton: FloatingActionButton.extended(
          onPressed: () => _open(const _StatementFormScreen()),
          icon: const Icon(Icons.add),
          label: const Text('Tạo bảng kê'),
        ),
      );
}

/// Tạo bảng kê theo kỳ (tối đa 366 ngày). POST api/app/purchase-statements
class _StatementFormScreen extends StatefulWidget {
  const _StatementFormScreen();

  @override
  State<_StatementFormScreen> createState() => _StatementFormScreenState();
}

class _StatementFormScreenState extends State<_StatementFormScreen> {
  final _form = GlobalKey<FormState>();
  DateTime _from = DateTime.now().subtract(const Duration(days: 6));
  DateTime _to = DateTime.now();
  final _place = TextEditingController();
  bool _busy = false;

  @override
  void dispose() {
    _place.dispose();
    super.dispose();
  }

  String? _checkRange() {
    if (_to.isBefore(_from)) return 'Ngày kết thúc phải sau ngày bắt đầu';
    if (_to.difference(_from).inDays > 365) return 'Kỳ bảng kê tối đa 366 ngày';
    return null;
  }

  Future<void> _submit() async {
    final err = _checkRange();
    if (err != null) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(err)));
      return;
    }
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    final c = api(context);
    final ok = await runAction(
      context,
      () async {
        await c.post(_base, {
          'periodFrom': isoDate(_from),
          'periodTo': isoDate(_to),
          'placeOfPurchase': _place.text.trim().isEmpty ? null : _place.text.trim(),
        });
      },
      success: 'Đã tạo bảng kê',
    );
    if (!mounted) return;
    if (ok) {
      Navigator.pop(context, true);
    } else {
      setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Tạo bảng kê')),
        body: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(16), children: [
            DateField(label: 'Từ ngày', initialValue: _from, onPicked: (d) => _from = d),
            const SizedBox(height: 16),
            DateField(label: 'Đến ngày', initialValue: _to, onPicked: (d) => _to = d),
            const SizedBox(height: 16),
            TextFormField(
              controller: _place,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Nơi thu mua (không bắt buộc)'),
            ),
            const SizedBox(height: 8),
            const Text('Bảng kê lấy các đơn mua trong kỳ đã chọn.', style: TextStyle(fontSize: 16, color: Colors.black54)),
            const SizedBox(height: 16),
            FilledButton(onPressed: _busy ? null : _submit, child: const Text('Tạo bảng kê')),
          ]),
        ),
      );
}

/// Chi tiết bảng kê. GET {id}; Tính lại PUT {id}/regenerate; Khoá POST {id}/lock; Xoá DELETE {id}.
class _StatementDetailScreen extends StatefulWidget {
  const _StatementDetailScreen({required this.id, required this.no});
  final String id;
  final String no;

  @override
  State<_StatementDetailScreen> createState() => _StatementDetailScreenState();
}

class _StatementDetailScreenState extends State<_StatementDetailScreen> {
  int _rev = 0;
  bool _busy = false;
  bool _changed = false;

  Future<Json> _load() => api(context).getMap('$_base/${widget.id}');

  Future<void> _lock() async {
    if (!await confirm(context, 'Khoá bảng kê? Sau khi khoá không sửa hay xoá được.', confirmText: 'Khoá')) return;
    if (!mounted) return;
    await _run(() => api(context).post('$_base/${widget.id}/lock'), 'Đã khoá bảng kê');
  }

  Future<void> _regenerate(Json s) async {
    if (!await confirm(context, 'Tính lại các dòng của bảng kê theo đơn mua hiện tại?', confirmText: 'Tính lại')) return;
    if (!mounted) return;
    final from = '${s['periodFrom']}'.split('T').first;
    final to = '${s['periodTo']}'.split('T').first;
    await _run(
      () => api(context).put('$_base/${widget.id}/regenerate', {
        'periodFrom': from,
        'periodTo': to,
        'placeOfPurchase': s['placeOfPurchase'],
      }),
      'Đã tính lại bảng kê',
    );
  }

  Future<void> _delete() async {
    if (!await confirm(context, 'Xoá bảng kê nháp này?', confirmText: 'Xoá')) return;
    if (!mounted) return;
    final c = api(context);
    setState(() => _busy = true);
    final ok = await runAction(context, () => c.delete('$_base/${widget.id}'), success: 'Đã xoá bảng kê');
    if (!mounted) return;
    if (ok) {
      Navigator.pop(context, true);
    } else {
      setState(() => _busy = false);
    }
  }

  Future<void> _run(Future<Object?> Function() call, String success) async {
    setState(() => _busy = true);
    final ok = await runAction(context, () async => call(), success: success);
    if (!mounted) return;
    setState(() {
      _busy = false;
      if (ok) {
        _changed = true;
        _rev++;
      }
    });
  }

  @override
  Widget build(BuildContext context) => PopScope(
        canPop: false,
        onPopInvokedWithResult: (didPop, _) {
          if (!didPop) Navigator.pop(context, _changed);
        },
        child: Scaffold(
          appBar: AppBar(title: Text('Bảng kê ${widget.no}')),
          body: AsyncLoader<Json>(
            key: ValueKey(_rev),
            load: _load,
            builder: (context, s, reload) {
              final locked = asNum(s['status']) == 1;
              final lines = asJsonList(s['lines']);
              return RefreshIndicator(
                onRefresh: reload,
                child: ListView(padding: const EdgeInsets.all(16), children: [
                  Align(alignment: Alignment.centerLeft, child: statusChipOf(statementStatuses, s['status'])),
                  const SizedBox(height: 8),
                  InfoRow('Kỳ', '${formatDate(s['periodFrom'])} → ${formatDate(s['periodTo'])}'),
                  if ((s['placeOfPurchase'] as String?)?.isNotEmpty ?? false) InfoRow('Nơi thu mua', '${s['placeOfPurchase']}'),
                  if (s['lockedAt'] != null) InfoRow('Khoá lúc', formatDateTime(s['lockedAt'])),
                  StatTile(label: 'Tổng tiền (${lines.length} dòng)', value: formatVnd(asNum(s['totalAmount']) ?? 0)),
                  const SizedBox(height: 8),
                  if (lines.isEmpty)
                    const Padding(
                      padding: EdgeInsets.all(24),
                      child: Center(child: Text('Kỳ này chưa có đơn mua', style: TextStyle(fontSize: 20))),
                    ),
                  for (final l in lines)
                    Card(
                      child: ListTile(
                        title: Text('${l['lineNo']}. ${l['sellerName']} · ${l['itemName']}',
                            style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w600)),
                        subtitle: Text(
                          '${formatDate(l['purchaseDate'])} · ${formatQty(asNum(l['quantityKg']))} kg × ${formatVnd(asNum(l['unitPrice']) ?? 0)}',
                          style: const TextStyle(fontSize: 16),
                        ),
                        trailing: Text(formatVnd(asNum(l['amount']) ?? 0),
                            style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w700)),
                      ),
                    ),
                  const SizedBox(height: 16),
                  if (!locked) ...[
                    FilledButton(onPressed: _busy ? null : _lock, child: const Text('Khoá bảng kê')),
                    const SizedBox(height: 12),
                    OutlinedButton(onPressed: _busy ? null : () => _regenerate(s), child: const Text('Tính lại')),
                    const SizedBox(height: 12),
                    OutlinedButton(
                      onPressed: _busy ? null : _delete,
                      style: OutlinedButton.styleFrom(foregroundColor: Colors.red.shade700),
                      child: const Text('Xoá bảng kê'),
                    ),
                  ],
                ]),
              );
            },
          ),
        ),
      );
}
