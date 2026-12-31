import 'local_store.dart';
import 'models.dart';

/// Bản in-memory của [LocalStore], dùng cho test (sqflite_common_ffi không có trong pub cache).
class InMemoryLocalStore implements LocalStore {
  final Map<String, OutboxItem> _outbox = {};
  final Map<String, Map<String, Map<String, dynamic>>> _ref = {};
  String? _lastPull;

  @override
  Future<bool> insertOutbox(OutboxItem item) async {
    if (_outbox.containsKey(item.clientRequestId)) return false;
    _outbox[item.clientRequestId] = item;
    return true;
  }

  @override
  Future<OutboxItem?> getOutbox(String id) async => _outbox[id];

  @override
  Future<List<OutboxItem>> listOutbox() async {
    final l = _outbox.values.toList()..sort((a, b) => b.createdAt.compareTo(a.createdAt));
    return l;
  }

  @override
  Future<List<OutboxItem>> pendingOutbox({int limit = 200}) async {
    final l = _outbox.values.where((e) => e.status == OutboxStatus.pending).toList()
      ..sort((a, b) => a.createdAt.compareTo(b.createdAt));
    return l.take(limit).toList();
  }

  @override
  Future<int> countByStatus(OutboxStatus status) async =>
      _outbox.values.where((e) => e.status == status).length;

  @override
  Future<void> markSynced(String id, String? serverId) async {
    final cur = _outbox[id];
    if (cur == null) return;
    _outbox[id] = cur.copyWith(status: OutboxStatus.synced, serverId: serverId, clearError: true);
  }

  @override
  Future<void> markRejected(String id, String error) async {
    final cur = _outbox[id];
    if (cur == null) return;
    _outbox[id] = cur.copyWith(status: OutboxStatus.rejected, error: error);
  }

  @override
  Future<bool> resendRejected(String id) async {
    final cur = _outbox[id];
    if (cur == null || cur.status != OutboxStatus.rejected) return false;
    _outbox[id] = cur.copyWith(status: OutboxStatus.pending, clearError: true);
    return true;
  }

  @override
  Future<bool> deleteRejected(String id) async {
    final cur = _outbox[id];
    if (cur == null || cur.status != OutboxStatus.rejected) return false;
    _outbox.remove(id);
    return true;
  }

  @override
  Future<void> upsertReference(String table, List<Map<String, dynamic>> rows) async {
    final t = _ref.putIfAbsent(table, () => {});
    for (final r in rows) {
      t['${r['id']}'] = Map<String, dynamic>.from(r);
    }
  }

  @override
  Future<void> deleteReference(String table, List<String> ids) async {
    final t = _ref[table];
    if (t == null) return;
    for (final id in ids) {
      t.remove(id);
    }
  }

  @override
  Future<List<Map<String, dynamic>>> listReference(String table) async =>
      (_ref[table]?.values ?? const <Map<String, dynamic>>[]).toList();

  @override
  Future<String?> getLastPullServerTime() async => _lastPull;

  @override
  Future<void> setLastPullServerTime(String value) async => _lastPull = value;

  final Map<String, String> _state = {};

  @override
  Future<String?> getState(String key) async => _state[key];

  @override
  Future<void> setState(String key, String value) async => _state[key] = value;
}
