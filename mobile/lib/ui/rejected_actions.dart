import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../data/models.dart';
import '../features/common/common.dart';
import '../state/app_state.dart';

enum RejectedAction { resent, discarded }

/// Bản ghi bị máy chủ từ chối (W-18 #3): hiện lý do, cho "Gửi lại" hoặc "Bỏ phiếu này" (có hỏi xác nhận).
/// Trả hành động đã làm xong, null nếu người dùng đóng hoặc thao tác không thành.
Future<RejectedAction?> showRejectedActions(BuildContext context, OutboxItem item) async {
  final choice = await showModalBottomSheet<RejectedAction>(
    context: context,
    builder: (c) => SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text('Máy chủ từ chối', style: TextStyle(fontSize: 22, fontWeight: FontWeight.w700, color: Colors.red.shade900)),
          const SizedBox(height: 8),
          Text((item.error ?? '').isEmpty ? 'Không có lý do kèm theo' : item.error!,
              style: const TextStyle(fontSize: 18)),
          const SizedBox(height: 16),
          FilledButton.icon(
            icon: const Icon(Icons.send),
            label: const Text('Gửi lại', style: TextStyle(fontSize: 20)),
            onPressed: () => Navigator.pop(c, RejectedAction.resent),
          ),
          const SizedBox(height: 8),
          OutlinedButton.icon(
            icon: const Icon(Icons.delete_outline),
            label: const Text('Bỏ phiếu này', style: TextStyle(fontSize: 20)),
            onPressed: () => Navigator.pop(c, RejectedAction.discarded),
          ),
        ]),
      ),
    ),
  );
  if (choice == null || !context.mounted) return null;
  return runRejectedAction(context, item, choice);
}

/// Thực hiện [choice] cho [item]; "Bỏ" hỏi xác nhận trước. Báo kết quả bằng SnackBar.
Future<RejectedAction?> runRejectedAction(BuildContext context, OutboxItem item, RejectedAction choice) async {
  final s = context.read<AppState>();
  final messenger = ScaffoldMessenger.of(context);
  if (choice == RejectedAction.discarded) {
    final yes = await confirm(context, 'Bỏ phiếu này? Phiếu sẽ bị xoá khỏi máy và không gửi lên máy chủ nữa.',
        confirmText: 'Bỏ phiếu');
    if (!yes) return null;
  }
  try {
    final ok = choice == RejectedAction.resent
        ? await s.resendRejected(item.clientRequestId)
        : await s.discardRejected(item.clientRequestId);
    if (!ok) {
      messenger.showSnackBar(const SnackBar(content: Text('Phiếu không còn ở trạng thái bị từ chối')));
      return null;
    }
    messenger.showSnackBar(SnackBar(
        content: Text(choice == RejectedAction.resent ? 'Đã đưa vào hàng chờ gửi lại' : 'Đã bỏ phiếu')));
    return choice;
  } on ArgumentError catch (e) {
    messenger.showSnackBar(SnackBar(content: Text('${e.message}'), duration: const Duration(seconds: 8)));
    return null;
  }
}
