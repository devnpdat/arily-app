import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../data/models.dart';
import '../receipt/receipt_builder.dart';
import '../receipt/receipt_printer.dart';
import '../state/app_state.dart';
import 'rejected_actions.dart';

class TicketDetailScreen extends StatelessWidget {
  const TicketDetailScreen({super.key, required this.clientRequestId});
  final String clientRequestId;

  @override
  Widget build(BuildContext context) {
    final s = context.watch<AppState>();
    final item = s.tickets.where((t) => t.clientRequestId == clientRequestId).firstOrNull;
    if (item == null) {
      return Scaffold(appBar: AppBar(title: const Text('Phiếu')), body: const SizedBox());
    }
    final lines = s.receiptLines(item);
    return Scaffold(
      appBar: AppBar(title: const Text('Chi tiết phiếu')),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.all(12),
            child: Row(
              children: [
                Text('Trạng thái: ${item.status.label}',
                    style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                const Spacer(),
                SegmentedButton<PaperWidth>(
                  segments: const [
                    ButtonSegment(value: PaperWidth.mm58, label: Text('58 mm')),
                    ButtonSegment(value: PaperWidth.mm80, label: Text('80 mm')),
                  ],
                  selected: {s.paper},
                  onSelectionChanged: (v) => s.setPaper(v.first),
                ),
              ],
            ),
          ),
          if (item.status == OutboxStatus.rejected)
            Container(
              width: double.infinity,
              color: Colors.red.shade50,
              padding: const EdgeInsets.all(12),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text('Máy chủ từ chối: ${item.error ?? ''}',
                    style: TextStyle(fontSize: 18, color: Colors.red.shade900)),
                const SizedBox(height: 8),
                Wrap(spacing: 12, runSpacing: 8, children: [
                  FilledButton.icon(
                    icon: const Icon(Icons.send),
                    label: const Text('Gửi lại'),
                    onPressed: () => runRejectedAction(context, item, RejectedAction.resent),
                  ),
                  OutlinedButton.icon(
                    icon: const Icon(Icons.delete_outline),
                    label: const Text('Bỏ phiếu này'),
                    onPressed: () async {
                      final nav = Navigator.of(context);
                      final r = await runRejectedAction(context, item, RejectedAction.discarded);
                      if (r == RejectedAction.discarded) nav.pop();
                    },
                  ),
                ]),
              ]),
            ),
          Expanded(
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(12),
              scrollDirection: Axis.vertical,
              child: Container(
                padding: const EdgeInsets.all(12),
                color: Colors.white,
                child: SingleChildScrollView(
                  scrollDirection: Axis.horizontal,
                  child: Text(
                    lines.map((l) => l.center ? _center(l.text, s.paper.chars) : l.text).join('\n'),
                    style: const TextStyle(fontFamily: 'monospace', fontSize: 15, height: 1.3),
                  ),
                ),
              ),
            ),
          ),
          Padding(
            padding: const EdgeInsets.all(12),
            child: FilledButton.icon(
              icon: const Icon(Icons.print, size: 30),
              label: const Text('In phiếu'),
              onPressed: () => _print(context, s, item),
            ),
          ),
        ],
      ),
    );
  }

  /// In phiếu; lỗi hiện thông báo tiếng Việt kèm nút "Thử lại".
  static Future<void> _print(BuildContext context, AppState s, OutboxItem item) async {
    final messenger = ScaffoldMessenger.of(context);
    try {
      await s.printTicket(item);
      messenger.showSnackBar(const SnackBar(content: Text('Đã gửi lệnh in')));
    } catch (e) {
      final msg = e is PrinterException ? e.message : 'Lỗi khi in. Thử lại hoặc chọn lại máy in.';
      messenger.showSnackBar(SnackBar(
        content: Text('Không in được: $msg'),
        duration: const Duration(seconds: 10),
        action: SnackBarAction(
          label: 'Thử lại',
          onPressed: () {
            if (context.mounted) _print(context, s, item);
          },
        ),
      ));
    }
  }

  static String _center(String t, int w) {
    final pad = (w - t.runes.length) ~/ 2;
    return pad > 0 ? '${' ' * pad}$t' : t;
  }
}
