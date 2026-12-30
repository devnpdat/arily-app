import 'package:flutter/material.dart';

import '../common/common.dart';

/// Tên trạng thái gửi (enum NotificationStatus, số).
String notificationStatusLabel(int? s) => switch (s) {
      0 => 'Đang chờ gửi',
      1 => 'Đang gửi',
      2 => 'Đã gửi',
      3 => 'Gửi lỗi',
      4 => 'Đã huỷ',
      5 => 'Gửi hỏng hẳn',
      _ => 'Không rõ',
    };

String notificationTitle(String? code) {
  final c = (code ?? '').toLowerCase();
  if (c.contains('debt')) return 'Link công nợ gửi nông dân';
  if (c.contains('dispute')) return 'Kết quả khiếu nại';
  if (c.contains('price')) return 'Báo giá cho nông dân';
  if (c.contains('ticket')) return 'Phiếu cân gửi nông dân';
  return 'Thông báo cho nông dân';
}

String _channelLabel(int? c) => switch (c) {
      1 => 'Zalo',
      2 => 'SMS',
      _ => 'In phiếu',
    };

/// Nhật ký thông báo gửi nông dân: GET /api/app/notifications, gửi lại: POST /{id}/resend.
/// API không có "đã đọc": thông báo chưa gửi xong / lỗi được in đậm để chú ý.
class NotificationsScreen extends StatefulWidget {
  const NotificationsScreen({super.key});

  @override
  State<NotificationsScreen> createState() => _NotificationsScreenState();
}

class _NotificationsScreenState extends State<NotificationsScreen> {
  // Đổi _gen để AsyncLoader tải lại (tránh AsyncLoaderState.reload: setState trả về Future).
  int _gen = 0;

  void _reload() => setState(() => _gen++);

  Future<void> _resend(Map<String, dynamic> n) async {
    if (!await confirm(context, 'Gửi lại thông báo này?', confirmText: 'Gửi lại')) return;
    if (!mounted) return;
    final ok = await runAction(context, () => api(context).post('/api/app/notifications/${n['id']}/resend'),
        success: 'Đã xếp gửi lại');
    if (ok && mounted) _reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Thông báo')),
      body: AsyncLoader<PagedResult>(
        key: ValueKey(_gen),
        load: () => api(context).getPaged('/api/app/notifications', take: 100),
        isEmpty: (d) => d.items.isEmpty,
        emptyText: 'Chưa có thông báo nào',
        builder: (context, data, reload) => RefreshIndicator(
          onRefresh: () async => _reload(),
          child: ListView.builder(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.all(12),
            itemCount: data.items.length,
            itemBuilder: (context, i) {
              final n = data.items[i];
              final status = asNum(n['status'])?.toInt();
              final done = status == 2 || status == 4;
              final failed = status == 3 || status == 5;
              final err = n['lastError'] as String?;
              return Card(
                child: ListTile(
                  title: Text(notificationTitle(n['templateCode'] as String?),
                      style: TextStyle(fontSize: 20, fontWeight: done ? FontWeight.normal : FontWeight.w800)),
                  subtitle: Text(
                    '${notificationStatusLabel(status)} · ${_channelLabel(asNum(n['channel'])?.toInt())}\n'
                    '${formatDateTime(n['sentAt'] ?? n['creationTime'])}'
                    '${failed && err != null && err.isNotEmpty ? '\n$err' : ''}',
                    style: TextStyle(fontSize: 16, color: failed ? Colors.red.shade700 : null),
                  ),
                  isThreeLine: true,
                  trailing: failed
                      ? IconButton(tooltip: 'Gửi lại', icon: const Icon(Icons.refresh), onPressed: () => _resend(n))
                      : null,
                ),
              );
            },
          ),
        ),
      ),
    );
  }
}
