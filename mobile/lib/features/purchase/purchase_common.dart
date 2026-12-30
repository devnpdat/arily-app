import 'dart:math';

import 'package:flutter/material.dart';

import '../common/common.dart';

typedef Json = Map<String, dynamic>;

/// GUID v4 ngẫu nhiên (ClientRequestId cho bảng giá).
String newGuid() {
  final r = Random.secure();
  final b = List<int>.generate(16, (_) => r.nextInt(256));
  b[6] = (b[6] & 0x0f) | 0x40;
  b[8] = (b[8] & 0x3f) | 0x80;
  final s = b.map((e) => e.toRadixString(16).padLeft(2, '0')).join();
  return '${s.substring(0, 8)}-${s.substring(8, 12)}-${s.substring(12, 16)}-${s.substring(16, 20)}-${s.substring(20)}';
}

/// Mã tự sinh theo giờ, vd "DM20261230-183015". Người dùng sửa được.
String autoCode(String prefix, [DateTime? now]) {
  final d = now ?? DateTime.now();
  String two(int v) => v.toString().padLeft(2, '0');
  return '$prefix${d.year}${two(d.month)}${two(d.day)}-${two(d.hour)}${two(d.minute)}${two(d.second)}';
}

Widget statusChip(String label, Color color) => Chip(
      label: Text(label, style: const TextStyle(fontSize: 16, color: Colors.white, fontWeight: FontWeight.w700)),
      backgroundColor: color,
      side: BorderSide.none,
      visualDensity: VisualDensity.compact,
    );

/// Nhãn + màu theo mã enum số của server.
class StatusStyle {
  const StatusStyle(this.label, this.color);
  final String label;
  final Color color;
}

final orderStatuses = <int, StatusStyle>{
  0: StatusStyle('Nháp', Colors.grey.shade700),
  1: StatusStyle('Đã xác nhận', Colors.blue.shade700),
  2: StatusStyle('Hoàn tất', Colors.green.shade700),
  3: StatusStyle('Đã huỷ', Colors.red.shade700),
};

final sessionStatuses = <int, StatusStyle>{
  0: StatusStyle('Nháp', Colors.grey.shade700),
  1: StatusStyle('Đang mở', Colors.green.shade700),
  2: StatusStyle('Đã đóng', Colors.blueGrey.shade700),
  3: StatusStyle('Đã huỷ', Colors.red.shade700),
};

final statementStatuses = <int, StatusStyle>{
  0: StatusStyle('Nháp', Colors.grey.shade700),
  1: StatusStyle('Đã khoá', Colors.green.shade700),
};

Widget statusChipOf(Map<int, StatusStyle> styles, Object? status) {
  final s = styles[asNum(status)?.toInt()] ?? StatusStyle('Không rõ', Colors.grey.shade700);
  return statusChip(s.label, s.color);
}

/// Hàng "nhãn: giá trị" cho màn chi tiết.
class InfoRow extends StatelessWidget {
  const InfoRow(this.label, this.value, {super.key});
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 6),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          SizedBox(width: 140, child: Text(label, style: const TextStyle(fontSize: 18, color: Colors.black54))),
          Expanded(child: Text(value, style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600))),
        ]),
      );
}

/// Dải Chip lọc theo trạng thái. [selected] null = Tất cả.
class StatusFilterBar extends StatelessWidget {
  const StatusFilterBar({super.key, required this.styles, required this.selected, required this.onChanged});
  final Map<int, StatusStyle> styles;
  final int? selected;
  final ValueChanged<int?> onChanged;

  @override
  Widget build(BuildContext context) => SingleChildScrollView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
        child: Row(children: [
          Padding(
            padding: const EdgeInsets.only(right: 8),
            child: ChoiceChip(
              label: const Text('Tất cả', style: TextStyle(fontSize: 18)),
              selected: selected == null,
              onSelected: (_) => onChanged(null),
            ),
          ),
          for (final e in styles.entries)
            Padding(
              padding: const EdgeInsets.only(right: 8),
              child: ChoiceChip(
                label: Text(e.value.label, style: const TextStyle(fontSize: 18)),
                selected: selected == e.key,
                onSelected: (_) => onChanged(e.key),
              ),
            ),
        ]),
      );
}

/// Tải tên (id → tên) để hiện trong danh sách. Lỗi thì trả rỗng, màn vẫn dùng được.
Future<Map<String, String>> loadNames(RestClient client, String path, String Function(Json) nameOf) async {
  try {
    final r = await client.getPaged(path, take: 200);
    return {for (final i in r.items) '${i['id']}': nameOf(i)};
  } on ApiException {
    return {};
  }
}

/// Mở bảng chọn có ô tìm kiếm (GET [path]?Filter=...). Trả dòng được chọn hoặc null.
Future<Json?> pickEntity(
  BuildContext context, {
  required String title,
  required String path,
  required String Function(Json) nameOf,
  String? Function(Json)? subtitleOf,
  Map<String, Object?>? query,
}) {
  final client = api(context);
  return showModalBottomSheet<Json>(
    context: context,
    isScrollControlled: true,
    useSafeArea: true,
    builder: (_) => _EntityPicker(
      client: client,
      title: title,
      path: path,
      nameOf: nameOf,
      subtitleOf: subtitleOf,
      query: query,
    ),
  );
}

class _EntityPicker extends StatefulWidget {
  const _EntityPicker({
    required this.client,
    required this.title,
    required this.path,
    required this.nameOf,
    this.subtitleOf,
    this.query,
  });
  final RestClient client;
  final String title;
  final String path;
  final String Function(Json) nameOf;
  final String? Function(Json)? subtitleOf;
  final Map<String, Object?>? query;

