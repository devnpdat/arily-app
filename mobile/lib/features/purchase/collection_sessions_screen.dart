import 'package:flutter/material.dart';

import '../common/common.dart';
import 'purchase_common.dart';

const _base = 'api/app/collection-sessions';

String _categoryName(Json c) => '${c['name'] ?? ''}';

/// Danh sách phiên thu mua. GET api/app/collection-sessions?Status=
class CollectionSessionsScreen extends StatefulWidget {
  const CollectionSessionsScreen({super.key});

  @override
  State<CollectionSessionsScreen> createState() => _CollectionSessionsScreenState();
}

class _CollectionSessionsScreenState extends State<CollectionSessionsScreen> {
  int? _status;
  int _rev = 0;

  Future<List<Json>> _load() async {
    final r = await api(context).getPaged(_base, query: {'Status': _status}, sorting: 'SessionDate desc');
    return r.items;
  }

  Future<void> _open(Widget screen) async {
    final changed = await Navigator.push<bool>(context, MaterialPageRoute(builder: (_) => screen));
    if (changed == true && mounted) setState(() => _rev++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Phiên thu mua')),
        body: Column(children: [
          StatusFilterBar(
            styles: sessionStatuses,
            selected: _status,
            onChanged: (v) => setState(() {
              _status = v;
              _rev++;
            }),
          ),
          Expanded(
            child: AsyncLoader<List<Json>>(
              key: ValueKey('$_status-$_rev'),
              load: _load,
              isEmpty: (d) => d.isEmpty,
              emptyText: 'Chưa có phiên thu mua',
              builder: (context, data, reload) => RefreshIndicator(
                onRefresh: reload,
                child: ListView.builder(
                  padding: const EdgeInsets.fromLTRB(12, 0, 12, 100),
                  itemCount: data.length,
                  itemBuilder: (_, i) {
                    final s = data[i];
                    final place = (s['regionProvinceCode'] as String?) ?? '';
                    return Card(
                      child: ListTile(
                        contentPadding: const EdgeInsets.all(16),
                        onTap: () => _open(_SessionDetailScreen(session: s)),
                        title: Text('${s['name']}', style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                        subtitle: Text(
                          '${formatDate(s['sessionDate'])}${place.isEmpty ? '' : ' · Địa điểm: $place'}',
                          style: const TextStyle(fontSize: 16),
                        ),
                        trailing: statusChipOf(sessionStatuses, s['status']),
                      ),
                    );
                  },
                ),
              ),
            ),
          ),
        ]),
        floatingActionButton: FloatingActionButton.extended(
          onPressed: () => _open(const _SessionFormScreen()),
          icon: const Icon(Icons.add),
          label: const Text('Tạo phiên'),
        ),
      );
}

/// Tạo phiên. POST api/app/collection-sessions
class _SessionFormScreen extends StatefulWidget {
  const _SessionFormScreen();

  @override
  State<_SessionFormScreen> createState() => _SessionFormScreenState();
}

class _SessionFormScreenState extends State<_SessionFormScreen> {
  final _form = GlobalKey<FormState>();
  Json? _category;
  DateTime _date = DateTime.now();
  final _code = TextEditingController(text: autoCode('PT'));
  final _name = TextEditingController();
  final _province = TextEditingController();
  final _note = TextEditingController();
  bool _busy = false;

  @override
  void dispose() {
    _code.dispose();
    _name.dispose();
    _province.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    final c = api(context);
    String? orNull(String s) => s.trim().isEmpty ? null : s.trim();
    final ok = await runAction(
      context,
      () async {
        await c.post(_base, {
          'code': _code.text.trim(),
          'name': _name.text.trim(),
          'sessionDate': isoDate(_date),
          'productCategoryId': _category!['id'],
          'regionProvinceCode': orNull(_province.text),
          'note': orNull(_note.text),
        });
      },
      success: 'Đã tạo phiên thu mua',
    );
    if (!mounted) return;
    if (ok) {
      Navigator.pop(context, true);
    } else {
      setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Tạo phiên thu mua')),
        body: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(16), children: [
            TextFormField(
              controller: _name,
              maxLength: 200,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Tên phiên (vd: Thu mua sầu riêng Cái Bè)'),
              validator: (v) => (v == null || v.trim().isEmpty) ? 'Nhập tên phiên' : null,
            ),
            DateField(label: 'Ngày thu mua', initialValue: _date, onPicked: (d) => _date = d),
            const SizedBox(height: 16),
            EntityField(
              label: 'Nhóm hàng',
              path: 'api/app/product-categories',
              nameOf: _categoryName,
              onPicked: (v) => _category = v,
            ),
            const SizedBox(height: 16),
            TextFormField(
              controller: _province,
              maxLength: 20,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Mã tỉnh / địa điểm (không bắt buộc)'),
            ),
            TextFormField(
              controller: _code,
              maxLength: 50,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Mã phiên'),
              validator: (v) => (v == null || v.trim().isEmpty) ? 'Nhập mã phiên' : null,
            ),
            TextFormField(
              controller: _note,
              maxLength: 1000,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Ghi chú (không bắt buộc)'),
            ),
            const SizedBox(height: 16),
            FilledButton(onPressed: _busy ? null : _submit, child: const Text('Tạo phiên')),
          ]),
        ),
      );
}

/// Chi tiết phiên + Mở / Đóng. Tổng kg, tổng tiền cộng từ các đơn mua của phiên (không huỷ).
class _SessionDetailScreen extends StatefulWidget {
  const _SessionDetailScreen({required this.session});
  final Json session;

