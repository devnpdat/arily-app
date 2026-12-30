import 'package:flutter/material.dart';

import '../../data/models.dart' show parseVndAmount;
import '../common/common.dart';
import 'purchase_common.dart';

String farmerName(Json f) => '${f['fullName'] ?? ''}';
String _productName(Json p) => '${p['name'] ?? ''}';
String _sessionName(Json s) => '${s['name'] ?? ''}';

const _base = 'api/app/purchase-orders';

/// Danh sách đơn mua. GET api/app/purchase-orders?Status=
class PurchaseOrdersScreen extends StatefulWidget {
  const PurchaseOrdersScreen({super.key});

  @override
  State<PurchaseOrdersScreen> createState() => _PurchaseOrdersScreenState();
}

class _PurchaseOrdersScreenState extends State<PurchaseOrdersScreen> {
  int? _status;
  int _rev = 0;
  Map<String, String> _farmers = {};
  Map<String, String> _products = {};

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _loadNames());
  }

  Future<void> _loadNames() async {
    final c = api(context);
    final f = await loadNames(c, 'api/app/farmers', farmerName);
    final p = await loadNames(c, 'api/app/products', _productName);
    if (!mounted) return;
    setState(() {
      _farmers = f;
      _products = p;
    });
  }

  Future<List<Json>> _load() async {
    final r = await api(context).getPaged(_base, query: {'Status': _status}, sorting: 'CreationTime desc');
    return r.items;
  }

  Future<void> _open(Widget screen) async {
    final changed = await Navigator.push<bool>(context, MaterialPageRoute(builder: (_) => screen));
    if (changed == true && mounted) setState(() => _rev++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Đơn mua')),
        body: Column(children: [
          StatusFilterBar(
            styles: orderStatuses,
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
              emptyText: 'Chưa có đơn mua',
              builder: (context, data, reload) => RefreshIndicator(
                onRefresh: reload,
                child: ListView.builder(
                  padding: const EdgeInsets.fromLTRB(12, 0, 12, 100),
                  itemCount: data.length,
                  itemBuilder: (_, i) {
                    final o = data[i];
                    return Card(
                      child: ListTile(
                        contentPadding: const EdgeInsets.all(16),
                        onTap: () => _open(_OrderDetailScreen(
                          order: o,
                          farmer: _farmers['${o['farmerId']}'],
                          product: _products['${o['productId']}'],
                        )),
                        title: Text(_farmers['${o['farmerId']}'] ?? '${o['orderNo']}',
                            style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                        subtitle: Text(
                          '${_products['${o['productId']}'] ?? 'Sản phẩm'} · ${formatQty(asNum(o['expectedQuantityKg']))} kg'
                          ' · ${formatVnd(asNum(o['unitPrice']) ?? 0)}/kg\n${formatDate(o['purchaseDate'])} · ${o['orderNo']}',
                          style: const TextStyle(fontSize: 16),
                        ),
                        isThreeLine: true,
                        trailing: statusChipOf(orderStatuses, o['status']),
                      ),
                    );
                  },
                ),
              ),
            ),
          ),
        ]),
        floatingActionButton: FloatingActionButton.extended(
          onPressed: () => _open(const _OrderFormScreen()),
          icon: const Icon(Icons.add),
          label: const Text('Tạo đơn mua'),
        ),
      );
}

/// Tạo đơn mua. POST api/app/purchase-orders
class _OrderFormScreen extends StatefulWidget {
  const _OrderFormScreen();

  @override
  State<_OrderFormScreen> createState() => _OrderFormScreenState();
}

class _OrderFormScreenState extends State<_OrderFormScreen> {
  final _form = GlobalKey<FormState>();
  Json? _session, _farmer, _product;
  DateTime _date = DateTime.now();
  final _orderNo = TextEditingController(text: autoCode('DM'));
  final _qty = TextEditingController();
  final _price = TextEditingController();
  final _note = TextEditingController();
  bool _busy = false;

