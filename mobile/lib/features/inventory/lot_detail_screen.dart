import 'package:flutter/material.dart';

import '../common/common.dart';
import 'inventory_data.dart';

class _LotBundle {
  _LotBundle(this.lot, this.readiness, this.warehouse, this.product);
  final Map<String, dynamic> lot;
  final Map<String, dynamic>? readiness;
  final String warehouse;
  final String product;
}

/// Chi tiết lô: thông tin, sẵn sàng EUDR, sửa nguồn gốc.
class LotDetailScreen extends StatefulWidget {
  const LotDetailScreen({super.key, required this.lotId, this.lotCode});
  final String lotId;
  final String? lotCode;

  @override
  State<LotDetailScreen> createState() => _LotDetailScreenState();
}

class _LotDetailScreenState extends State<LotDetailScreen> {
  int _gen = 0;

  Future<_LotBundle> _load() async {
    final c = api(context);
    final lot = await c.getMap('api/app/lots/${widget.lotId}');
    Map<String, dynamic>? readiness;
    try {
      readiness = await c.getMap('api/app/lots/${widget.lotId}/eudr-readiness');
    } on ApiException {
      readiness = null; // không có quyền / lỗi: vẫn hiện thông tin lô
    }
    String warehouse = '-';
    String product = '-';
    try {
      final w = await c.getMap('api/app/warehouses/${lot['warehouseId']}');
      warehouse = '${w['name']}';
    } on ApiException {
      warehouse = shortId(lot['warehouseId']);
    }
    try {
      final p = await c.getMap('api/app/products/${lot['productId']}');
      product = '${p['name']}';
    } on ApiException {
      product = shortId(lot['productId']);
    }
    return _LotBundle(lot, readiness, warehouse, product);
  }

  Future<void> _editOrigin(Map<String, dynamic> lot) async {
    final ok = await Navigator.push<bool>(
        context, MaterialPageRoute(builder: (_) => LotOriginScreen(lot: lot)));
    if (ok == true && mounted) setState(() => _gen++);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(widget.lotCode == null ? 'Chi tiết lô' : 'Lô ${widget.lotCode}')),
      body: AsyncLoader<_LotBundle>(
        key: ValueKey(_gen),
        load: _load,
        builder: (context, d, reload) {
          final lot = d.lot;
          final issues = (d.readiness?['issues'] as List?)?.whereType<Map<String, dynamic>>().toList() ?? [];
          return RefreshIndicator(
            onRefresh: reload,
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(16),
              children: [
                Row(children: [
                  Expanded(
                      child: Text('${lot['lotCode']}',
                          style: const TextStyle(fontSize: 28, fontWeight: FontWeight.w800))),
                  lotStatusChip(lot['status']),
                ]),
                const SizedBox(height: 8),
                _line('Sản phẩm', d.product),
                _line('Kho', d.warehouse),
                _line('Nhập ngày', formatDate(lot['receivedAt'])),
                _line('Khối lượng nhập', '${formatQty(asNum(lot['receivedQuantityKg']))} kg'),
                _line('Còn lại', '${formatQty(asNum(lot['currentQuantityKg']))} kg'),
                if ((lot['note'] as String?)?.isNotEmpty ?? false) _line('Ghi chú', '${lot['note']}'),
                const Divider(height: 32),
                Row(children: [
                  const Expanded(
                      child: Text('Nguồn gốc xuất khẩu',
                          style: TextStyle(fontSize: 22, fontWeight: FontWeight.w700))),
                  TextButton.icon(
                    onPressed: () => _editOrigin(lot),
                    icon: const Icon(Icons.edit),
                    label: const Text('Sửa', style: TextStyle(fontSize: 18)),
                  ),
                ]),
                _line('Mã vùng trồng', _orDash(lot['growingAreaCode'])),
                _line('Mã nơi đóng gói', _orDash(lot['packingHouseCode'])),
                _line('Ngày thu hoạch', _orDash(formatDate(lot['harvestDate']))),
                _line('Thị trường đến', _orDash(lot['destinationMarket'])),
                const Divider(height: 32),
                const Text('Sẵn sàng EUDR', style: TextStyle(fontSize: 22, fontWeight: FontWeight.w700)),
                const SizedBox(height: 8),
                if (d.readiness == null)
                  const Text('Chưa kiểm tra được', style: TextStyle(fontSize: 18))
                else ...[
                  Align(
                    alignment: Alignment.centerLeft,
                    child: d.readiness!['isReady'] == true
                        ? statusChip('Đủ hồ sơ', Colors.green.shade700)
                        : statusChip('Chưa đủ hồ sơ', Colors.red.shade700),
                  ),
                  if (issues.isEmpty && d.readiness!['isReady'] == true)
                    const ListTile(
                      leading: Icon(Icons.check_circle, color: Colors.green, size: 32),
                      title: Text('Đạt mọi điều kiện', style: TextStyle(fontSize: 18)),
                    ),
                  for (final i in issues)
                    ListTile(
                      contentPadding: EdgeInsets.zero,
                      leading: asNum(i['severity']) == 1
                          ? Icon(Icons.cancel, color: Colors.red.shade700, size: 32)
                          : Icon(Icons.warning_amber, color: Colors.orange.shade800, size: 32),
                      title: Text('${i['message']}', style: const TextStyle(fontSize: 18)),
                      subtitle: Text(asNum(i['severity']) == 1 ? 'Chưa đạt (bắt buộc)' : 'Nên bổ sung'),
                    ),
                ],
              ],
            ),
          );
        },
      ),
    );
  }

  String _orDash(Object? v) => (v == null || '$v'.isEmpty) ? '-' : '$v';

  Widget _line(String k, String v) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 4),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          SizedBox(width: 150, child: Text(k, style: const TextStyle(fontSize: 18, color: Colors.black54))),
          Expanded(child: Text(v, style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600))),
        ]),
      );
}