  @override
  State<_SessionDetailScreen> createState() => _SessionDetailScreenState();
}

class _SessionDetailScreenState extends State<_SessionDetailScreen> {
  late Json _s = widget.session;
  bool _busy = false;
  bool _changed = false;
  int _rev = 0;

  int get _status => asNum(_s['status'])?.toInt() ?? 0;

  /// Tổng do server tính (totalQuantityKg, totalAmount, orderCount); null nếu backend cũ không trả đủ.
  ({num kg, num amount})? get _serverTotals {
    final kg = asNum(_s['totalQuantityKg']);
    final amount = asNum(_s['totalAmount']);
    final count = asNum(_s['orderCount']);
    if (kg == null || amount == null || count == null) return null;
    return (kg: kg, amount: amount);
  }

  Widget _totalsRow(num kg, num amount) => Row(children: [
        Expanded(child: StatTile(label: 'Tổng khối lượng', value: '${formatQty(kg)} kg')),
        Expanded(child: StatTile(label: 'Tổng tiền', value: formatVnd(amount))),
      ]);

  Future<List<Json>> _loadOrders() async =>
      (await api(context).getPaged('api/app/purchase-orders', query: {'SessionId': _s['id']}, take: 200)).items;

  Future<void> _act(String verb, String success, String confirmText) async {
    if (!await confirm(context, confirmText)) return;
    if (!mounted) return;
    final c = api(context);
    setState(() => _busy = true);
    final ok = await runAction(
      context,
      () async {
        final r = await c.post('$_base/${_s['id']}/$verb');
        if (r is Json) _s = r;
      },
      success: success,
    );
    if (!mounted) return;
    setState(() {
      _busy = false;
      if (ok) {
        _changed = true;
        _rev++;
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    final s = _s;
    final place = (s['regionProvinceCode'] as String?) ?? '';
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) Navigator.pop(context, _changed);
      },
      child: Scaffold(
        appBar: AppBar(title: Text('${s['name']}')),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          Align(alignment: Alignment.centerLeft, child: statusChipOf(sessionStatuses, s['status'])),
          const SizedBox(height: 8),
          InfoRow('Mã phiên', '${s['code']}'),
          InfoRow('Ngày thu mua', formatDate(s['sessionDate'])),
          if (place.isNotEmpty) InfoRow('Địa điểm', place),
          if (s['startedAt'] != null) InfoRow('Mở lúc', formatDateTime(s['startedAt'])),
          if (s['closedAt'] != null) InfoRow('Đóng lúc', formatDateTime(s['closedAt'])),
          if ((s['note'] as String?)?.isNotEmpty ?? false) InfoRow('Ghi chú', '${s['note']}'),
          const SizedBox(height: 8),
          if (_serverTotals != null)
            _totalsRow(_serverTotals!.kg, _serverTotals!.amount)
          else
            // Backend cũ chưa trả tổng: tự cộng từ danh sách đơn (bỏ đơn huỷ).
            AsyncLoader<List<Json>>(
              key: ValueKey(_rev),
              load: _loadOrders,
              builder: (context, orders, _) {
                final live = orders.where((o) => asNum(o['status']) != 3);
                final kg = live.fold<num>(0, (a, o) => a + (asNum(o['expectedQuantityKg']) ?? 0));
                final money = live.fold<num>(0, (a, o) => a + (asNum(o['grossAmount']) ?? 0));
                return _totalsRow(kg, money);
              },
            ),
          const SizedBox(height: 16),
          if (_status == 0)
            FilledButton(
              onPressed: _busy ? null : () => _act('open', 'Đã mở phiên', 'Mở phiên thu mua này?'),
              child: const Text('Mở phiên'),
            ),
          if (_status == 1)
            FilledButton(
              onPressed: _busy ? null : () => _act('close', 'Đã đóng phiên', 'Đóng phiên? Sau khi đóng không nhận thêm đơn.'),
              child: const Text('Đóng phiên'),
            ),
        ]),
      ),
    );
  }
}
