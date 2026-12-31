import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../state/app_state.dart';
import '../common/common.dart';

/// Form thêm / sửa nông dân. Truyền [farmer] (FarmerDto dạng map) để sửa.
/// Thành công: pop(true).
class FarmerFormScreen extends StatefulWidget {
  const FarmerFormScreen({super.key, this.farmer});
  final Map<String, dynamic>? farmer;

  @override
  State<FarmerFormScreen> createState() => _FarmerFormScreenState();
}

class _FarmerFormScreenState extends State<FarmerFormScreen> {
  final _form = GlobalKey<FormState>();
  late final _name = TextEditingController(text: _s('fullName'));
  late final _phone = TextEditingController(text: _s('phoneNumber'));
  late final _address = TextEditingController(text: _s('address'));
  late final _nick = TextEditingController(text: _s('nickName'));
  late final _note = TextEditingController(text: _s('note'));
  // Tạo mới: để trống, server tự sinh mã.
  late final _code = TextEditingController(text: widget.farmer != null ? _s('code') : '');
  late bool _active = widget.farmer == null || widget.farmer!['status'] != 0;
  bool _saving = false;

  bool get _editing => widget.farmer != null;
  String _s(String k) => (widget.farmer?[k] ?? '') as String;

  @override
  void dispose() {
    for (final c in [_name, _phone, _address, _nick, _note, _code]) {
      c.dispose();
    }
    super.dispose();
  }

  String? _required(String? v, String msg) => (v == null || v.trim().isEmpty) ? msg : null;

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    String? orNull(TextEditingController c) => c.text.trim().isEmpty ? null : c.text.trim();
    // Sửa: giữ nguyên các trường form không hiển thị (mã tỉnh/huyện/xã, toạ độ) để PUT không xoá mất.
    final body = <String, Object?>{
      if (_editing)
        for (final k in ['provinceCode', 'districtCode', 'wardCode', 'latitude', 'longitude'])
          if (widget.farmer![k] != null) k: widget.farmer![k],
      'code': _code.text.trim(),
      'fullName': _name.text.trim(),
      'nickName': orNull(_nick),
      'phoneNumber': _phone.text.trim(),
      'address': orNull(_address),
      'note': orNull(_note),
      'status': _active ? 1 : 0,
    };
    setState(() => _saving = true);
    final client = api(context);
    final state = context.read<AppState>();
    final ok = await runAction(
      context,
      () async {
        if (_editing) {
          await client.put('api/app/farmers/${widget.farmer!['id']}', body);
        } else {
          // Tạo mới: ghi outbox (offline-first), tự đẩy lên khi có mạng.
          await state.createFarmer(
            fullName: _name.text,
            phoneNumber: _phone.text,
            address: _address.text,
            note: _note.text,
            nickName: _nick.text,
            code: _code.text,
          );
        }
      },
      success: _editing ? 'Đã lưu thông tin' : 'Đã lưu nông dân, sẽ gửi lên khi có mạng',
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
    const gap = SizedBox(height: 16);
    return Scaffold(
      appBar: AppBar(title: Text(_editing ? 'Sửa nông dân' : 'Thêm nông dân')),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          TextFormField(
            controller: _name,
            textCapitalization: TextCapitalization.words,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Họ và tên *'),
            maxLength: 200,
            validator: (v) => _required(v, 'Nhập họ và tên'),
          ),
          TextFormField(
            controller: _phone,
            keyboardType: TextInputType.phone,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Số điện thoại *'),
            maxLength: 20,
            validator: (v) {
              final t = (v ?? '').trim();
              if (t.isEmpty) return 'Nhập số điện thoại';
              if (!RegExp(r'^\+?[0-9 .]{8,15}$').hasMatch(t)) return 'Số điện thoại không đúng';
              return null;
            },
          ),
          TextFormField(
            controller: _address,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Xã / địa chỉ'),
            maxLength: 500,
          ),
          TextFormField(
            controller: _nick,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Tên gọi khác (nếu có)'),
            maxLength: 100,
          ),
          TextFormField(
            controller: _code,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Mã nông dân (để trống tự sinh)'),
            maxLength: 50,
          ),
          TextFormField(
            controller: _note,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Ghi chú'),
            maxLines: 2,
            maxLength: 1000,
          ),
          if (_editing)
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              title: const Text('Đang giao dịch', style: TextStyle(fontSize: 20)),
              value: _active,
              onChanged: (v) => setState(() => _active = v),
            ),
          gap,
          FilledButton(
            onPressed: _saving ? null : _save,
            child: Text(_saving ? 'Đang lưu...' : 'Lưu'),
          ),
        ]),
      ),
    );
  }
}
