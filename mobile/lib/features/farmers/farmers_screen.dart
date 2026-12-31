import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../api/api_contract.dart';
import '../../data/models.dart';
import '../../state/app_state.dart';
import '../../ui/rejected_actions.dart';
import '../common/common.dart';
import 'farmer_detail_screen.dart';
import 'farmer_form_screen.dart';

/// Chip trạng thái nông dân (FarmerStatus: 0 = ngừng, 1 = đang giao dịch).
Widget farmerStatusChip(Object? status) {
  final active = status != 0;
  return Chip(
    label: Text(active ? 'Đang giao dịch' : 'Ngừng', style: const TextStyle(fontSize: 16)),
    backgroundColor: active ? Colors.green.shade100 : Colors.grey.shade300,
    visualDensity: VisualDensity.compact,
  );
}

/// Danh sách nông dân: tìm theo tên/SĐT, thêm mới, bấm 1 dòng xem chi tiết.
class FarmersScreen extends StatefulWidget {
  const FarmersScreen({super.key});

  @override
  State<FarmersScreen> createState() => _FarmersScreenState();
}

class _FarmersScreenState extends State<FarmersScreen> {
  // Tăng _gen để AsyncLoader tạo lại và tải lại (AsyncLoaderState.reload của common đang lỗi setState trả Future).
  int _gen = 0;
  void _reload() => setState(() => _gen++);
  final _search = TextEditingController();
  String _query = '';

  /// Số nông dân chờ đồng bộ ở lần build trước. Giảm = vừa được server ghi nhận → tải lại danh sách server.
  int? _lastPendingCount;

  void _reloadIfPendingDropped(AppState s) {
    final count = s.pendingFarmers.length;
    final last = _lastPendingCount;
    _lastPendingCount = count;
    if (last != null && count < last) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _reload();
      });
    }
  }

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  Future<PagedResult> _load() => api(context).getPaged(
        'api/app/farmers',
        query: {'Filter': _query.isEmpty ? null : _query},
        sorting: 'FullName',
      );

  void _applySearch(String v) {
    _query = v.trim();
    _reload();
  }

  Future<void> _add() async {
    final ok = await Navigator.of(context).push<bool>(MaterialPageRoute(builder: (_) => const FarmerFormScreen()));
    if (ok == true && mounted) _reload();
  }

  /// Nông dân tạo offline chưa được server ghi nhận, lọc theo ô tìm kiếm (tên hoặc SĐT nhập tay).
  List<Map<String, dynamic>> _pending(AppState s) {
    final q = _query.toLowerCase();
    return [
      for (final i in s.farmerOutbox)
        if (i.status != OutboxStatus.synced)
          if (q.isEmpty ||
              FarmerData.fromPayload(i.payload).fullName.toLowerCase().contains(q) ||
              FarmerData.fromPayload(i.payload).phoneNumber.contains(q))
            {
              'id': i.clientRequestId,
              'fullName': FarmerData.fromPayload(i.payload).fullName,
              'phoneNumber': FarmerData.fromPayload(i.payload).phoneNumber,
              'address': FarmerData.fromPayload(i.payload).address ?? '',
              'pending': true,
              'rejected': i.status == OutboxStatus.rejected,
              'item': i,
            }
    ];
  }

  Future<void> _open(Map<String, dynamic> f) async {
    if (f['rejected'] == true) {
      await showRejectedActions(context, f['item'] as OutboxItem);
      return;
    }
    if (f['pending'] == true) {
      ScaffoldMessenger.of(context)
          .showSnackBar(const SnackBar(content: Text(ApiContract.farmerNotSyncedMessage)));
      return;
    }
    await Navigator.of(context).push<bool>(MaterialPageRoute(
        builder: (_) => FarmerDetailScreen(farmerId: '${f['id']}', name: (f['fullName'] ?? '') as String)));
    if (mounted) _reload();
  }

  @override
  Widget build(BuildContext context) {
    final state = context.watch<AppState>();
    _reloadIfPendingDropped(state);
    final pending = _pending(state);
    return Scaffold(
      appBar: AppBar(title: const Text('Nông dân')),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: _add,
        icon: const Icon(Icons.add),
        label: const Text('Thêm nông dân', style: TextStyle(fontSize: 18)),
      ),
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.all(12),
          child: TextField(
            controller: _search,
            textInputAction: TextInputAction.search,
            style: const TextStyle(fontSize: 20),
            decoration: InputDecoration(
              labelText: 'Tìm theo tên hoặc số điện thoại',
              prefixIcon: const Icon(Icons.search),
              suffixIcon: IconButton(
                tooltip: 'Xoá tìm kiếm',
                icon: const Icon(Icons.clear),
                onPressed: () {
                  _search.clear();
                  _applySearch('');
                },
              ),
            ),
            onSubmitted: _applySearch,
          ),
        ),
        Expanded(
          child: AsyncLoader<PagedResult>(
            key: ValueKey(_gen),
            load: _load,
            isEmpty: (r) => r.items.isEmpty && pending.isEmpty,
            emptyText: 'Chưa có nông dân nào',
            builder: (context, data, reload) {
              final items = [...pending, ...data.items];
              return RefreshIndicator(
              onRefresh: () async => _reload(),
              child: ListView.separated(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.only(bottom: 96),
                itemCount: items.length,
                separatorBuilder: (_, _) => const Divider(height: 1),
                itemBuilder: (context, i) {
                  final f = items[i];
                  final addr = (f['address'] ?? '') as String;
                  final rejectReason = f['rejected'] == true ? ((f['item'] as OutboxItem).error ?? '') : '';
                  return ListTile(
                    contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                    title: Text('${f['fullName'] ?? ''}',
                        style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w700)),
                    subtitle: Text([
                      '${f['phoneNumber'] ?? ''}',
                      if (addr.isNotEmpty) addr,
                      if (f['rejected'] == true && rejectReason.isNotEmpty) 'Lý do: $rejectReason',
                    ].join('\n'), style: const TextStyle(fontSize: 18)),
                    isThreeLine: addr.isNotEmpty || (f['rejected'] == true && rejectReason.isNotEmpty),
                    trailing: f['pending'] == true
                        ? Chip(
                            label: Text(f['rejected'] == true ? 'Bị từ chối' : ApiContract.pendingFarmerLabel,
                                style: const TextStyle(fontSize: 16)),
                            backgroundColor: Colors.orange.shade100,
                            visualDensity: VisualDensity.compact,
                          )
                        : farmerStatusChip(f['status']),
                    onTap: () => _open(f),
                  );
                },
              ),
            );
            },
          ),
        ),
      ]),
    );
  }
}
