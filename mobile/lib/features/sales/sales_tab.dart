import 'package:flutter/material.dart';

import '../../data/models.dart' show parseVndAmount;
import '../common/common.dart';
import 'customers_screen.dart';
import 'sales_common.dart';

const _paymentLabels = {1: 'Tiền mặt', 2: 'Chuyển khoản', 3: 'Ghi nợ'};

/// Tab Bán hàng: danh sách đơn bán, lọc trạng thái, tạo đơn.
class SalesTab extends StatefulWidget {
  const SalesTab({super.key});

  @override
  State<SalesTab> createState() => _SalesTabState();
}

class _OrderList {
  _OrderList(this.orders, this.customers);
  final List<Map<String, dynamic>> orders;
  final Map<String, String> customers;
}

class _SalesTabState extends State<SalesTab> {
  final _loader = GlobalKey<SalesLoaderState<_OrderList>>();
  int? _status;

  Future<_OrderList> _load() async {
    final c = api(context);
    final r = await c.getPaged('api/app/sales-orders',
        query: {'Status': _status}, sorting: 'OrderDate desc');
    final names = await loadNames(c, 'api/app/customers', 'fullName');
    return _OrderList(r.items, names);
  }

  void _setStatus(int? s) {
    setState(() => _status = s);
    _loader.currentState?.reload();
  }

  Future<void> _create() async {
    final ok = await Navigator.push<bool>(context, MaterialPageRoute(builder: (_) => const OrderFormScreen()));
    if (ok == true) _loader.currentState?.reload();
  }

  Future<void> _open(Map<String, dynamic> o) async {
    await Navigator.push(context, MaterialPageRoute(builder: (_) => OrderDetailScreen(orderId: '${o['id']}')));
    _loader.currentState?.reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Bán hàng'), actions: [
        TextButton.icon(
          onPressed: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const CustomersScreen())),
          icon: const Icon(Icons.people),
          label: const Text('Khách hàng'),
        ),
      ]),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _create,
        icon: const Icon(Icons.add),
        label: const Text('Tạo đơn bán'),
      ),
      body: Column(children: [
        SizedBox(
          height: 56,
          child: ListView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 6),
            children: [
              Padding(
                padding: const EdgeInsets.only(right: 8),
                child: ChoiceChip(label: const Text('Tất cả'), selected: _status == null, onSelected: (_) => _setStatus(null)),
              ),
              for (var i = 0; i < salesStatusLabels.length; i++)
                Padding(
                  padding: const EdgeInsets.only(right: 8),
                  child: ChoiceChip(
                      label: Text(salesStatusLabels[i]), selected: _status == i, onSelected: (_) => _setStatus(i)),
                ),
            ],
          ),
        ),
        Expanded(
          child: SalesLoader<_OrderList>(
            key: _loader,
            load: _load,
            isEmpty: (d) => d.orders.isEmpty,
            emptyText: 'Chưa có đơn bán',
            builder: (context, d, reload) => RefreshIndicator(
              onRefresh: reload,
              child: ListView.separated(
                padding: const EdgeInsets.only(bottom: 96),
                itemCount: d.orders.length,
                separatorBuilder: (_, _) => const Divider(height: 1),
                itemBuilder: (_, i) {
                  final o = d.orders[i];
                  return ListTile(
                    title: Text(d.customers['${o['customerId']}'] ?? 'Khách hàng',
                        style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
                    subtitle: Text('${formatDate(o['orderDate'])} · ${money(o, 'netAmount')}',
                        style: const TextStyle(fontSize: 17)),
                    trailing: StatusChip(statusOf(o['status'])),
                    onTap: () => _open(o),
                  );
                },
              ),
            ),
          ),
        ),
      ]),
    );
  }
}

class _OrderBundle {
  _OrderBundle(this.order, this.customerName, this.products, this.lots);
  final Map<String, dynamic> order;
  final String customerName;
  final Map<String, String> products;
  final Map<String, String> lots;
}

/// Chi tiết đơn bán + nút theo trạng thái.
class OrderDetailScreen extends StatefulWidget {
  const OrderDetailScreen({super.key, required this.orderId});
  final String orderId;

  @override
  State<OrderDetailScreen> createState() => _OrderDetailScreenState();
}

class _OrderDetailScreenState extends State<OrderDetailScreen> {
  final _loader = GlobalKey<SalesLoaderState<_OrderBundle>>();
  Map<String, dynamic>? _order;