  @override
  void dispose() {
    _orderNo.dispose();
    _qty.dispose();
    _price.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    final c = api(context);
    final ok = await runAction(
      context,
      () async {
        await c.post(_base, {
          'sessionId': _session!['id'],
          'farmerId': _farmer!['id'],
          'productId': _product!['id'],
          'orderNo': _orderNo.text.trim(),
          'purchaseDate': isoDate(_date),
          'expectedQuantityKg': parseDecimal(_qty.text),
          'unitPrice': parseVndAmount(_price.text).value,
          'note': _note.text.trim().isEmpty ? null : _note.text.trim(),
        });
      },
      success: 'Đã tạo đơn mua',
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
        appBar: AppBar(title: const Text('Tạo đơn mua')),
        body: Form(
          key: _form,
          child: ListView(padding: const EdgeInsets.all(16), children: [
            EntityField(
              label: 'Phiên thu mua',
              path: 'api/app/collection-sessions',
              nameOf: _sessionName,
              subtitleOf: (s) => formatDate(s['sessionDate']),
              onPicked: (v) => _session = v,
            ),
            const SizedBox(height: 16),
            EntityField(
              label: 'Nông dân',
              path: 'api/app/farmers',
              nameOf: farmerName,
              subtitleOf: (f) => f['code'] as String?,
              onPicked: (v) => _farmer = v,
            ),
            const SizedBox(height: 16),
            EntityField(
              label: 'Sản phẩm',
              path: 'api/app/products',
              nameOf: _productName,
              onPicked: (v) => _product = v,
            ),
            const SizedBox(height: 16),
            DateField(label: 'Ngày mua', initialValue: _date, onPicked: (d) => _date = d),
            const SizedBox(height: 16),
            TextFormField(
              controller: _qty,
              keyboardType: const TextInputType.numberWithOptions(decimal: true),
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Khối lượng dự kiến (kg)'),
              validator: (v) {
                final d = parseDecimal(v ?? '');
                if (d == null) return 'Nhập khối lượng, ví dụ 120 hoặc 120,5';
                if (d <= 0) return 'Khối lượng phải lớn hơn 0';
                if (d > 1000000) return 'Khối lượng tối đa 1.000.000 kg';
                return null;
              },
            ),
            const SizedBox(height: 16),
            TextFormField(
              controller: _price,
              keyboardType: TextInputType.number,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Giá (đồng/kg)'),
              validator: (v) {
                final r = parseVndAmount(v ?? '', emptyMessage: 'Nhập giá');
                if (!r.ok) return r.error!.replaceAll('tạm ứng', 'giá');
                if (r.value! > 10000000) return 'Giá tối đa 10.000.000 đồng/kg';
                return null;
              },
            ),
            const SizedBox(height: 16),
            TextFormField(
              controller: _orderNo,
              maxLength: 50,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Số đơn'),
              validator: (v) => (v == null || v.trim().isEmpty) ? 'Nhập số đơn' : null,
            ),
            TextFormField(
              controller: _note,
              maxLength: 1000,
              style: const TextStyle(fontSize: 20),
              decoration: const InputDecoration(labelText: 'Ghi chú (không bắt buộc)'),
            ),
            const SizedBox(height: 16),
            FilledButton(onPressed: _busy ? null : _submit, child: const Text('Tạo đơn mua')),
          ]),
        ),
      );
}

/// Chi tiết đơn + nút theo trạng thái.
class _OrderDetailScreen extends StatefulWidget {
  const _OrderDetailScreen({required this.order, this.farmer, this.product});
  final Json order;
  final String? farmer;
  final String? product;

  @override
  State<_OrderDetailScreen> createState() => _OrderDetailScreenState();
}

class _OrderDetailScreenState extends State<_OrderDetailScreen> {
  late Json _o = widget.order;
  bool _busy = false;
  bool _changed = false;

  int get _status => asNum(_o['status'])?.toInt() ?? 0;

  /// Gọi API đổi trạng thái; server trả đơn mới.
  Future<void> _act(String verb, String success, {String? confirmText, bool askWhy = false}) async {
    if (confirmText != null && !await confirm(context, confirmText)) return;
    Object? body;
    if (askWhy) {
      if (!mounted) return;
      final reason = await askReason(context, 'Huỷ đơn mua');
      if (reason == null) return;
      body = {'reason': reason};
    }
    if (!mounted) return;
    final c = api(context);
    setState(() => _busy = true);
    final ok = await runAction(
      context,
      () async {
        final r = await c.post('$_base/${_o['id']}/$verb', body);
        if (r is Json) _o = r;
      },
      success: success,
    );
    if (!mounted) return;
    setState(() {
      _busy = false;
      if (ok) _changed = true;
    });
  }

