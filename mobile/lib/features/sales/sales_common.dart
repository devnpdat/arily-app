import 'package:flutter/material.dart';

import '../common/common.dart';

/// SalesOrderStatus: Draft=0, Confirmed=1, Delivered=2, Completed=3, Cancelled=4.
const _statusNames = ['Draft', 'Confirmed', 'Delivered', 'Completed', 'Cancelled'];
const salesStatusLabels = ['Nháp', 'Đã xác nhận', 'Đã giao', 'Hoàn tất', 'Đã huỷ'];

const salesStatusColors = <Color>[
  Color(0xFF757575),
  Color(0xFF1565C0),
  Color(0xFFEF6C00),
  Color(0xFF2E7D32),
  Color(0xFFC62828),
];

/// Server trả enum dạng số (mặc định ABP); vẫn đọc được dạng tên.
int statusOf(Object? v) {
  if (v is num) return v.toInt();
  if (v is String) {
    final n = int.tryParse(v);
    if (n != null) return n;
    final i = _statusNames.indexOf(v);
    if (i >= 0) return i;
  }
  return 0;
}

class StatusChip extends StatelessWidget {
  const StatusChip(this.status, {super.key});
  final int status;

  @override
  Widget build(BuildContext context) {
    final i = status.clamp(0, 4);
    final c = salesStatusColors[i];
    return Chip(
      label: Text(salesStatusLabels[i], style: TextStyle(fontSize: 16, color: c, fontWeight: FontWeight.w700)),
      backgroundColor: c.withAlpha(30),
      side: BorderSide(color: c),
      visualDensity: VisualDensity.compact,
    );
  }
}

/// Giống AsyncLoader của common nhưng reload() không trả Future trong setState
/// (bản common ném assertion ở chế độ debug). Dùng `GlobalKey<SalesLoaderState<T>>` để tải lại.
class SalesLoader<T> extends StatefulWidget {
  const SalesLoader({super.key, required this.load, required this.builder, this.isEmpty, this.emptyText});

  final Future<T> Function() load;
  final Widget Function(BuildContext context, T data, Future<void> Function() reload) builder;
  final bool Function(T data)? isEmpty;
  final String? emptyText;

  @override
  State<SalesLoader<T>> createState() => SalesLoaderState<T>();
}

class SalesLoaderState<T> extends State<SalesLoader<T>> {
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
        if (snap.hasError) return ErrorRetry(message: '${snap.error}', onRetry: reload);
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

/// Bảng id → tên (khách, sản phẩm). Lỗi mạng/quyền thì trả bảng rỗng, màn vẫn dùng được.
Future<Map<String, String>> loadNames(RestClient c, String path, String field) async {
  try {
    final r = await c.getPaged(path, take: 500);
    return {for (final m in r.items) '${m['id']}': '${m[field] ?? ''}'};
  } on ApiException {
    return {};
  }
}

/// Tiền hiển thị từ field JSON số; thiếu → 0 đ.
String money(Map<String, dynamic> m, String key) => formatVnd(asNum(m[key]) ?? 0);

/// Ngày server trả (UTC có thể lệch múi giờ) → ngày giờ VN để chỉnh sửa.
DateTime parseOrderDate(Object? iso) {
  final d = iso is String ? DateTime.tryParse(iso) : null;
  if (d == null) return DateTime.now();
  return d.isUtc ? d.add(const Duration(hours: 7)) : d;
}