  Future<_OrderBundle> _load() async {
    final c = api(context);
    final order = await c.getMap('api/app/sales-orders/${widget.orderId}');
    var customer = '';
    try {
      customer = '${(await c.getMap('api/app/customers/${order['customerId']}'))['fullName'] ?? ''}';
    } on ApiException {
      customer = '';
    }
    final products = await loadNames(c, 'api/app/products', 'name');
    final lots = await loadNames(c, 'api/app/lots', 'lotCode');
    _order = order;
    return _OrderBundle(order, customer, products, lots);
  }

  Future<void> _step(String action, String success, {String? confirmMsg, String? confirmText}) async {
    if (confirmMsg != null && !await confirm(context, confirmMsg, confirmText: confirmText ?? 'Đồng ý')) return;
    if (!mounted) return;
    final c = api(context);
    final ok = await runAction(context, () => c.post('api/app/sales-orders/${widget.orderId}/$action'), success: success);
    if (ok) _loader.currentState?.reload();
  }

  Future<void> _edit() async {
    final o = _order;
    if (o == null) return;
    final ok = await Navigator.push<bool>(context, MaterialPageRoute(builder: (_) => OrderFormScreen(order: o)));
    if (ok == true) _loader.currentState?.reload();
  }

  Future<void> _delete() async {
    if (!await confirm(context, 'Xoá đơn bán này?', confirmText: 'Xoá')) return;
    if (!mounted) return;
    final c = api(context);
    final ok = await runAction(context, () => c.delete('api/app/sales-orders/${widget.orderId}'), success: 'Đã xoá đơn');
    if (ok && mounted) Navigator.pop(context, true);
  }

  Widget _kv(String k, String v, {bool bold = false}) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 3),
        child: Row(mainAxisAlignment: MainAxisAlignment.spaceBetween, children: [
          Text(k, style: const TextStyle(fontSize: 18)),
          Text(v, style: TextStyle(fontSize: bold ? 22 : 18, fontWeight: bold ? FontWeight.w800 : FontWeight.w500)),
        ]),
      );

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Đơn bán')),
      body: SalesLoader<_OrderBundle>(
        key: _loader,
        load: _load,
        builder: (context, d, reload) {
          final o = d.order;
          final st = statusOf(o['status']);
          final details = (o['details'] as List? ?? []).whereType<Map<String, dynamic>>().toList();
          final unalloc = details.where((x) => x['lotId'] == null).length;
          return Column(children: [
            Expanded(
              child: RefreshIndicator(
                onRefresh: reload,
                child: ListView(padding: const EdgeInsets.all(12), children: [
                  Row(children: [
                    Expanded(child: Text(d.customerName, style: Theme.of(context).textTheme.titleLarge)),
                    StatusChip(st),
                  ]),
                  const SizedBox(height: 4),
                  Text('Số đơn ${o['orderNo'] ?? ''} · ${formatDate(o['orderDate'])}', style: const TextStyle(fontSize: 18)),
                  Text('Thanh toán: ${_paymentLabels[statusOf(o['paymentMethod'])] ?? ''}', style: const TextStyle(fontSize: 18)),
                  if ((o['note'] ?? '') != '') Text('Ghi chú: ${o['note']}', style: const TextStyle(fontSize: 18)),
                  if (unalloc > 0 && st < 2)
                    Padding(
                      padding: const EdgeInsets.only(top: 8),
                      child: Text('Có $unalloc dòng chưa chọn lô, khi giao sẽ không trừ kho.',
                          style: TextStyle(fontSize: 17, color: Theme.of(context).colorScheme.error)),
                    ),
                  const Divider(height: 24),
                  for (final x in details)
                    ListTile(
                      contentPadding: EdgeInsets.zero,
                      title: Text(d.products['${x['productId']}'] ?? 'Sản phẩm', style: const TextStyle(fontSize: 20)),
                      subtitle: Text('${formatQty(asNum(x['quantityKg']))} kg × ${money(x, 'unitPrice')}'
                          '${x['lotId'] == null ? '' : '\nLô ${d.lots['${x['lotId']}'] ?? ''}'}'),
                      trailing: Text(money(x, 'lineAmount'), style: const TextStyle(fontSize: 19, fontWeight: FontWeight.w700)),
                    ),
                  const Divider(height: 24),
                  _kv('Tổng tiền hàng', money(o, 'totalAmount')),
                  if ((asNum(o['discountAmount']) ?? 0) > 0) _kv('Giảm giá', money(o, 'discountAmount')),
                  if ((asNum(o['vatAmount']) ?? 0) > 0) _kv('Thuế VAT', money(o, 'vatAmount')),
                  _kv('Khách phải trả', money(o, 'netAmount'), bold: true),
                  _kv('Đã thu', money(o, 'paidAmount')),
                  _kv('Còn nợ', money(o, 'debtAmount')),
                ]),
              ),
            ),
            SafeArea(
              child: Padding(
                padding: const EdgeInsets.all(12),
                child: Wrap(spacing: 8, runSpacing: 8, alignment: WrapAlignment.center, children: [
                  if (st == 0) FilledButton(onPressed: () => _step('confirm', 'Đã xác nhận đơn'), child: const Text('Xác nhận')),
                  if (st == 1)
                    FilledButton(
                        onPressed: () => _step('deliver', 'Đã giao hàng',
                            confirmMsg: 'Giao hàng và trừ kho?', confirmText: 'Giao hàng'),
                        child: const Text('Giao hàng')),
                  if (st == 2) FilledButton(onPressed: () => _step('complete', 'Đã hoàn tất đơn'), child: const Text('Hoàn tất')),
                  if (st == 0) OutlinedButton(onPressed: _edit, child: const Text('Sửa')),
                  if (st == 0) OutlinedButton(onPressed: _delete, child: const Text('Xoá')),
                  if (st == 0 || st == 1)
                    OutlinedButton(
                        onPressed: () => _step('cancel', 'Đã huỷ đơn', confirmMsg: 'Huỷ đơn bán này?', confirmText: 'Huỷ đơn'),
                        child: const Text('Huỷ đơn')),
                ]),
              ),
            ),
          ]);
        },
      ),
    );
  }
}

