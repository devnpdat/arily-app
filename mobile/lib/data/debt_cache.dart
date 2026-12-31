import 'dart:convert';

import '../api/api_contract.dart';
import 'local_store.dart';

/// Số dư công nợ lấy từ server lần gần nhất. App chỉ hiển thị, không tự cộng trừ.
class DebtBalancesSnapshot {
  const DebtBalancesSnapshot({required this.items, required this.total, required this.updatedAt});
  final List<Map<String, dynamic>> items;
  final num total;
  final DateTime updatedAt; // UTC
}

/// Sổ nợ (≤ 50 dòng mới nhất) của một nông dân lấy từ server lần gần nhất.
class DebtLedgerSnapshot {
  const DebtLedgerSnapshot({required this.rows, required this.updatedAt});
  final List<Map<String, dynamic>> rows;
  final DateTime updatedAt; // UTC
}

/// Bản sao công nợ để xem khi mất mạng. Lưu JSON trong sync_state của [LocalStore].
class DebtCache {
  DebtCache(this._store);
  final LocalStore _store;

  Future<void> saveBalances(List<Map<String, dynamic>> items, num total, {DateTime? now}) async {
    await _store.setState(
      ApiContract.stateDebtBalances,
      jsonEncode({
        'updatedAt': (now ?? DateTime.now()).toUtc().toIso8601String(),
        'total': total,
        'items': items,
      }),
    );
  }

  Future<DebtBalancesSnapshot?> loadBalances() async {
    final j = await _read(ApiContract.stateDebtBalances);
    if (j == null) return null;
    final at = DateTime.tryParse('${j['updatedAt']}');
    if (at == null) return null;
    return DebtBalancesSnapshot(
      items: _maps(j['items']),
      total: (j['total'] as num?) ?? 0,
      updatedAt: at.toUtc(),
    );
  }

  /// [rows] mới nhất đứng đầu (đúng thứ tự server trả); chỉ giữ [ApiContract.debtLedgerKeep] dòng.
  Future<void> saveLedger(String farmerId, List<Map<String, dynamic>> rows, {DateTime? now}) async {
    await _store.setState(
      ApiContract.stateDebtLedger(farmerId),
      jsonEncode({
        'updatedAt': (now ?? DateTime.now()).toUtc().toIso8601String(),
        'rows': rows.take(ApiContract.debtLedgerKeep).toList(),
      }),
    );
  }

  Future<DebtLedgerSnapshot?> loadLedger(String farmerId) async {
    final j = await _read(ApiContract.stateDebtLedger(farmerId));
    if (j == null) return null;
    final at = DateTime.tryParse('${j['updatedAt']}');
    if (at == null) return null;
    return DebtLedgerSnapshot(rows: _maps(j['rows']), updatedAt: at.toUtc());
  }

  Future<Map<String, dynamic>?> _read(String key) async {
    final s = await _store.getState(key);
    if (s == null || s.isEmpty) return null;
    try {
      final j = jsonDecode(s);
      return j is Map<String, dynamic> ? j : null;
    } on FormatException {
      return null;
    }
  }

  List<Map<String, dynamic>> _maps(Object? v) =>
      (v is List ? v : const []).whereType<Map<String, dynamic>>().toList();
}
