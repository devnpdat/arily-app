import 'package:flutter/material.dart';

import '../../data/models.dart' show parseVndAmount;
import '../common/common.dart';
import 'purchase_common.dart';

String _productName(Json p) => '${p['name'] ?? ''}';

/// Bảng giá niêm yết hôm nay theo sản phẩm / loại hàng. GET api/app/price-board/today.
class PriceBoardScreen extends StatefulWidget {
  const PriceBoardScreen({super.key});

  @override
  State<PriceBoardScreen> createState() => _PriceBoardScreenState();
}

class _PriceBoardScreenState extends State<PriceBoardScreen> {
  Json? _product;
  int _rev = 0; // tăng sau khi đặt giá để AsyncLoader tải lại

  Future<void> _pickProduct() async {
    final p = await pickEntity(context, title: 'Chọn sản phẩm', path: 'api/app/products', nameOf: _productName);
    if (p != null && mounted) setState(() => _product = p);
  }

  Future<List<Json>> _load() async {
    final j = await api(context).get('api/app/price-board/today', {'productId': _product!['id']});
    return asJsonList(j);
  }

  Future<void> _publish(List<Json> today, {String? grade}) async {
    final done = await showDialog<bool>(
      context: context,
      builder: (_) => _PublishDialog(client: api(context), product: _product!, today: today, initialGrade: grade),
    );
    if (done == true && mounted) setState(() => _rev++);
  }

  @override
  Widget build(BuildContext context) {
    final product = _product;
    return Scaffold(
      appBar: AppBar(
        title: const Text('Bảng giá hôm nay'),
        actions: [
          if (product != null)
            IconButton(
              icon: const Icon(Icons.history),
              tooltip: 'Lịch sử giá',
              onPressed: () => Navigator.push(
                context,
                MaterialPageRoute<void>(builder: (_) => _PriceHistoryScreen(product: product)),
              ),
            ),
        ],
      ),
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.all(12),
          child: OutlinedButton.icon(
            onPressed: _pickProduct,
            icon: const Icon(Icons.eco),
            label: Text(product == null ? 'Chọn sản phẩm' : _productName(product)),
          ),
        ),
        Expanded(
          child: product == null
              ? const Center(
                  child: Padding(
                    padding: EdgeInsets.all(24),
                    child: Text('Chọn sản phẩm để xem giá hôm nay',
                        textAlign: TextAlign.center, style: TextStyle(fontSize: 20)),
                  ),
                )
              : AsyncLoader<List<Json>>(
                  key: ValueKey('${_product!['id']}-$_rev'),
                  load: _load,
                  isEmpty: (d) => d.isEmpty,
                  emptyText: 'Hôm nay chưa đặt giá.\nBấm "Đặt giá" để niêm yết.',
                  builder: (context, data, reload) => RefreshIndicator(
                    onRefresh: reload,
                    child: ListView.builder(
                      padding: const EdgeInsets.fromLTRB(12, 0, 12, 100),
                      itemCount: data.length,
                      itemBuilder: (_, i) => _TodayTile(
                        entry: data[i],
                        onTap: () => _publish(data, grade: data[i]['grade'] as String?),
                      ),
                    ),
                  ),
                ),
        ),
      ]),
      floatingActionButton: product == null
          ? null
          : FloatingActionButton.extended(
              onPressed: () async {
                List<Json> today = const [];
                try {
                  today = await _load();
                } on ApiException {
                  // Vẫn cho đặt giá; chỉ mất cảnh báo đổi giá lớn.
                }
                if (mounted) await _publish(today);
              },
              icon: const Icon(Icons.add),
              label: const Text('Đặt giá'),
            ),
    );
  }
}

class _TodayTile extends StatelessWidget {
  const _TodayTile({required this.entry, required this.onTap});
  final Json entry;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final grade = (entry['grade'] as String?)?.trim();
    final price = asNum(entry['unitPricePerKg']) ?? 0;
    final change = asNum(entry['changeAmount']);
    final percent = asNum(entry['changePercent']);
    final Color? color = change == null || change == 0
        ? null
        : (change > 0 ? Colors.green.shade700 : Colors.red.shade700);
    final changeText = change == null
        ? 'Chưa có giá hôm qua'
        : '${change > 0 ? '+' : ''}${formatVnd(change)}/kg${percent == null ? '' : ' (${formatQty(percent)}%)'}';
    return Card(
      child: ListTile(
        onTap: onTap,
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
        title: Text(grade == null || grade.isEmpty ? 'Không phân loại' : grade,
            style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
        subtitle: Text(changeText, style: TextStyle(fontSize: 16, color: color)),
        trailing: Text('${formatVnd(price)}/kg', style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w800)),
      ),
    );
  }
}

/// Hộp thoại đặt giá. Tự gọi API; đóng với true khi thành công.
class _PublishDialog extends StatefulWidget {
  const _PublishDialog({required this.client, required this.product, required this.today, this.initialGrade});
  final RestClient client;
  final Json product;
  final List<Json> today;
  final String? initialGrade;

  @override
  State<_PublishDialog> createState() => _PublishDialogState();
}

