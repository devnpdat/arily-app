import 'package:flutter/material.dart';

import '../common/common.dart';

/// Form thêm vườn cho nông dân (POST api/app/farmers/{id}/gardens). Thành công: pop(true).
class GardenFormScreen extends StatefulWidget {
  const GardenFormScreen({super.key, required this.farmerId});
  final String farmerId;

  @override
  State<GardenFormScreen> createState() => _GardenFormScreenState();
}

class _GardenFormScreenState extends State<GardenFormScreen> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _area = TextEditingController();
  final _note = TextEditingController();
  String? _categoryId;
  bool _saving = false;
  late final Future<PagedResult> _categories =
      api(context).getPaged('api/app/product-categories', take: 100, sorting: 'Name');

  @override
  void dispose() {
    _name.dispose();
    _area.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final area = parseDecimal(_area.text);
    final body = <String, Object?>{
      'productCategoryId': _categoryId,
      'gardenName': _name.text.trim(),
      'areaHectare': area,
      'note': _note.text.trim().isEmpty ? null : _note.text.trim(),
      'status': 1,
    };
    setState(() => _saving = true);
    final client = api(context);
    final ok = await runAction(
      context,
      () async {
        await client.post('api/app/farmers/${widget.farmerId}/gardens', body);
      },
      success: 'Đã thêm vườn',
    );
    if (!mounted) return;
    if (ok) {
      Navigator.of(context).pop(true);
    } else {
      setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Thêm vườn')),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          TextFormField(
            controller: _name,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Tên vườn *'),
            maxLength: 200,
            validator: (v) => (v == null || v.trim().isEmpty) ? 'Nhập tên vườn' : null,
          ),
          FutureBuilder<PagedResult>(
            future: _categories,
            builder: (context, snap) {
              if (snap.connectionState != ConnectionState.done) {
                return const Padding(padding: EdgeInsets.all(16), child: LinearProgressIndicator());
              }
              if (snap.hasError) {
                return Text('${snap.error}', style: TextStyle(fontSize: 18, color: Theme.of(context).colorScheme.error));
              }
              final items = snap.data!.items;
              return DropdownButtonFormField<String>(
                initialValue: _categoryId,
                isExpanded: true,
                decoration: const InputDecoration(labelText: 'Cây trồng *'),
                style: const TextStyle(fontSize: 20, color: Colors.black),
                items: [
                  for (final c in items)
                    DropdownMenuItem(value: '${c['id']}', child: Text('${c['name'] ?? ''}')),
                ],
                onChanged: (v) => setState(() => _categoryId = v),
                validator: (v) => v == null ? 'Chọn cây trồng' : null,
              );
            },
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _area,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Diện tích (ha)'),
            validator: (v) {
              if (v == null || v.trim().isEmpty) return null;
              final d = parseDecimal(v);
              if (d == null || d < 0) return 'Diện tích không đúng';
              if (d > 10000) return 'Diện tích quá lớn';
              return null;
            },
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _note,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Ghi chú'),
            maxLines: 2,
            maxLength: 1000,
          ),
          const SizedBox(height: 8),
          FilledButton(
            onPressed: _saving ? null : _save,
            child: Text(_saving ? 'Đang lưu...' : 'Lưu vườn'),
          ),
        ]),
      ),
    );
  }
}
