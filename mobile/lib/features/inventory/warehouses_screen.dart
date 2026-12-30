import 'package:flutter/material.dart';

import '../common/common.dart';
import 'inventory_data.dart';

/// Danh sách kho: thêm, sửa (bấm vào dòng), xoá.
class WarehousesScreen extends StatefulWidget {
  const WarehousesScreen({super.key});

  @override
  State<WarehousesScreen> createState() => _WarehousesScreenState();
}

class _WarehousesScreenState extends State<WarehousesScreen> {
  int _gen = 0;

  Future<void> _edit([Map<String, dynamic>? w]) async {
    final ok = await Navigator.push<bool>(
        context, MaterialPageRoute(builder: (_) => WarehouseFormScreen(warehouse: w)));
    if (ok == true && mounted) setState(() => _gen++);
  }

  Future<void> _delete(Map<String, dynamic> w) async {
    if (!await confirm(context, 'Xoá kho "${w['name']}"?', confirmText: 'Xoá')) return;
    if (!mounted) return;
    final ok = await runAction(context, () => api(context).delete('api/app/warehouses/${w['id']}'),
        success: 'Đã xoá kho');
    if (ok && mounted) setState(() => _gen++);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Kho')),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () => _edit(),
        icon: const Icon(Icons.add),
        label: const Text('Thêm kho', style: TextStyle(fontSize: 18)),
      ),
      body: AsyncLoader<PagedResult>(
        key: ValueKey(_gen),
        load: () => api(context).getPaged('api/app/warehouses', take: 100),
        isEmpty: (r) => r.items.isEmpty,
        emptyText: 'Chưa có kho nào',
        builder: (context, r, reload) => RefreshIndicator(
          onRefresh: reload,
          child: ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(12, 12, 12, 96),
            children: [
              for (final w in r.items)
                Card(
                  child: ListTile(
                    contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                    onTap: () => _edit(w),
                    title: Text('${w['name']}', style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w700)),
                    subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text('Mã: ${w['code']}', style: const TextStyle(fontSize: 16)),
                      if ((w['address'] as String?)?.isNotEmpty ?? false)
                        Text('${w['address']}', style: const TextStyle(fontSize: 16)),
                      Align(
                        alignment: Alignment.centerLeft,
                        child: isActive(w['status'])
                            ? statusChip('Đang dùng', Colors.green.shade700)
                            : statusChip('Ngừng dùng', Colors.grey.shade700),
                      ),
                    ]),
                    trailing: IconButton(
                      tooltip: 'Xoá kho',
                      iconSize: 32,
                      icon: const Icon(Icons.delete_outline),
                      onPressed: () => _delete(w),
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

/// Thêm / sửa kho. Sửa = PUT toàn bộ DTO nên giữ nguyên mã tỉnh có sẵn.
class WarehouseFormScreen extends StatefulWidget {
  const WarehouseFormScreen({super.key, this.warehouse});
  final Map<String, dynamic>? warehouse;

  @override
  State<WarehouseFormScreen> createState() => _WarehouseFormScreenState();
}

class _WarehouseFormScreenState extends State<WarehouseFormScreen> {
  final _form = GlobalKey<FormState>();
  late final _code = TextEditingController(text: widget.warehouse?['code'] as String? ?? '');
  late final _name = TextEditingController(text: widget.warehouse?['name'] as String? ?? '');
  late final _address = TextEditingController(text: widget.warehouse?['address'] as String? ?? '');
  late final _note = TextEditingController(text: widget.warehouse?['note'] as String? ?? '');
  late bool _active = isActive(widget.warehouse?['status']);
  bool _saving = false;

  @override
  void dispose() {
    _code.dispose();
    _name.dispose();
    _address.dispose();
    _note.dispose();
    super.dispose();
  }

  String? _required(String? v, String msg, int max) {
    final t = v?.trim() ?? '';
    if (t.isEmpty) return msg;
    if (t.length > max) return 'Tối đa $max ký tự';
    return null;
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    String? orNull(TextEditingController c) => c.text.trim().isEmpty ? null : c.text.trim();
    final body = {
      'code': _code.text.trim(),
      'name': _name.text.trim(),
      'address': orNull(_address),
      'provinceCode': widget.warehouse?['provinceCode'],
      'note': orNull(_note),
      'status': _active ? 1 : 0,
    };
    setState(() => _saving = true);
    final id = widget.warehouse?['id'];
    final ok = await runAction(
      context,
      () async {
        if (id == null) {
          await api(context).post('api/app/warehouses', body);
        } else {
          await api(context).put('api/app/warehouses/$id', body);
        }
      },
      success: 'Đã lưu kho',
    );
    if (!mounted) return;
    if (ok) {
      Navigator.pop(context, true);
    } else {
      setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final editing = widget.warehouse != null;
    return Scaffold(
      appBar: AppBar(title: Text(editing ? 'Sửa kho' : 'Thêm kho')),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          TextFormField(
            controller: _name,
            decoration: const InputDecoration(labelText: 'Tên kho'),
            style: const TextStyle(fontSize: 20),
            validator: (v) => _required(v, 'Nhập tên kho', 200),
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _code,
            decoration: const InputDecoration(labelText: 'Mã kho (ví dụ KHO1)'),
            style: const TextStyle(fontSize: 20),
            validator: (v) => _required(v, 'Nhập mã kho', 50),
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _address,
            decoration: const InputDecoration(labelText: 'Địa chỉ ngắn'),
            style: const TextStyle(fontSize: 20),
            validator: (v) => (v?.trim().length ?? 0) > 500 ? 'Tối đa 500 ký tự' : null,
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _note,
            decoration: const InputDecoration(labelText: 'Ghi chú'),
            style: const TextStyle(fontSize: 20),
            maxLines: 2,
            validator: (v) => (v?.trim().length ?? 0) > 1000 ? 'Tối đa 1000 ký tự' : null,
          ),
          SwitchListTile(
            contentPadding: EdgeInsets.zero,
            title: const Text('Đang sử dụng', style: TextStyle(fontSize: 20)),
            value: _active,
            onChanged: (v) => setState(() => _active = v),
          ),
          const SizedBox(height: 16),
          FilledButton(onPressed: _saving ? null : _save, child: Text(_saving ? 'Đang lưu...' : 'Lưu')),
        ]),
      ),
    );
  }
}
