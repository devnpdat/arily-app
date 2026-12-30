import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../data/models.dart';
import '../receipt/receipt_builder.dart';
import '../state/app_state.dart';

/// Danh sách tạm ứng (outbox type PurchaseAdvance) + nút tạo mới.
class AdvanceListScreen extends StatelessWidget {
  const AdvanceListScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = context.watch<AppState>();
    return Scaffold(
      appBar: AppBar(title: const Text('Tạm ứng')),
      body: s.advances.isEmpty
          ? const Center(child: Text('Chưa có tạm ứng nào', style: TextStyle(fontSize: 20)))
          : ListView.separated(
              padding: const EdgeInsets.all(12),
              itemCount: s.advances.length,
              separatorBuilder: (_, _) => const SizedBox(height: 8),
              itemBuilder: (_, i) => _AdvanceTile(item: s.advances[i]),
            ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () => Navigator.of(context).push(
          MaterialPageRoute<void>(builder: (_) => const CreateAdvanceScreen()),
        ),
        icon: const Icon(Icons.add, size: 32),
        label: const Text('Tạm ứng mới', style: TextStyle(fontSize: 20)),
      ),
    );
  }
}

class _AdvanceTile extends StatelessWidget {
  const _AdvanceTile({required this.item});
  final OutboxItem item;

  @override
  Widget build(BuildContext context) {
    final s = context.read<AppState>();
    final data = PurchaseAdvanceData.fromPayload(item.payload);
    final farmer = s.farmerById(data.farmerId);
    final order = s.orderById(data.purchaseOrderId);
    final color = switch (item.status) {
      OutboxStatus.pending => Colors.orange.shade800,
      OutboxStatus.synced => Colors.green.shade800,
      OutboxStatus.rejected => Colors.red.shade800,
    };
    return Card(
      child: ListTile(
        contentPadding: const EdgeInsets.all(14),
        title: Text('${farmer?.fullName ?? '(không rõ)'} · ${formatVnd(data.amount)}',
            style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
        subtitle: Text(
          '${order?.orderNo ?? ''} · ${paymentMethodLabel(data.paymentMethod)}\n${formatVnTime(data.advancedAt)}'
          '${item.status == OutboxStatus.rejected ? '\n${item.error ?? ''}' : ''}',
          style: const TextStyle(fontSize: 17),
        ),
        trailing: Chip(
          label: Text(item.status.label, style: const TextStyle(color: Colors.white, fontSize: 16)),
          backgroundColor: color,
        ),
      ),
    );
  }
}

class CreateAdvanceScreen extends StatefulWidget {
  const CreateAdvanceScreen({super.key});

  @override
  State<CreateAdvanceScreen> createState() => _CreateAdvanceScreenState();
}

class _CreateAdvanceScreenState extends State<CreateAdvanceScreen> {
  final _amount = TextEditingController();
  final _note = TextEditingController();
  String? _orderId;
  String _method = 'Cash';
  String? _error;
  bool _saving = false;

  @override
  void dispose() {
    _amount.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    final s = context.read<AppState>();
    final parsed = parseVndAmount(_amount.text);
    String? err;
    if (_orderId == null) {
      err = 'Chọn đơn mua';
    } else if (!parsed.ok) {
      err = parsed.error;
    }
    if (err != null) {
      setState(() => _error = err);
      return;
    }
    setState(() {
      _saving = true;
      _error = null;
    });
    await s.createAdvance(
      purchaseOrderId: _orderId!,
      amount: parsed.value!,
      paymentMethod: _method,
      note: _note.text,
    );
    if (!mounted) return;
    Navigator.of(context).pop();
  }

  @override
  Widget build(BuildContext context) {
    final s = context.watch<AppState>();
    final parsed = parseVndAmount(_amount.text);
    return Scaffold(
      appBar: AppBar(title: const Text('Tạm ứng mới')),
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
          SegmentedButton<String>(
            segments: const [
              ButtonSegment(value: 'Cash', label: Text('Tiền mặt', style: TextStyle(fontSize: 20))),
              ButtonSegment(value: 'BankTransfer', label: Text('Chuyển khoản', style: TextStyle(fontSize: 20))),
            ],
            selected: {_method},
            onSelectionChanged: (v) => setState(() => _method = v.first),
            style: const ButtonStyle(minimumSize: WidgetStatePropertyAll(Size.fromHeight(56))),
          ),
          const SizedBox(height: 16),
          TextField(
            controller: _amount,
            keyboardType: TextInputType.number,
            style: const TextStyle(fontSize: 28),
            decoration: const InputDecoration(labelText: 'Số tiền (đồng)'),
            onChanged: (_) => setState(() {}),
          ),
          if (parsed.ok)
            Padding(
              padding: const EdgeInsets.only(top: 8),
              child: Text(formatVnd(parsed.value!),
                  style: const TextStyle(fontSize: 24, fontWeight: FontWeight.w700)),
            ),
          const SizedBox(height: 16),
          TextField(
            controller: _note,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Ghi chú (không bắt buộc)'),
          ),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(top: 12),
              child: Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error, fontSize: 20)),
            ),
          const SizedBox(height: 20),
          FilledButton(
            onPressed: _saving ? null : _save,
            child: const Text('Lưu tạm ứng'),
          ),
        ],
      ),
    );
  }
}