/// Sửa nguồn gốc lô: PUT api/app/lots/{id}/origin.
/// Trường để trống mà trước đó có giá trị → gửi cờ Clear; trống từ đầu → gửi null (giữ nguyên).
class LotOriginScreen extends StatefulWidget {
  const LotOriginScreen({super.key, required this.lot});
  final Map<String, dynamic> lot;

  @override
  State<LotOriginScreen> createState() => _LotOriginScreenState();
}

class _LotOriginScreenState extends State<LotOriginScreen> {
  final _form = GlobalKey<FormState>();
  late final _area = TextEditingController(text: widget.lot['growingAreaCode'] as String? ?? '');
  late final _packing = TextEditingController(text: widget.lot['packingHouseCode'] as String? ?? '');
  late final _market = TextEditingController(text: widget.lot['destinationMarket'] as String? ?? '');
  late DateTime? _harvest = DateTime.tryParse('${widget.lot['harvestDate'] ?? ''}');
  bool _saving = false;

  @override
  void dispose() {
    _area.dispose();
    _packing.dispose();
    _market.dispose();
    super.dispose();
  }

  Future<void> _pickDate() async {
    final now = DateTime.now();
    final d = await showDatePicker(
      context: context,
      initialDate: _harvest ?? now,
      firstDate: DateTime(now.year - 2),
      lastDate: now.add(const Duration(days: 1)),
    );
    if (d != null) setState(() => _harvest = d);
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    final lot = widget.lot;
    String? val(TextEditingController c) => c.text.trim().isEmpty ? null : c.text.trim();
    bool had(String k) => ((lot[k] as String?) ?? '').isNotEmpty;
    final body = {
      'growingAreaCode': val(_area),
      'clearGrowingAreaCode': val(_area) == null && had('growingAreaCode'),
      'packingHouseCode': val(_packing),
      'clearPackingHouseCode': val(_packing) == null && had('packingHouseCode'),
      'harvestDate': _harvest == null ? null : isoDate(_harvest!),
      'clearHarvestDate': _harvest == null && lot['harvestDate'] != null,
      'destinationMarket': val(_market),
      'clearDestinationMarket': val(_market) == null && had('destinationMarket'),
    };
    setState(() => _saving = true);
    final ok = await runAction(context, () async {
      await api(context).put('api/app/lots/${lot['id']}/origin', body);
    }, success: 'Đã lưu nguồn gốc');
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
      appBar: AppBar(title: const Text('Sửa nguồn gốc lô')),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          TextFormField(
            controller: _area,
            decoration: const InputDecoration(labelText: 'Mã vùng trồng'),
            style: const TextStyle(fontSize: 20),
            validator: (v) => (v?.trim().length ?? 0) > 200 ? 'Tối đa 200 ký tự' : null,
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _packing,
            decoration: const InputDecoration(labelText: 'Mã nơi đóng gói'),
            style: const TextStyle(fontSize: 20),
            validator: (v) => (v?.trim().length ?? 0) > 200 ? 'Tối đa 200 ký tự' : null,
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _market,
            decoration: const InputDecoration(labelText: 'Thị trường đến (2 chữ cái, ví dụ DE)'),
            style: const TextStyle(fontSize: 20),
            textCapitalization: TextCapitalization.characters,
            validator: (v) {
              final t = v?.trim() ?? '';
              if (t.isEmpty) return null;
              return RegExp(r'^[A-Za-z]{2}$').hasMatch(t) ? null : 'Nhập đúng 2 chữ cái, ví dụ DE';
            },
          ),
          const SizedBox(height: 16),
          OutlinedButton.icon(
            onPressed: _pickDate,
            icon: const Icon(Icons.event),
            label: Text(_harvest == null ? 'Chọn ngày thu hoạch' : 'Thu hoạch: ${formatDate(isoDate(_harvest!))}'),
          ),
          if (_harvest != null)
            TextButton(
              onPressed: () => setState(() => _harvest = null),
              child: const Text('Xoá ngày thu hoạch', style: TextStyle(fontSize: 18)),
            ),
          const SizedBox(height: 16),
          FilledButton(onPressed: _saving ? null : _save, child: Text(_saving ? 'Đang lưu...' : 'Lưu')),
        ]),
      ),
    );
  }
}
