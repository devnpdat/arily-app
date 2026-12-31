import 'package:flutter/material.dart';
import 'package:intl/intl.dart';
import 'package:provider/provider.dart';

import '../../api/rest_client.dart';

export '../../api/rest_client.dart';
export '../../receipt/receipt_builder.dart' show formatVnd;

/// Lấy RestClient từ Provider (main.dart cung cấp).
RestClient api(BuildContext context) => context.read<RestClient>();

final _date = DateFormat('dd/MM/yyyy');
final _dateTime = DateFormat('dd/MM/yyyy HH:mm');
final _qty = NumberFormat('#,##0.###', 'vi');

/// "2026-12-30T..." → "30/12/2026" (giờ VN). Rỗng/sai → "".
String formatDate(Object? iso) {
  final d = iso is String ? DateTime.tryParse(iso) : null;
  return d == null ? '' : _date.format(_toVn(d));
}

String formatDateTime(Object? iso) {
  final d = iso is String ? DateTime.tryParse(iso) : null;
  return d == null ? '' : _dateTime.format(_toVn(d));
}

DateTime _toVn(DateTime d) => d.isUtc ? d.add(const Duration(hours: 7)) : d;

/// Ngày gửi lên server dạng yyyy-MM-dd.
String isoDate(DateTime d) => DateFormat('yyyy-MM-dd').format(d);

/// 1234.5 → "1.234,5".
String formatQty(num? v) => v == null ? '' : _qty.format(v);

/// Đọc số thập phân người dùng gõ: chấp nhận "12,5" hoặc "12.5". Sai → null.
double? parseDecimal(String s) {
  final t = s.trim().replaceAll(' ', '');
  if (t.isEmpty) return null;
  return double.tryParse(t.replaceAll(',', '.'));
}

num? asNum(Object? v) => v is num ? v : (v is String ? num.tryParse(v) : null);

/// Khung tải dữ liệu: đang tải / lỗi + nút Thử lại / rỗng / có dữ liệu.
/// Gọi [AsyncLoaderState.reload] (qua GlobalKey) sau khi tạo/sửa để tải lại.
class AsyncLoader<T> extends StatefulWidget {
  const AsyncLoader({super.key, required this.load, required this.builder, this.isEmpty, this.emptyText});

  final Future<T> Function() load;
  final Widget Function(BuildContext context, T data, Future<void> Function() reload) builder;
  final bool Function(T data)? isEmpty;
  final String? emptyText;

  @override
  State<AsyncLoader<T>> createState() => AsyncLoaderState<T>();
}

class AsyncLoaderState<T> extends State<AsyncLoader<T>> {
  late Future<T> _future;

  @override
  void initState() {
    super.initState();
    _future = widget.load();
  }

  Future<void> reload() async {
    final f = widget.load();
    setState(() {
      _future = f;
    });
    try {
      await f;
    } catch (_) {}
  }

  @override
  Widget build(BuildContext context) {
    return FutureBuilder<T>(
      future: _future,
      builder: (context, snap) {
        if (snap.connectionState != ConnectionState.done) {
          return const Center(child: CircularProgressIndicator());
        }
        if (snap.hasError) {
          final e = snap.error;
          if (e is ApiException && e.isNetwork) return NeedNetwork(onRetry: reload);
          return ErrorRetry(message: '$e', onRetry: reload);
        }
        final data = snap.data as T;
        if (widget.isEmpty?.call(data) ?? false) {
          return RefreshIndicator(
            onRefresh: reload,
            child: ListView(children: [
              const SizedBox(height: 120),
              Center(child: Text(widget.emptyText ?? 'Chưa có dữ liệu', style: const TextStyle(fontSize: 20))),
            ]),
          );
        }
        return widget.builder(context, data, reload);
      },
    );
  }
}

/// Dòng "Cập nhật lúc …" khi đang xem bản lưu trên máy (mất mạng).
class OfflineStamp extends StatelessWidget {
  const OfflineStamp({super.key, required this.updatedAt});
  final DateTime updatedAt;

