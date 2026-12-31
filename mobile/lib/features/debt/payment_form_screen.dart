import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../data/models.dart' show parseVndAmount;
import '../../state/app_state.dart';
import '../../ui/advance_screens.dart' show showCashWarningDialog;

/// Form ghi trả tiền cho nông dân. Lưu vào hàng đợi offline (type FarmerPayment), không cần mạng.
/// Xong: pop(true).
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

  @override
  void dispose() {
    _amount.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final s = context.read<AppState>();
    final amount = parseVndAmount(_amount.text, emptyMessage: 'Nhập số tiền trả').value!;
    final method = _method == 2 ? 'BankTransfer' : 'Cash';
    if (s.shouldWarnCash(farmerId: widget.farmerId, paymentMethod: method, amount: amount)) {
      final keep = await showCashWarningDialog(context, s.nonCashThresholdVnd);
      if (!keep || !mounted) return;
    }
    setState(() => _saving = true);
    // Ghi vào hàng đợi offline; có mạng thì tự gửi ngay.
    try {
      await s.createFarmerPayment(
        farmerId: widget.farmerId,
        amount: amount,
        paymentMethod: method,
        note: _note.text,
      );
    } on ArgumentError catch (e) {
      // Vd nông dân chưa đồng bộ: báo lỗi, ở lại form.
      if (!mounted) return;
      setState(() => _saving = false);
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text('${e.message}')));
      return;
    }
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(
      content: Text(s.online ? 'Đã ghi trả tiền' : 'Đã lưu trên máy, sẽ gửi khi có mạng'),
    ));
    Navigator.of(context).pop(true);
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
