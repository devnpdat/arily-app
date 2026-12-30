import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../data/models.dart';
import '../receipt/receipt_builder.dart';
import '../state/app_state.dart';
import 'advance_screens.dart';
import 'create_ticket_screen.dart';
import 'printer_select_screen.dart';
import 'ticket_detail_screen.dart';

class TicketListScreen extends StatelessWidget {
  const TicketListScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final s = context.watch<AppState>();
    return Scaffold(
      appBar: AppBar(
        title: const Text('Phiếu cân'),
        actions: [
          IconButton(
            tooltip: 'Tạm ứng',
            icon: const Icon(Icons.payments, size: 30),
            onPressed: () => Navigator.of(context).push(
              MaterialPageRoute<void>(builder: (_) => const AdvanceListScreen()),
            ),
          ),
          IconButton(
            tooltip: 'Chọn máy in',
            icon: const Icon(Icons.print, size: 30),
            onPressed: () => Navigator.of(context).push(
              MaterialPageRoute<void>(builder: (_) => const PrinterSelectScreen()),
            ),
          ),
          IconButton(
            tooltip: 'Đăng xuất',
            icon: const Icon(Icons.logout, size: 30),
            onPressed: () => s.logout(),
          ),
        ],
      ),
      body: Column(
        children: [
          _StatusBar(state: s),
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
            child: OutlinedButton.icon(
              onPressed: s.syncing ? null : s.syncNow,
              icon: const Icon(Icons.sync, size: 28),
              label: Text(s.syncing ? 'Đang đồng bộ...' : 'Đồng bộ ngay'),
            ),
          ),
          Expanded(
            child: s.tickets.isEmpty
                ? const Center(child: Text('Chưa có phiếu nào', style: TextStyle(fontSize: 20)))
                : ListView.separated(
                    padding: const EdgeInsets.all(12),
                    itemCount: s.tickets.length,
                    separatorBuilder: (_, _) => const SizedBox(height: 8),
                    itemBuilder: (_, i) => _TicketTile(item: s.tickets[i]),
                  ),
          ),
        ],
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () => Navigator.of(context).push(
          MaterialPageRoute<void>(builder: (_) => const CreateTicketScreen()),
        ),
        icon: const Icon(Icons.add, size: 32),
        label: const Text('Phiếu mới', style: TextStyle(fontSize: 20)),
      ),
    );
  }
}

class _StatusBar extends StatelessWidget {
  const _StatusBar({required this.state});
  final AppState state;

  @override
  Widget build(BuildContext context) {
    final pending = state.tickets.where((t) => t.status == OutboxStatus.pending).length;
    final color = state.online ? Colors.green.shade800 : Colors.orange.shade900;
    return Container(
      width: double.infinity,
      color: color,
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 10),
      child: Text(
        state.online
            ? 'Có mạng${pending > 0 ? ' · $pending phiếu chưa gửi' : ''}'
            : 'Không có mạng · vẫn cân và in được${pending > 0 ? ' · $pending phiếu chưa gửi' : ''}',
        style: const TextStyle(color: Colors.white, fontSize: 18, fontWeight: FontWeight.w600),
      ),
    );
  }
}

class _TicketTile extends StatelessWidget {
  const _TicketTile({required this.item});
  final OutboxItem item;

  @override
  Widget build(BuildContext context) {
    final s = context.read<AppState>();
    final data = WeighingTicketData.fromPayload(item.payload);
    final order = s.orderById(data.purchaseOrderId);
    final farmer = order == null ? null : s.farmerById(order.farmerId);
    final product = order == null ? null : s.productById(order.productId);
    final color = switch (item.status) {
      OutboxStatus.pending => Colors.orange.shade800,
      OutboxStatus.synced => Colors.green.shade800,
      OutboxStatus.rejected => Colors.red.shade800,
    };
    return Card(
      child: ListTile(
        contentPadding: const EdgeInsets.all(14),
        title: Text('${farmer?.fullName ?? '(không rõ)'} · ${product?.name ?? ''}',
            style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
        subtitle: Text(
          '${formatVnTime(data.weighedAt)}\nTịnh: ${formatWeight(data.netInUnit, data.unit)}'
          '${item.status == OutboxStatus.rejected ? '\n${item.error ?? ''}' : ''}',
          style: const TextStyle(fontSize: 17),
        ),
        trailing: Chip(
          label: Text(item.status.label, style: const TextStyle(color: Colors.white, fontSize: 16)),
          backgroundColor: color,
        ),
        onTap: () => Navigator.of(context).push(
          MaterialPageRoute<void>(builder: (_) => TicketDetailScreen(clientRequestId: item.clientRequestId)),
        ),
      ),
    );
  }
}