  @override
  Widget build(BuildContext context) => Container(
        margin: const EdgeInsets.fromLTRB(8, 4, 8, 4),
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(color: Colors.amber.shade100, borderRadius: BorderRadius.circular(8)),
        child: Row(children: [
          const Icon(Icons.cloud_off, size: 24),
          const SizedBox(width: 8),
          Expanded(
            child: Text('Đang xem dữ liệu trên máy. Cập nhật lúc ${formatDateTime(updatedAt.toIso8601String())}',
                style: const TextStyle(fontSize: 18)),
          ),
        ]),
      );
}

/// Thông báo "Cần mạng" cho màn chỉ dùng được khi online (kho, bán hàng, báo cáo...).
class NeedNetwork extends StatelessWidget {
  const NeedNetwork({super.key, this.onRetry});
  final VoidCallback? onRetry;

  static const message = 'Cần mạng để xem mục này. Kiểm tra mạng rồi thử lại.';

  @override
  Widget build(BuildContext context) => Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            const Icon(Icons.wifi_off, size: 48),
            const SizedBox(height: 12),
            const Text('Cần mạng', style: TextStyle(fontSize: 24, fontWeight: FontWeight.w700)),
            const SizedBox(height: 8),
            const Text(message, textAlign: TextAlign.center, style: TextStyle(fontSize: 18)),
            if (onRetry != null) ...[
              const SizedBox(height: 16),
              OutlinedButton(onPressed: onRetry, child: const Text('Thử lại')),
            ],
          ]),
        ),
      );
}

class ErrorRetry extends StatelessWidget {
  const ErrorRetry({super.key, required this.message, required this.onRetry});
  final String message;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) => Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Text(message,
                textAlign: TextAlign.center,
                style: TextStyle(fontSize: 18, color: Theme.of(context).colorScheme.error)),
            const SizedBox(height: 16),
            OutlinedButton(onPressed: onRetry, child: const Text('Thử lại')),
          ]),
        ),
      );
}

/// Ô thống kê lớn (dashboard): nhãn nhỏ + số to.
class StatTile extends StatelessWidget {
  const StatTile({super.key, required this.label, required this.value, this.color, this.onTap});
  final String label;
  final String value;
  final Color? color;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) => Card(
        child: InkWell(
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(label, style: const TextStyle(fontSize: 16)),
              const SizedBox(height: 6),
              Text(value, style: TextStyle(fontSize: 26, fontWeight: FontWeight.w800, color: color)),
            ]),
          ),
        ),
      );
}

/// Hỏi xác nhận (xoá, huỷ, chốt...). Trả true nếu bấm [confirmText].
Future<bool> confirm(BuildContext context, String message, {String confirmText = 'Đồng ý'}) async {
  final ok = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      content: Text(message, style: const TextStyle(fontSize: 20)),
      actions: [
        TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Thôi', style: TextStyle(fontSize: 20))),
        FilledButton(onPressed: () => Navigator.pop(c, true), child: Text(confirmText)),
      ],
    ),
  );
  return ok ?? false;
}

/// Chạy [action] (gọi API), báo SnackBar thành công / lỗi. Trả true nếu thành công.
Future<bool> runAction(BuildContext context, Future<void> Function() action, {String? success}) async {
  final messenger = ScaffoldMessenger.of(context);
  try {
    await action();
    if (success != null) messenger.showSnackBar(SnackBar(content: Text(success)));
    return true;
  } on ApiException catch (e) {
    messenger.showSnackBar(SnackBar(content: Text(e.message)));
    return false;
  }
}

/// Màn "đang làm" tạm cho các module chưa có (nhân viên thay bằng màn thật).
class ComingSoon extends StatelessWidget {
  const ComingSoon(this.title, {super.key});
  final String title;
  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text(title)),
        body: const Center(child: Text('Đang làm', style: TextStyle(fontSize: 20))),
      );
}
