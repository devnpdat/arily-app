import 'package:flutter/material.dart';

import '../../data/models.dart' show parseVndAmount;
import '../common/common.dart';

const _categories = <int, String>{
  1: 'Vận chuyển',
  2: 'Nhân công',
  3: 'Bao bì',
  4: 'Thuê kho bãi',
  5: 'Điện nước',
  6: 'Phí khác (lệ phí)',
  9: 'Khác',
};

/// Tên loại chi phí tiếng Việt theo enum BusinessExpenseCategory (số).
String expenseCategoryLabel(int? c) => _categories[c] ?? 'Khác';

/// Chi phí kinh doanh: /api/app/business-expenses (GET, POST, PUT, DELETE).
class ExpensesScreen extends StatefulWidget {
  const ExpensesScreen({super.key});

  @override
  State<ExpensesScreen> createState() => _ExpensesScreenState();
}

class _ExpensesScreenState extends State<ExpensesScreen> {
  // Đổi _gen để AsyncLoader tải lại (tránh AsyncLoaderState.reload: setState trả về Future).
  int _gen = 0;

  void _reload() => setState(() => _gen++);

  Future<PagedResult> _load() => api(context).getPaged('/api/app/business-expenses', take: 100);

  Future<void> _edit([Map<String, dynamic>? item]) async {
    final saved = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      builder: (_) => _ExpenseForm(item: item),
    );
    if (saved == true && mounted) _reload();
  }

  Future<void> _delete(Map<String, dynamic> item) async {
    if (!await confirm(context, 'Xoá khoản chi này?', confirmText: 'Xoá')) return;
    if (!mounted) return;
    final ok = await runAction(context, () => api(context).delete('/api/app/business-expenses/${item['id']}'),
        success: 'Đã xoá');
    if (ok && mounted) _reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Chi phí')),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () => _edit(),
        icon: const Icon(Icons.add),
        label: const Text('Thêm chi phí', style: TextStyle(fontSize: 18)),
      ),
      body: AsyncLoader<PagedResult>(
        key: ValueKey(_gen),
        load: _load,
        isEmpty: (d) => d.items.isEmpty,
        emptyText: 'Chưa có khoản chi nào',
        builder: (context, data, reload) {
          final total = data.items.fold<num>(0, (s, e) => s + (asNum(e['amount']) ?? 0));
          return RefreshIndicator(
            onRefresh: () async => _reload(),
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.fromLTRB(12, 12, 12, 96),
              children: [
                StatTile(label: 'Tổng chi phí', value: formatVnd(total)),
                for (final e in data.items)
                  Card(
                    child: ListTile(
                      onTap: () => _edit(e),
                      title: Text('${expenseCategoryLabel(asNum(e['category'])?.toInt())} · ${formatVnd(asNum(e['amount']) ?? 0)}',
                          style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
                      subtitle: Text(
                        [formatDate(e['expenseDate']), if ((e['note'] as String?)?.isNotEmpty ?? false) e['note']].join(' · '),
                        style: const TextStyle(fontSize: 16),
                      ),
                      trailing: IconButton(
                        tooltip: 'Xoá',
                        icon: const Icon(Icons.delete_outline),
                        onPressed: () => _delete(e),
                      ),
                    ),
                  ),
              ],
            ),
          );
        },
      ),
    );
  }
}

class _ExpenseForm extends StatefulWidget {
  const _ExpenseForm({this.item});
  final Map<String, dynamic>? item;

  @override
  State<_ExpenseForm> createState() => _ExpenseFormState();
}

class _ExpenseFormState extends State<_ExpenseForm> {
  final _form = GlobalKey<FormState>();
  late int _category = asNum(widget.item?['category'])?.toInt() ?? 1;
  late DateTime _date = DateTime.tryParse('${widget.item?['expenseDate'] ?? ''}') ?? DateTime.now();
  late final _amount = TextEditingController(
      text: widget.item == null ? '' : '${(asNum(widget.item!['amount']) ?? 0).round()}');
  late final _note = TextEditingController(text: (widget.item?['note'] as String?) ?? '');
  bool _busy = false;

  @override
  void dispose() {
    _amount.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _pickDate() async {
    final d = await showDatePicker(
      context: context,
      initialDate: _date,
      firstDate: DateTime(2020),
      lastDate: DateTime.now().add(const Duration(days: 1)),
    );
    if (d != null) setState(() => _date = d);
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final amount = parseVndAmount(_amount.text).value!;
    final body = {
      'expenseDate': isoDate(_date),
      'category': _category,
      'amount': amount,
      'note': _note.text.trim().isEmpty ? null : _note.text.trim(),
    };
    setState(() => _busy = true);
    final client = api(context);
    final id = widget.item?['id'];
    final ok = await runAction(
      context,
      () => id == null ? client.post('/api/app/business-expenses', body) : client.put('/api/app/business-expenses/$id', body),
      success: 'Đã lưu',
    );
    if (!mounted) return;
    setState(() => _busy = false);
    if (ok) Navigator.pop(context, true);
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 16, 16, 16 + MediaQuery.of(context).viewInsets.bottom),
      child: SingleChildScrollView(
        child: Form(
          key: _form,
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(widget.item == null ? 'Thêm chi phí' : 'Sửa chi phí',
                style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w700)),
            const SizedBox(height: 12),
            DropdownButtonFormField<int>(
              initialValue: _category,
              decoration: const InputDecoration(labelText: 'Loại chi phí'),
              items: [
                for (final e in _categories.entries)
                  DropdownMenuItem(value: e.key, child: Text(e.value, style: const TextStyle(fontSize: 20))),
              ],
              onChanged: (v) => setState(() => _category = v ?? 1),
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _amount,
              keyboardType: TextInputType.number,
              style: const TextStyle(fontSize: 22),
              decoration: const InputDecoration(labelText: 'Số tiền (đồng)'),
              validator: (v) => parseVndAmount(v ?? '').error,
            ),
            const SizedBox(height: 12),
            OutlinedButton.icon(
              onPressed: _pickDate,
              icon: const Icon(Icons.calendar_today),
              label: Text('Ngày chi: ${formatDate(isoDate(_date))}', style: const TextStyle(fontSize: 20)),
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _note,
              maxLength: 500,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Ghi chú (không bắt buộc)'),
            ),
            const SizedBox(height: 8),
            FilledButton(
              onPressed: _busy ? null : _save,
              child: const Padding(padding: EdgeInsets.all(8), child: Text('Lưu', style: TextStyle(fontSize: 22))),
            ),
          ]),
        ),
      ),
    );
  }
}