/// Dòng hàng đang soạn trong form.
class _Line {
  _Line({required this.productId, required this.productName, this.lotId, this.lotName, required this.kg, required this.price, this.vatRate});
  String productId;
  String productName;
  String? lotId;
  String? lotName;
  double kg;
  int price;
  Object? vatRate;
  int get amount => (kg * price).round();
}

/// Tạo / sửa đơn bán (chỉ sửa khi còn nháp). [order] null = tạo mới.
class OrderFormScreen extends StatefulWidget {
  const OrderFormScreen({super.key, this.order});
  final Map<String, dynamic>? order;

  @override
  State<OrderFormScreen> createState() => _OrderFormScreenState();
}

class _OrderFormScreenState extends State<OrderFormScreen> {
  String? _customerId;
  String? _customerName;
  int _payment = 1;
  final _note = TextEditingController();
  final _lines = <_Line>[];
  String? _error;
  bool _saving = false;
  bool _ready = false;
  Map<String, String> _products = {};
  Map<String, String> _lotNames = {};

  @override
  void initState() {
    super.initState();
    final o = widget.order;
    if (o != null) {
      _customerId = '${o['customerId']}';
      _payment = statusOf(o['paymentMethod']) == 0 ? 1 : statusOf(o['paymentMethod']);
      _note.text = '${o['note'] ?? ''}';
    }
    WidgetsBinding.instance.addPostFrameCallback((_) => _init());
  }

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  Future<void> _init() async {
    final c = api(context);
    _products = await loadNames(c, 'api/app/products', 'name');
    _lotNames = await loadNames(c, 'api/app/lots', 'lotCode');
    final o = widget.order;
    if (o != null) {
      try {
        _customerName = '${(await c.getMap('api/app/customers/${o['customerId']}'))['fullName'] ?? ''}';
      } on ApiException {
        _customerName = null;
      }
      for (final x in (o['details'] as List? ?? []).whereType<Map<String, dynamic>>()) {
        _lines.add(_Line(
          productId: '${x['productId']}',
          productName: _products['${x['productId']}'] ?? 'Sản phẩm',
          lotId: x['lotId'] == null ? null : '${x['lotId']}',
          lotName: x['lotId'] == null ? null : _lotNames['${x['lotId']}'],
          kg: (asNum(x['quantityKg']) ?? 0).toDouble(),
          price: (asNum(x['unitPrice']) ?? 0).round(),
          vatRate: x['vatRate'],
        ));
      }
    }
    if (mounted) setState(() => _ready = true);
  }