class _PublishDialogState extends State<_PublishDialog> {
  final _form = GlobalKey<FormState>();
  late final _grade = TextEditingController(text: widget.initialGrade ?? '');
  final _price = TextEditingController();
  final _note = TextEditingController();
  bool _busy = false;
  // Một lần mở hộp thoại = một ClientRequestId, bấm lại khi lỗi mạng không tạo bản trùng.
  final _requestId = newGuid();

  @override
  void dispose() {
    _grade.dispose();
    _price.dispose();
    _note.dispose();
    super.dispose();
  }

  num? _currentPrice(String grade) {
    for (final e in widget.today) {
      if (((e['grade'] as String?) ?? '').trim() == grade) return asNum(e['unitPricePerKg']);
    }
    return null;
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    final price = parseVndAmount(_price.text).value!;
    final grade = _grade.text.trim();
    var large = false;
    final old = _currentPrice(grade);
    if (old != null && old > 0 && (price - old).abs() / old > 0.5) {
      final ok = await confirm(
        context,
        'Giá đổi hơn 50% so với giá đang niêm yết (${formatVnd(old)}/kg → ${formatVnd(price)}/kg). Vẫn đặt giá?',
        confirmText: 'Vẫn đặt',
      );
      if (!ok || !mounted) return;
      large = true;
    }
    setState(() => _busy = true);
    final ok = await runAction(
      context,
      () async {
        await widget.client.post('api/app/price-board', {
          'productId': widget.product['id'],
          'grade': grade.isEmpty ? null : grade,
          'unitPricePerKg': price,
          'note': _note.text.trim().isEmpty ? null : _note.text.trim(),
          'clientRequestId': _requestId,
          'confirmLargeChange': large,
        });
      },
      success: 'Đã đặt giá',
    );
    if (!mounted) return;
    if (ok) {
      Navigator.pop(context, true);
    } else {
      setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
        title: Text('Đặt giá: ${_productName(widget.product)}'),
        content: SingleChildScrollView(
          child: Form(
            key: _form,
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              TextFormField(
                controller: _grade,
                maxLength: 50,
                style: const TextStyle(fontSize: 20),
                decoration: const InputDecoration(labelText: 'Loại hàng (vd: Loại 1, Hàng xô)', counterText: ''),
              ),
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
              TextFormField(
                controller: _note,
                maxLength: 300,
                style: const TextStyle(fontSize: 20),
                decoration: const InputDecoration(labelText: 'Ghi chú (không bắt buộc)', counterText: ''),
              ),
            ]),
          ),
        ),
        actions: [
          TextButton(
            onPressed: _busy ? null : () => Navigator.pop(context, false),
            child: const Text('Thôi', style: TextStyle(fontSize: 20)),
          ),
          FilledButton(onPressed: _busy ? null : _submit, child: const Text('Đặt giá')),
        ],
      );
}

/// Lịch sử giá 30 ngày gần nhất, gộp theo ngày. GET api/app/price-board/history.
class _PriceHistoryScreen extends StatelessWidget {
  const _PriceHistoryScreen({required this.product});
  final Json product;

  Future<List<Json>> _load(BuildContext context) async {
    final now = DateTime.now();
    final j = await api(context).get('api/app/price-board/history', {
      'productId': product['id'],
      'from': isoDate(now.subtract(const Duration(days: 30))),
      'to': isoDate(now),
    });
    return asJsonList(j);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: Text('Lịch sử giá: ${_productName(product)}')),
        body: AsyncLoader<List<Json>>(
          load: () => _load(context),
          isEmpty: (d) => d.isEmpty,
          emptyText: 'Chưa có lịch sử giá 30 ngày qua',
          builder: (context, data, reload) {
            final byDate = <String, List<Json>>{};
            for (final e in data) {
              byDate.putIfAbsent('${e['effectiveDate']}', () => []).add(e);
            }
            final days = byDate.keys.toList()..sort((a, b) => b.compareTo(a));
            return RefreshIndicator(
              onRefresh: reload,
              child: ListView.builder(
                padding: const EdgeInsets.all(12),
                itemCount: days.length,
                itemBuilder: (_, i) {
                  final day = days[i];
                  final rows = byDate[day]!..sort((a, b) => (asNum(b['version']) ?? 0).compareTo(asNum(a['version']) ?? 0));
                  return Card(
                    child: Padding(
                      padding: const EdgeInsets.all(12),
                      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                        Text(formatDate(day), style: Theme.of(context).textTheme.titleMedium),
                        const SizedBox(height: 4),
                        for (final r in rows)
                          Padding(
                            padding: const EdgeInsets.symmetric(vertical: 4),
                            child: Row(children: [
                              Expanded(
                                child: Text(
                                  '${((r['grade'] as String?) ?? '').trim().isEmpty ? 'Không phân loại' : r['grade']}'
                                  ' · lúc ${formatDateTime(r['publishedAt']).split(' ').last}',
                                  style: const TextStyle(fontSize: 18),
                                ),
                              ),
                              Text('${formatVnd(asNum(r['unitPricePerKg']) ?? 0)}/kg',
                                  style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700)),
                            ]),
                          ),
                      ]),
                    ),
                  );
                },
              ),
            );
          },
        ),
      );
}
