import 'package:flutter/material.dart';

import '../common/common.dart';
import 'sales_common.dart';
import 'sales_tab.dart';

/// Loại khách (CustomerType là chuỗi tự do ở server; app dùng 3 mã này).
const customerTypes = {
  'company': 'Công ty',
  'yard': 'Vựa',
  'market': 'Chợ đầu mối',
};

String customerTypeLabel(Object? v) => customerTypes['$v'] ?? (v == null ? '' : '$v');

/// Danh sách khách hàng: tìm, thêm, bấm vào xem chi tiết + công nợ.
class CustomersScreen extends StatefulWidget {
  const CustomersScreen({super.key});

  @override
  State<CustomersScreen> createState() => _CustomersScreenState();
}

class _CustomersScreenState extends State<CustomersScreen> {
  final _loader = GlobalKey<SalesLoaderState<List<Map<String, dynamic>>>>();
  final _search = TextEditingController();
  String _filter = '';

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  Future<List<Map<String, dynamic>>> _load() async {
    final r = await api(context).getPaged('api/app/customers',
        query: {'Filter': _filter.isEmpty ? null : _filter}, sorting: 'FullName');
    return r.items;
  }

  Future<void> _add() async {
    final ok = await Navigator.push<bool>(
        context, MaterialPageRoute(builder: (_) => const CustomerFormScreen()));
    if (ok == true) _loader.currentState?.reload();
  }

