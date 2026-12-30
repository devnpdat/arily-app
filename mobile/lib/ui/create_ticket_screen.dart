import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../data/models.dart';
import '../receipt/receipt_builder.dart';
import '../state/app_state.dart';
import 'ticket_detail_screen.dart';

class CreateTicketScreen extends StatefulWidget {
  const CreateTicketScreen({super.key});

  @override
  State<CreateTicketScreen> createState() => _CreateTicketScreenState();
}

class _CreateTicketScreenState extends State<CreateTicketScreen> {
  final _gross = TextEditingController();
  final _tare = TextEditingController(text: '0');
  String? _orderId;
  String? _scaleId;
  WeightUnit _unit = WeightUnit.kg;
  String? _error;
  bool _saving = false;

  @override
  void dispose() {
    _gross.dispose();
    _tare.dispose();
    super.dispose();
  }

  /// Chấp nhận "12,5" hoặc "12.5".
  double? _parse(String s) => double.tryParse(s.trim().replaceAll(',', '.'));

  Future<void> _save() async {
    final s = context.read<AppState>();
    final gross = _parse(_gross.text);
    final tare = _parse(_tare.text) ?? 0;
    String? err;
    if (_orderId == null) {
      err = 'Chọn đơn mua';
    } else if (gross == null || gross <= 0) {
      err = 'Nhập cân tổng lớn hơn 0';
    } else if (tare < 0) {
      err = 'Bì không được âm';
    } else if (tare >= gross) {
      err = 'Bì phải nhỏ hơn cân tổng';
    }
    if (err != null) {
      setState(() => _error = err);
      return;
    }
    setState(() {
      _saving = true;
      _error = null;
    });
    final item = await s.createTicket(
      purchaseOrderId: _orderId!,
      unit: _unit,
      grossInUnit: gross!,
      tareInUnit: tare,
      scaleId: _scaleId,
    );
    if (!mounted) return;
    Navigator.of(context).pushReplacement(
      MaterialPageRoute<void>(builder: (_) => TicketDetailScreen(clientRequestId: item.clientRequestId)),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = context.watch<AppState>();
    final gross = _parse(_gross.text);
    final tare = _parse(_tare.text) ?? 0;
    final net = gross == null ? null : gross - tare;
    return Scaffold(
      appBar: AppBar(title: const Text('Phiếu cân mới')),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          if (s.openOrders.isEmpty)
            const Padding(
              padding: EdgeInsets.only(bottom: 12),
              child: Text(
                'Chưa có đơn mua nào đang mở. Cần đồng bộ ít nhất một lần khi có mạng.',
                style: TextStyle(fontSize: 18, color: Colors.deepOrange),
              ),
            ),
          DropdownButtonFormField<String>(
            initialValue: _orderId,
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Đơn mua'),
            items: [
              for (final o in s.openOrders)
                DropdownMenuItem(
                  value: o.id,
                  child: Text(
                    '${o.orderNo} · ${s.farmerById(o.farmerId)?.fullName ?? '?'} · ${s.productById(o.productId)?.name ?? ''}',
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
            ],
            onChanged: (v) => setState(() => _orderId = v),
          ),
          const SizedBox(height: 16),
          DropdownButtonFormField<String>(
            initialValue: _scaleId,
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Cân (không bắt buộc)'),
            items: [for (final c in s.scales) DropdownMenuItem(value: c.id, child: Text(c.code))],
            onChanged: (v) => setState(() => _scaleId = v),
          ),
          const SizedBox(height: 16),
          SegmentedButton<WeightUnit>(
            segments: [
              for (final u in WeightUnit.values)
                ButtonSegment(value: u, label: Text(u.label, style: const TextStyle(fontSize: 22))),
            ],
            selected: {_unit},
            onSelectionChanged: (v) => setState(() => _unit = v.first),
            style: const ButtonStyle(minimumSize: WidgetStatePropertyAll(Size.fromHeight(56))),
          ),
          const SizedBox(height: 16),
          TextField(
            controller: _gross,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            style: const TextStyle(fontSize: 28),
            decoration: InputDecoration(labelText: 'Cân tổng (${_unit.label})'),
            onChanged: (_) => setState(() {}),
          ),
          const SizedBox(height: 16),
          TextField(
            controller: _tare,
            keyboardType: const TextInputType.numberWithOptions(decimal: true),
            style: const TextStyle(fontSize: 28),
            decoration: InputDecoration(labelText: 'Bì (${_unit.label})'),
            onChanged: (_) => setState(() {}),
          ),
          const SizedBox(height: 16),
          if (net != null && net > 0)
            Text('Cân tịnh: ${formatWeight(net, _unit)}',
                style: const TextStyle(fontSize: 24, fontWeight: FontWeight.w700)),
          if (_orderId != null && s.orderPricePerKg(_orderId!) == null)
            const Padding(
              padding: EdgeInsets.only(top: 8),
              child: Text('Chưa có giá: phiếu sẽ ghi "Chưa chốt giá"', style: TextStyle(fontSize: 18)),
            ),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(top: 12),
              child: Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 20)),
            ),
          const SizedBox(height: 20),
          FilledButton(
            onPressed: _saving ? null : _save,
            child: const Text('Lưu phiếu'),
          ),
        ],
      ),
    );
  }
}