  @override
  State<_EntityPicker> createState() => _EntityPickerState();
}

class _EntityPickerState extends State<_EntityPicker> {
  final _search = TextEditingController();
  late Future<PagedResult> _future = _fetch();

  Future<PagedResult> _fetch() => widget.client.getPaged(widget.path,
      query: {...?widget.query, 'Filter': _search.text.trim()}, take: 50);

  void _run() => setState(() => _future = _fetch());

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
        child: SizedBox(
          height: MediaQuery.sizeOf(context).height * 0.8,
          child: Column(children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 8),
              child: Text(widget.title, style: Theme.of(context).textTheme.titleLarge),
            ),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 16),
              child: TextField(
                controller: _search,
                textInputAction: TextInputAction.search,
                onSubmitted: (_) => _run(),
                style: const TextStyle(fontSize: 20),
                decoration: InputDecoration(
                  hintText: 'Gõ để tìm kiếm',
                  suffixIcon: IconButton(icon: const Icon(Icons.search), tooltip: 'Tìm', onPressed: _run),
                ),
              ),
            ),
            Expanded(
              child: FutureBuilder<PagedResult>(
                future: _future,
                builder: (context, snap) {
                  if (snap.connectionState != ConnectionState.done) {
                    return const Center(child: CircularProgressIndicator());
                  }
                  if (snap.hasError) return ErrorRetry(message: '${snap.error}', onRetry: _run);
                  final items = snap.data!.items;
                  if (items.isEmpty) {
                    return const Center(child: Text('Không tìm thấy', style: TextStyle(fontSize: 20)));
                  }
                  return ListView.builder(
                    itemCount: items.length,
                    itemBuilder: (_, i) {
                      final m = items[i];
                      final sub = widget.subtitleOf?.call(m);
                      return ListTile(
                        title: Text(widget.nameOf(m), style: const TextStyle(fontSize: 20)),
                        subtitle: sub == null || sub.isEmpty ? null : Text(sub, style: const TextStyle(fontSize: 16)),
                        onTap: () => Navigator.pop(context, m),
                      );
                    },
                  );
                },
              ),
            ),
          ]),
        ),
      );
}

/// Ô chọn 1 dòng từ danh sách server (nông dân, sản phẩm, phiên...).
class EntityField extends FormField<Json> {
  EntityField({
    super.key,
    required String label,
    required String path,
    required String Function(Json) nameOf,
    required ValueChanged<Json> onPicked,
    String? Function(Json)? subtitleOf,
    Map<String, Object?>? query,
  }) : super(
          validator: (v) => v == null ? 'Chọn ${label.toLowerCase()}' : null,
          builder: (state) => InkWell(
            onTap: () async {
              final r = await pickEntity(state.context,
                  title: 'Chọn ${label.toLowerCase()}',
                  path: path,
                  nameOf: nameOf,
                  subtitleOf: subtitleOf,
                  query: query);
              if (r == null || !state.context.mounted) return;
              state.didChange(r);
              onPicked(r);
            },
            child: InputDecorator(
              decoration: InputDecoration(
                labelText: label,
                errorText: state.errorText,
                suffixIcon: const Icon(Icons.arrow_drop_down, size: 32),
              ),
              child: Text(
                state.value == null ? 'Bấm để chọn' : nameOf(state.value!),
                style: TextStyle(fontSize: 20, color: state.value == null ? Colors.black45 : null),
              ),
            ),
          ),
        );
}

/// Ô chọn ngày (dd/MM/yyyy).
class DateField extends FormField<DateTime> {
  DateField({
    super.key,
    required String label,
    required DateTime super.initialValue,
    required ValueChanged<DateTime> onPicked,
  }) : super(
          builder: (state) => InkWell(
            onTap: () async {
              final d = await showDatePicker(
                context: state.context,
                initialDate: state.value ?? DateTime.now(),
                firstDate: DateTime(2020),
                lastDate: DateTime(2100),
              );
              if (d == null || !state.context.mounted) return;
              state.didChange(d);
              onPicked(d);
            },
            child: InputDecorator(
              decoration: InputDecoration(labelText: label, suffixIcon: const Icon(Icons.calendar_today)),
              child: Text(formatDate(isoDate(state.value!)), style: const TextStyle(fontSize: 20)),
            ),
          ),
        );
}

/// Hỏi lý do (bắt buộc). Trả null nếu bấm Thôi.
Future<String?> askReason(BuildContext context, String title) =>
    showDialog<String>(context: context, builder: (_) => _ReasonDialog(title));

class _ReasonDialog extends StatefulWidget {
  const _ReasonDialog(this.title);
  final String title;

  @override
  State<_ReasonDialog> createState() => _ReasonDialogState();
}

class _ReasonDialogState extends State<_ReasonDialog> {
  final _ctrl = TextEditingController();
  final _key = GlobalKey<FormState>();

  @override
  void dispose() {
    _ctrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
        title: Text(widget.title),
        content: Form(
          key: _key,
          child: TextFormField(
            controller: _ctrl,
            autofocus: true,
            maxLength: 500,
            style: const TextStyle(fontSize: 20),
            decoration: const InputDecoration(labelText: 'Lý do'),
            validator: (v) => (v == null || v.trim().isEmpty) ? 'Nhập lý do' : null,
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context), child: const Text('Thôi', style: TextStyle(fontSize: 20))),
          FilledButton(
            onPressed: () {
              if (_key.currentState!.validate()) Navigator.pop(context, _ctrl.text.trim());
            },
            child: const Text('Đồng ý'),
          ),
        ],
      );
}

List<Json> asJsonList(Object? v) => v is List ? v.whereType<Json>().toList() : <Json>[];
