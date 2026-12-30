import 'package:flutter/material.dart';

import '../../data/models.dart' show parseVndAmount;
import '../common/common.dart';

/// Form ghi trả tiền cho nông dân (POST api/app/farmer-payments). Thành công: pop(true).
class PaymentFormScreen extends StatefulWidget {
  const PaymentFormScreen({super.key, required this.farmerId, this.farmerName = ''});
  final String farmerId;
  final String farmerName;

  @override
  State<PaymentFormScreen> createState() => _PaymentFormScreenState();
}

class _PaymentFormScreenState extends State<PaymentFormScreen> {
  final _form = GlobalKey<FormState>();
  final _amount = TextEditingController();
  final _note = TextEditingController();
  int _method = 1; // PaymentMethod.Cash
  bool _saving = false;
  // Mã chống gửi trùng khi bấm lại / mạng chập chờn.
  final _requestId = 'app-${DateTime.now().microsecondsSinceEpoch}';

  @override
  void dispose() {
    _amount.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final amount = parseVndAmount(_amount.text).value!;
    final body = <String, Object?>{
      'farmerId': widget.farmerId,
      'amount': amount,
      'paymentMethod': _method,
      'paidAt': DateTime.now().toUtc().toIso8601String(),
      'note': _note.text.trim().isEmpty ? null : _note.text.trim(),
      'clientRequestId': _requestId,
    };
    setState(() => _saving = true);
    final client = api(context);
    final ok = await runAction(
      context,
      () async {
        await client.post('api/app/farmer-payments', body);
      },
      success: 'Đã ghi trả tiền',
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
      appBar: AppBar(title: const Text('Ghi trả tiền')),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          if (widget.farmerName.isNotEmpty)
            Padding(
              padding: const EdgeInsets.only(bottom: 16),
              child: Text(widget.farmerName, style: const TextStyle(fontSize: 24, fontWeight: FontWeight.w700)),
            ),
          TextFormField(
            controller: _amount,
            keyboardType: TextInputType.number,
            style: const TextStyle(fontSize: 24),
            decoration: const InputDecoration(labelText: 'Số tiền trả (đ) *'),
            validator: (v) => parseVndAmount(v ?? '', emptyMessage: 'Nhập số tiền trả').error,
          ),
          const SizedBox(height: 16),
          const Text('Hình thức trả', style: TextStyle(fontSize: 18)),
          const SizedBox(height: 8),
          SegmentedButton<int>(
            segments: const [
              ButtonSegment(value: 1, label: Text('Tiền mặt', style: TextStyle(fontSize: 18))),
              ButtonSegment(value: 2, label: Text('Chuyển khoản', style: TextStyle(fontSize: 18))),
            ],
            selected: {_method},
            onSelectionChanged: (s) => setState(() => _method = s.first),
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _note,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Ghi chú'),
            maxLines: 2,
            maxLength: 500,
          ),
          const SizedBox(height: 8),
          FilledButton(
            onPressed: _saving ? null : _save,
            child: Text(_saving ? 'Đang lưu...' : 'Ghi trả tiền'),
          ),
        ]),
      ),
    );
  }
}