  int get _total => _lines.fold(0, (s, l) => s + l.amount);

  Future<void> _pickCustomer() async {
    final r = await showDialog<Map<String, String>>(context: context, builder: (_) => _CustomerPicker(client: api(context)));
    if (r != null) {
      setState(() {
        _customerId = r['id'];
        _customerName = r['name'];
        _error = null;
      });
    }
  }

  Future<void> _editLine([int? index]) async {
    final r = await showDialog<_Line>(
      context: context,
      builder: (_) => _LineDialog(client: api(context), products: _products, lotNames: _lotNames, initial: index == null ? null : _lines[index]),
    );
    if (r == null) return;
    setState(() {
      if (index == null) {
        _lines.add(r);
      } else {
        _lines[index] = r;
      }
      _error = null;
    });
  }

  Future<void> _save() async {
    if (_customerId == null) {
      setState(() => _error = 'Chọn khách hàng');
      return;
    }
    if (_lines.isEmpty) {
      setState(() => _error = 'Thêm ít nhất một dòng hàng');
      return;
    }
    setState(() {
      _saving = true;
      _error = null;
    });
    final old = widget.order;
    final body = {
      'orderNo': old?['orderNo'] ?? 'BH${DateTime.now().millisecondsSinceEpoch}',
      'customerId': _customerId,
      'orderDate': old?['orderDate'] ?? isoDate(DateTime.now()),
      'deliveryDate': old?['deliveryDate'],
      'discountAmount': old?['discountAmount'] ?? 0,
      'paymentMethod': _payment,
      'details': [
        for (final l in _lines)
          {'productId': l.productId, 'lotId': l.lotId, 'quantityKg': l.kg, 'unitPrice': l.price, 'vatRate': l.vatRate},
      ],
      'note': _note.text.trim().isEmpty ? null : _note.text.trim(),
    };
    final c = api(context);
    final ok = await runAction(context, () async {
      if (old == null) {
        await c.post('api/app/sales-orders', body);
      } else {
        await c.put('api/app/sales-orders/${old['id']}', body);
      }
    }, success: old == null ? 'Đã tạo đơn bán' : 'Đã lưu đơn bán');
    if (!mounted) return;
    if (ok) {
      Navigator.pop(context, true);
    } else {
      setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(widget.order == null ? 'Tạo đơn bán' : 'Sửa đơn bán')),
      body: !_ready
          ? const Center(child: CircularProgressIndicator())
          : ListView(padding: const EdgeInsets.all(16), children: [
              Card(
                child: ListTile(
                  title: Text(_customerName ?? (_customerId == null ? 'Chọn khách hàng *' : 'Khách hàng'),
                      style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
                  trailing: const Icon(Icons.search),
                  onTap: _pickCustomer,
                ),
              ),
              const SizedBox(height: 8),
              Text('Hàng bán', style: Theme.of(context).textTheme.titleMedium),
              for (var i = 0; i < _lines.length; i++)
                Card(
                  child: ListTile(
                    title: Text(_lines[i].productName, style: const TextStyle(fontSize: 20)),
                    subtitle: Text('${formatQty(_lines[i].kg)} kg × ${formatVnd(_lines[i].price)}'
                        '${_lines[i].lotName == null ? '' : '\nLô ${_lines[i].lotName}'}\n= ${formatVnd(_lines[i].amount)}'),
                    isThreeLine: true,
                    onTap: () => _editLine(i),
                    trailing: IconButton(
                      tooltip: 'Bỏ dòng',
                      icon: const Icon(Icons.close),
                      onPressed: () => setState(() => _lines.removeAt(i)),
                    ),
                  ),
                ),
              OutlinedButton.icon(onPressed: () => _editLine(), icon: const Icon(Icons.add), label: const Text('Thêm dòng hàng')),
              const SizedBox(height: 12),
              StatTile(label: 'Tổng tiền', value: formatVnd(_total)),
              const SizedBox(height: 8),
              DropdownButtonFormField<int>(
                initialValue: _payment,
                decoration: const InputDecoration(labelText: 'Hình thức thanh toán'),
                items: [for (final e in _paymentLabels.entries) DropdownMenuItem(value: e.key, child: Text(e.value, style: const TextStyle(fontSize: 20)))],
                onChanged: (v) => setState(() => _payment = v ?? 1),
              ),
              const SizedBox(height: 12),
              TextField(controller: _note, maxLines: 2, decoration: const InputDecoration(labelText: 'Ghi chú')),
              if (_error != null)
                Padding(
                  padding: const EdgeInsets.only(top: 12),
                  child: Text(_error!, style: TextStyle(fontSize: 18, color: Theme.of(context).colorScheme.error)),
                ),
              const SizedBox(height: 16),
              FilledButton(
                onPressed: _saving ? null : _save,
                child: _saving
                    ? const SizedBox(height: 22, width: 22, child: CircularProgressIndicator(strokeWidth: 2))
                    : const Text('Lưu đơn'),
              ),
            ]),
    );
  }
}