  Future<void> _delete() async {
    if (!await confirm(context, 'Xoá đơn mua này? Không khôi phục được.', confirmText: 'Xoá')) return;
    if (!mounted) return;
    final c = api(context);
    setState(() => _busy = true);
    final ok = await runAction(context, () => c.delete('$_base/${_o['id']}'), success: 'Đã xoá đơn mua');
    if (!mounted) return;
    if (ok) {
      Navigator.pop(context, true);
    } else {
      setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final o = _o;
    final buttons = <Widget>[
      if (_status == 0)
        FilledButton(
          onPressed: _busy ? null : () => _act('confirm', 'Đã xác nhận đơn'),
          child: const Text('Xác nhận đơn'),
        ),
      if (_status == 1)
        FilledButton(
          onPressed: _busy
              ? null
              : () => _act('complete', 'Đã hoàn tất đơn',
                  confirmText: 'Hoàn tất đơn mua này?'),
          child: const Text('Hoàn tất'),
        ),
      if (_status == 0 || _status == 1)
        OutlinedButton(
          onPressed: _busy ? null : () => _act('cancel', 'Đã huỷ đơn', confirmText: 'Huỷ đơn mua này?', askWhy: true),
          child: const Text('Huỷ đơn'),
        ),
      if (_status == 0)
        OutlinedButton(
          onPressed: _busy ? null : _delete,
          style: OutlinedButton.styleFrom(foregroundColor: Colors.red.shade700),
          child: const Text('Xoá đơn nháp'),
        ),
    ];
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) Navigator.pop(context, _changed);
      },
      child: Scaffold(
        appBar: AppBar(title: Text('Đơn ${o['orderNo']}')),
        body: ListView(padding: const EdgeInsets.all(16), children: [
          Align(alignment: Alignment.centerLeft, child: statusChipOf(orderStatuses, o['status'])),
          const SizedBox(height: 8),
          InfoRow('Nông dân', widget.farmer ?? '—'),
          InfoRow('Sản phẩm', widget.product ?? '—'),
          InfoRow('Ngày mua', formatDate(o['purchaseDate'])),
          InfoRow('Khối lượng dự kiến', '${formatQty(asNum(o['expectedQuantityKg']))} kg'),
          InfoRow('Giá', '${formatVnd(asNum(o['unitPrice']) ?? 0)}/kg'),
          InfoRow('Thành tiền', formatVnd(asNum(o['grossAmount']) ?? 0)),
          InfoRow('Đã tạm ứng', formatVnd(asNum(o['advanceAmount']) ?? 0)),
          InfoRow('Hao hụt', formatVnd(asNum(o['lossAmount']) ?? 0)),
          InfoRow('Còn phải trả', formatVnd(asNum(o['netPayableAmount']) ?? 0)),
          if ((o['note'] as String?)?.isNotEmpty ?? false) InfoRow('Ghi chú', '${o['note']}'),
          if (o['belowPostedPrice'] == true)
            _warn('Giá mua thấp hơn giá niêm yết hôm đó (${formatVnd(asNum(o['postedPricePerKg']) ?? 0)}/kg) quá 5%.'),
          if (o['belowCommittedPrice'] == true) _warn('Giá mua thấp hơn giá đã hẹn với nông dân.'),
          if ((asNum(o['openDisputeCount']) ?? 0) > 0) _warn('Có ${o['openDisputeCount']} khiếu nại chưa xử lý.'),
          const SizedBox(height: 16),
          for (final b in buttons) Padding(padding: const EdgeInsets.only(bottom: 12), child: b),
        ]),
      ),
    );
  }

  Widget _warn(String text) => Card(
        color: Colors.orange.shade50,
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Row(children: [
            Icon(Icons.warning_amber_rounded, color: Colors.orange.shade800),
            const SizedBox(width: 8),
            Expanded(child: Text(text, style: const TextStyle(fontSize: 18))),
          ]),
        ),
      );
}