  Future<void> _open(Map<String, dynamic> c) async {
    await Navigator.push(context, MaterialPageRoute(builder: (_) => CustomerDetailScreen(customerId: '${c['id']}')));
    _loader.currentState?.reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Khách hàng')),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _add,
        icon: const Icon(Icons.add),
        label: const Text('Thêm khách'),
      ),
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 12, 12, 4),
          child: TextField(
            controller: _search,
            textInputAction: TextInputAction.search,
            decoration: InputDecoration(
              hintText: 'Tìm theo tên, số điện thoại',
              prefixIcon: const Icon(Icons.search),
              suffixIcon: _filter.isEmpty
                  ? null
                  : IconButton(
                      icon: const Icon(Icons.clear),
                      onPressed: () {
                        _search.clear();
                        _filter = '';
                        _loader.currentState?.reload();
                      }),
            ),
            onSubmitted: (v) {
              _filter = v.trim();
              _loader.currentState?.reload();
            },
          ),
        ),
        Expanded(
          child: SalesLoader<List<Map<String, dynamic>>>(
            key: _loader,
            load: _load,
            isEmpty: (d) => d.isEmpty,
            emptyText: 'Chưa có khách hàng',
            builder: (context, items, reload) => RefreshIndicator(
              onRefresh: reload,
              child: ListView.separated(
                padding: const EdgeInsets.only(bottom: 96),
                itemCount: items.length,
                separatorBuilder: (_, _) => const Divider(height: 1),
                itemBuilder: (_, i) {
                  final c = items[i];
                  final type = customerTypeLabel(c['customerType']);
                  final phone = (c['phoneNumber'] ?? '') as String;
                  return ListTile(
                    title: Text('${c['fullName'] ?? ''}', style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
                    subtitle: Text([if (type.isNotEmpty) type, if (phone.isNotEmpty) phone].join(' · '),
                        style: const TextStyle(fontSize: 17)),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () => _open(c),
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

/// Thêm / sửa khách. [customer] null = thêm mới.
class CustomerFormScreen extends StatefulWidget {
  const CustomerFormScreen({super.key, this.customer});
  final Map<String, dynamic>? customer;

  @override
  State<CustomerFormScreen> createState() => _CustomerFormScreenState();
}

class _CustomerFormScreenState extends State<CustomerFormScreen> {
  final _form = GlobalKey<FormState>();
  late final _name = TextEditingController(text: '${widget.customer?['fullName'] ?? ''}');
  late final _phone = TextEditingController(text: '${widget.customer?['phoneNumber'] ?? ''}');
  late final _tax = TextEditingController(text: '${widget.customer?['taxCode'] ?? ''}');
  late final _address = TextEditingController(text: '${widget.customer?['address'] ?? ''}');
  late final _note = TextEditingController(text: '${widget.customer?['note'] ?? ''}');
  late String? _type = customerTypes.containsKey(widget.customer?['customerType'])
      ? widget.customer!['customerType'] as String
      : null;
  bool _saving = false;

  @override
  void dispose() {
    for (final c in [_name, _phone, _tax, _address, _note]) {
      c.dispose();
    }
    super.dispose();
  }

  String? _nullIfEmpty(String s) => s.trim().isEmpty ? null : s.trim();

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _saving = true);
    final old = widget.customer;
    final body = {
      // Server bắt buộc mã khách; khách mới tự sinh mã, khách cũ giữ nguyên.
      'code': old?['code'] ?? 'KH${DateTime.now().millisecondsSinceEpoch}',
      'fullName': _name.text.trim(),
      'phoneNumber': _nullIfEmpty(_phone.text),
      'email': old?['email'],
      'customerType': _type,
      'provinceCode': old?['provinceCode'],
      'districtCode': old?['districtCode'],
      'address': _nullIfEmpty(_address.text),
      'note': _nullIfEmpty(_note.text),
      'status': old?['status'] ?? 1,
      'taxCode': _nullIfEmpty(_tax.text),
      'legalName': old?['legalName'],
    };
    final c = api(context);
    final ok = await runAction(context, () async {
      if (old == null) {
        await c.post('api/app/customers', body);
      } else {
        await c.put('api/app/customers/${old['id']}', body);
      }
    }, success: old == null ? 'Đã thêm khách hàng' : 'Đã lưu khách hàng');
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
      appBar: AppBar(title: Text(widget.customer == null ? 'Thêm khách hàng' : 'Sửa khách hàng')),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          TextFormField(
            controller: _name,
            decoration: const InputDecoration(labelText: 'Tên khách hàng *'),
            textCapitalization: TextCapitalization.words,
            validator: (v) => (v ?? '').trim().isEmpty ? 'Nhập tên khách hàng' : null,
          ),
          const SizedBox(height: 16),
          DropdownButtonFormField<String>(
            initialValue: _type,
            decoration: const InputDecoration(labelText: 'Loại khách'),
            items: [
              for (final e in customerTypes.entries)
                DropdownMenuItem(value: e.key, child: Text(e.value, style: const TextStyle(fontSize: 20))),
            ],
            onChanged: (v) => setState(() => _type = v),
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _phone,
            keyboardType: TextInputType.phone,
            decoration: const InputDecoration(labelText: 'Số điện thoại'),
            validator: (v) {
              final s = (v ?? '').trim();
              if (s.isEmpty) return null;
              return RegExp(r'^[0-9+ ]{8,15}$').hasMatch(s) ? null : 'Số điện thoại không đúng';
            },
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _tax,
            keyboardType: TextInputType.number,
            decoration: const InputDecoration(labelText: 'Mã số thuế'),
            validator: (v) {
              final s = (v ?? '').trim();
              if (s.isEmpty) return null;
              return RegExp(r'^\d{10}(-\d{3})?$').hasMatch(s) ? null : 'Mã số thuế gồm 10 số (hoặc 10 số-3 số)';
            },
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _address,
            maxLines: 2,
            decoration: const InputDecoration(labelText: 'Địa chỉ'),
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _note,
            maxLines: 2,
            decoration: const InputDecoration(labelText: 'Ghi chú'),
          ),
          const SizedBox(height: 24),
          FilledButton(
            onPressed: _saving ? null : _save,
            child: _saving
                ? const SizedBox(height: 22, width: 22, child: CircularProgressIndicator(strokeWidth: 2))
                : const Text('Lưu'),
          ),
        ]),
      ),
    );
  }
}

class _CustomerBundle {
  _CustomerBundle(this.customer, this.ledger, this.orders);
  final Map<String, dynamic> customer;
  final List<Map<String, dynamic>> ledger;
  final List<Map<String, dynamic>> orders;
}

const _ledgerLabels = {1: 'Bán hàng', 2: 'Thu tiền', 3: 'Chiết khấu', 4: 'Trả hàng'};

/// Chi tiết khách: thông tin, công nợ phải thu, các đơn bán.
class CustomerDetailScreen extends StatefulWidget {
  const CustomerDetailScreen({super.key, required this.customerId});
  final String customerId;

  @override
  State<CustomerDetailScreen> createState() => _CustomerDetailScreenState();
}

class _CustomerDetailScreenState extends State<CustomerDetailScreen> {
  final _loader = GlobalKey<SalesLoaderState<_CustomerBundle>>();
  Map<String, dynamic>? _customer;

  Future<_CustomerBundle> _load() async {
    final c = api(context);
    final id = widget.customerId;
    final customer = await c.getMap('api/app/customers/$id');
    final ledger = await c.getPaged('api/app/customer-debt-ledgers',
        query: {'CustomerId': id}, take: 100, sorting: 'TransactionDate desc');
    final orders = await c.getPaged('api/app/sales-orders',
        query: {'CustomerId': id}, take: 100, sorting: 'OrderDate desc');
    _customer = customer;
    return _CustomerBundle(customer, ledger.items, orders.items);
  }

  Future<void> _edit() async {
    final cur = _customer;
    if (cur == null) return;
    final ok = await Navigator.push<bool>(
        context, MaterialPageRoute(builder: (_) => CustomerFormScreen(customer: cur)));
    if (ok == true) _loader.currentState?.reload();
  }

  Future<void> _delete() async {
    final cur = _customer;
    if (cur == null) return;
    if (!await confirm(context, 'Xoá khách "${cur['fullName']}"?', confirmText: 'Xoá')) return;
    if (!mounted) return;
    final c = api(context);
    final ok = await runAction(context, () => c.delete('api/app/customers/${cur['id']}'), success: 'Đã xoá khách hàng');
    if (ok && mounted) Navigator.pop(context, true);
  }

  Future<void> _openOrder(Map<String, dynamic> o) async {
    await Navigator.push(context, MaterialPageRoute(builder: (_) => OrderDetailScreen(orderId: '${o['id']}')));
    _loader.currentState?.reload();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Khách hàng'), actions: [
        IconButton(tooltip: 'Sửa', icon: const Icon(Icons.edit), onPressed: _edit),
        IconButton(tooltip: 'Xoá', icon: const Icon(Icons.delete_outline), onPressed: _delete),
      ]),
      body: SalesLoader<_CustomerBundle>(
        key: _loader,
        load: _load,
        builder: (context, d, reload) {
          final c = d.customer;
          // Sắp xếp mới → cũ: dòng đầu mang số dư hiện tại.
          final balance = d.ledger.isEmpty ? 0 : (asNum(d.ledger.first['runningBalance']) ?? 0);
          String line(String label, Object? v) => (v == null || '$v'.isEmpty) ? '' : '$label: $v\n';
          final info = (line('Loại', customerTypeLabel(c['customerType'])) +
                  line('Điện thoại', c['phoneNumber']) +
                  line('Mã số thuế', c['taxCode']) +
                  line('Địa chỉ', c['address']) +
                  line('Ghi chú', c['note']))
              .trim();
          return RefreshIndicator(
            onRefresh: reload,
            child: ListView(padding: const EdgeInsets.all(12), children: [
              Text('${c['fullName'] ?? ''}', style: Theme.of(context).textTheme.titleLarge),
              if (info.isNotEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(info, style: const TextStyle(fontSize: 18))),
              const SizedBox(height: 8),
              StatTile(
                label: 'Còn phải thu',
                value: formatVnd(balance),
                color: balance > 0 ? Theme.of(context).colorScheme.error : null,
              ),
              const SizedBox(height: 8),
              Text('Công nợ phát sinh', style: Theme.of(context).textTheme.titleMedium),
              if (d.ledger.isEmpty) const Padding(padding: EdgeInsets.all(12), child: Text('Chưa có phát sinh', style: TextStyle(fontSize: 18))),
              for (final l in d.ledger)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text('${_ledgerLabels[statusOf(l['ledgerType'])] ?? 'Khác'}  ${money(l, 'amount')}',
                      style: const TextStyle(fontSize: 19)),
                  subtitle: Text('${formatDate(l['transactionDate'])}'
                      '${(l['referenceNo'] ?? '') == '' ? '' : ' · ${l['referenceNo']}'}'),
                  trailing: Text('Dư ${money(l, 'runningBalance')}', style: const TextStyle(fontSize: 17)),
                ),
              const Divider(height: 32),
              Text('Đơn bán', style: Theme.of(context).textTheme.titleMedium),
              if (d.orders.isEmpty) const Padding(padding: EdgeInsets.all(12), child: Text('Chưa có đơn bán', style: TextStyle(fontSize: 18))),
              for (final o in d.orders)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text('${o['orderNo'] ?? ''} · ${money(o, 'netAmount')}', style: const TextStyle(fontSize: 19)),
                  subtitle: Text(formatDate(o['orderDate'])),
                  trailing: StatusChip(statusOf(o['status'])),
                  onTap: () => _openOrder(o),
                ),
            ]),
          );
        },
      ),
    );
  }
}