/// Hộp chọn khách có tìm kiếm (gọi server theo Filter).
class _CustomerPicker extends StatefulWidget {
  const _CustomerPicker({required this.client});
  final RestClient client;

  @override
  State<_CustomerPicker> createState() => _CustomerPickerState();
}

class _CustomerPickerState extends State<_CustomerPicker> {
  final _q = TextEditingController();
  late Future<List<Map<String, dynamic>>> _future = _fetch();

  Future<List<Map<String, dynamic>>> _fetch() async => (await widget.client.getPaged('api/app/customers',
          query: {'Filter': _q.text.trim().isEmpty ? null : _q.text.trim()}, take: 30, sorting: 'FullName'))
      .items;

  @override
  void dispose() {
    _q.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Chọn khách hàng'),
      content: SizedBox(
        width: double.maxFinite,
        height: 420,
        child: Column(children: [
          TextField(
            controller: _q,
            textInputAction: TextInputAction.search,
            decoration: const InputDecoration(hintText: 'Tìm theo tên, số điện thoại', prefixIcon: Icon(Icons.search)),
            onSubmitted: (_) => setState(() => _future = _fetch()),
          ),
          Expanded(
            child: FutureBuilder<List<Map<String, dynamic>>>(
              future: _future,
              builder: (context, snap) {
                if (snap.connectionState != ConnectionState.done) return const Center(child: CircularProgressIndicator());
                if (snap.hasError) {
                  return ErrorRetry(message: '${snap.error}', onRetry: () => setState(() => _future = _fetch()));
                }
                final items = snap.data!;
                if (items.isEmpty) return const Center(child: Text('Không có khách phù hợp', style: TextStyle(fontSize: 18)));
                return ListView(children: [
                  for (final c in items)
                    ListTile(
                      title: Text('${c['fullName'] ?? ''}', style: const TextStyle(fontSize: 20)),
                      subtitle: Text('${c['phoneNumber'] ?? ''}'),
                      onTap: () => Navigator.pop(context, {'id': '${c['id']}', 'name': '${c['fullName'] ?? ''}'}),
                    ),
                ]);
              },
            ),
          ),
        ]),
      ),
      actions: [TextButton(onPressed: () => Navigator.pop(context), child: const Text('Đóng'))],
    );
  }
}

/// Thêm / sửa 1 dòng hàng: sản phẩm, lô (tuỳ chọn), kg, giá/kg.
class _LineDialog extends StatefulWidget {
  const _LineDialog({required this.client, required this.products, required this.lotNames, this.initial});
  final RestClient client;
  final Map<String, String> products;
  final Map<String, String> lotNames;
  final _Line? initial;

  @override
  State<_LineDialog> createState() => _LineDialogState();
}

class _LineDialogState extends State<_LineDialog> {
  final _form = GlobalKey<FormState>();
  late final _kg = TextEditingController(text: widget.initial == null ? '' : formatQty(widget.initial!.kg).replaceAll('.', ''));
  late final _price = TextEditingController(text: widget.initial == null ? '' : '${widget.initial!.price}');
  String? _productId;
  String? _lotId;
  List<Map<String, dynamic>> _lots = [];
  bool _lotsLoading = false;
  String? _lotError;
  String? _productError;

  @override
  void initState() {
    super.initState();
    _productId = widget.initial?.productId;
    _lotId = widget.initial?.lotId;
    if (_productId != null) _loadLots(_productId!);
  }

  @override
  void dispose() {
    _kg.dispose();
    _price.dispose();
    super.dispose();
  }

  Future<void> _loadLots(String productId) async {
    setState(() {
      _lotsLoading = true;
      _lotError = null;
    });
    try {
      final r = await widget.client.getPaged('api/app/inventory-lots', query: {'ProductId': productId}, take: 100);
      if (!mounted) return;
      setState(() => _lots = r.items.where((m) => (asNum(m['availableQuantityKg']) ?? 0) > 0).toList());
    } on ApiException catch (e) {
      if (mounted) setState(() => _lotError = e.message);
    } finally {
      if (mounted) setState(() => _lotsLoading = false);
    }
  }

  void _ok() {
    if (_productId == null) {
      setState(() => _productError = 'Chọn sản phẩm');
      return;
    }
    if (!_form.currentState!.validate()) return;
    final lot = _lots.where((m) => '${m['lotId']}' == _lotId).firstOrNull;
    Navigator.pop(
      context,
      _Line(
        productId: _productId!,
        productName: widget.products[_productId] ?? 'Sản phẩm',
        lotId: _lotId,
        lotName: _lotId == null ? null : (widget.lotNames[_lotId] ?? (lot == null ? widget.initial?.lotName : null)),
        kg: parseDecimal(_kg.text)!,
        price: parseVndAmountOrZero(_price.text),
        vatRate: widget.initial?.vatRate,
      ),
    );
  }

  int parseVndAmountOrZero(String s) => parseVndAmountValue(s) ?? 0;

  @override
  Widget build(BuildContext context) {
    final kg = parseDecimal(_kg.text) ?? 0;
    final price = parseVndAmountValue(_price.text) ?? 0;
    return AlertDialog(
      title: const Text('Dòng hàng'),
      content: SingleChildScrollView(
        child: Form(
          key: _form,
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            DropdownButtonFormField<String>(
              isExpanded: true,
              initialValue: widget.products.containsKey(_productId) ? _productId : null,
              decoration: InputDecoration(labelText: 'Sản phẩm *', errorText: _productError),
              items: [
                for (final e in widget.products.entries)
                  DropdownMenuItem(value: e.key, child: Text(e.value, style: const TextStyle(fontSize: 20), overflow: TextOverflow.ellipsis)),
              ],
              onChanged: (v) {
                setState(() {
                  _productId = v;
                  _productError = null;
                  _lotId = null;
                  _lots = [];
                });
                if (v != null) _loadLots(v);
              },
            ),
            const SizedBox(height: 12),
            if (_lotsLoading)
              const Padding(padding: EdgeInsets.all(8), child: CircularProgressIndicator())
            else if (_lotError != null)
              Text(_lotError!, style: TextStyle(fontSize: 16, color: Theme.of(context).colorScheme.error))
            else
              DropdownButtonFormField<String?>(
                isExpanded: true,
                initialValue: _lots.any((m) => '${m['lotId']}' == _lotId) ? _lotId : null,
                decoration: const InputDecoration(labelText: 'Lô hàng (không bắt buộc)'),
                items: [
                  const DropdownMenuItem<String?>(value: null, child: Text('Không chọn lô', style: TextStyle(fontSize: 20))),
                  for (final m in _lots)
                    DropdownMenuItem<String?>(
                      value: '${m['lotId']}',
                      child: Text('${widget.lotNames['${m['lotId']}'] ?? 'Lô'} · còn ${formatQty(asNum(m['availableQuantityKg']))} kg',
                          style: const TextStyle(fontSize: 18), overflow: TextOverflow.ellipsis),
                    ),
                ],
                onChanged: (v) => setState(() => _lotId = v),
              ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _kg,
              keyboardType: const TextInputType.numberWithOptions(decimal: true),
              decoration: const InputDecoration(labelText: 'Số kg *'),
              onChanged: (_) => setState(() {}),
              validator: (v) {
                final d = parseDecimal(v ?? '');
                if (d == null || d <= 0) return 'Nhập số kg lớn hơn 0';
                return null;
              },
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _price,
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(labelText: 'Giá mỗi kg (đồng) *'),
              onChanged: (_) => setState(() {}),
              validator: (v) {
                final r = parseVndAmount(v ?? '');
                return r.ok ? null : r.error;
              },
            ),
            const SizedBox(height: 12),
            Text('Thành tiền: ${formatVnd((kg * price).round())}', style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
          ]),
        ),
      ),
      actions: [
        TextButton(onPressed: () => Navigator.pop(context), child: const Text('Thôi')),
        FilledButton(onPressed: _ok, child: const Text('Xong')),
      ],
    );
  }
}

/// Giá trị VND nguyên từ ô nhập; sai → null.
int? parseVndAmountValue(String s) => parseVndAmount(s).value;
