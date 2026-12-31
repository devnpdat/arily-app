import 'dart:convert';

import 'package:path/path.dart' as p;
import 'package:sqflite/sqflite.dart';

import '../api/api_contract.dart';
import 'local_store.dart';
import 'models.dart';

/// Cài đặt [LocalStore] bằng sqflite.
class SqliteLocalStore implements LocalStore {
  SqliteLocalStore._(this._db);
  final Database _db;

  static const _dbName = 'arily_mobile.db';
  static const _version = 2;

  static Future<SqliteLocalStore> open({String? path}) async {
    final full = path ?? p.join(await getDatabasesPath(), _dbName);
    final db = await openDatabase(full, version: _version, onCreate: _onCreate, onUpgrade: _onUpgrade);
    return SqliteLocalStore._(db);
  }

  /// v1 -> v2: hợp đồng thật đổi tên trường và thêm purchaseOrders.
  /// Xoá cache tham chiếu + mốc pull để kéo lại từ đầu; outbox giữ nguyên.
  static Future<void> _onUpgrade(Database db, int oldVersion, int newVersion) async {
    if (oldVersion < 2) {
      for (final t in ApiContract.referenceTables) {
        await db.execute('CREATE TABLE IF NOT EXISTS $t (id TEXT PRIMARY KEY, json TEXT NOT NULL)');
        await db.delete(t);
      }
      await db.delete('sync_state');
    }
  }

  static Future<void> _onCreate(Database db, int version) async {
    await db.execute('''
      CREATE TABLE outbox (
        clientRequestId TEXT PRIMARY KEY,
        type TEXT NOT NULL,
        payloadJson TEXT NOT NULL,
        createdAt TEXT NOT NULL,
        status TEXT NOT NULL,
        serverId TEXT,
        error TEXT
      )''');
    await db.execute('CREATE INDEX ix_outbox_status ON outbox(status, createdAt)');
    for (final t in ApiContract.referenceTables) {
      await db.execute('CREATE TABLE $t (id TEXT PRIMARY KEY, json TEXT NOT NULL)');
    }
    await db.execute('CREATE TABLE sync_state (key TEXT PRIMARY KEY, value TEXT)');
  }

  Future<void> close() => _db.close();

  void _checkTable(String t) {
    if (!ApiContract.referenceTables.contains(t)) {
      throw ArgumentError('Bảng không hợp lệ: $t');
    }
  }

  // ---- Outbox ----

  @override
  Future<bool> insertOutbox(OutboxItem item) async {
    final id = await _db.insert('outbox', item.toRow(), conflictAlgorithm: ConflictAlgorithm.ignore);
    return id != 0;
  }

  @override
  Future<OutboxItem?> getOutbox(String id) async {
    final rows = await _db.query('outbox', where: 'clientRequestId = ?', whereArgs: [id], limit: 1);
    return rows.isEmpty ? null : OutboxItem.fromRow(rows.first);
  }

  @override
  Future<List<OutboxItem>> listOutbox() async =>
      (await _db.query('outbox', orderBy: 'createdAt DESC')).map(OutboxItem.fromRow).toList();

  @override
  Future<List<OutboxItem>> pendingOutbox({int limit = 200}) async => (await _db.query(
        'outbox',
        where: 'status = ?',
        whereArgs: [OutboxStatus.pending.wire],
        orderBy: 'createdAt ASC',
        limit: limit,
      ))
          .map(OutboxItem.fromRow)
          .toList();

  @override
  Future<int> countByStatus(OutboxStatus status) async {
    final r = await _db.rawQuery('SELECT COUNT(*) AS c FROM outbox WHERE status = ?', [status.wire]);
    return (r.first['c'] as int?) ?? 0;
  }

  @override
  Future<void> markSynced(String id, String? serverId) => _db.update(
        'outbox',
        {'status': OutboxStatus.synced.wire, 'serverId': serverId, 'error': null},
        where: 'clientRequestId = ?',
        whereArgs: [id],
      );

  @override
  Future<void> markRejected(String id, String error) => _db.update(
        'outbox',
        {'status': OutboxStatus.rejected.wire, 'error': error},
        where: 'clientRequestId = ?',
        whereArgs: [id],
      );

  @override
  Future<bool> resendRejected(String id) async =>
      await _db.update(
        'outbox',
        {'status': OutboxStatus.pending.wire, 'error': null},
        where: 'clientRequestId = ? AND status = ?',
        whereArgs: [id, OutboxStatus.rejected.wire],
      ) >
      0;

  @override
  Future<bool> deleteRejected(String id) async =>
      await _db.delete(
        'outbox',
        where: 'clientRequestId = ? AND status = ?',
        whereArgs: [id, OutboxStatus.rejected.wire],
      ) >
      0;

  // ---- Cache tham chiếu ----

  @override
  Future<void> upsertReference(String table, List<Map<String, dynamic>> rows) async {
    _checkTable(table);
    if (rows.isEmpty) return;
    final batch = _db.batch();
    for (final r in rows) {
      batch.insert(table, {'id': '${r['id']}', 'json': jsonEncode(r)},
          conflictAlgorithm: ConflictAlgorithm.replace);
    }
    await batch.commit(noResult: true);
  }

  @override
  Future<void> deleteReference(String table, List<String> ids) async {
    _checkTable(table);
    if (ids.isEmpty) return;
    final batch = _db.batch();
    for (final id in ids) {
      batch.delete(table, where: 'id = ?', whereArgs: [id]);
    }
    await batch.commit(noResult: true);
  }

  @override
  Future<List<Map<String, dynamic>>> listReference(String table) async {
    _checkTable(table);
    final rows = await _db.query(table);
    return rows.map((r) => jsonDecode(r['json'] as String) as Map<String, dynamic>).toList();
  }

  // ---- sync_state ----

  static const _kLastPull = 'lastPullServerTime';

  @override
  Future<String?> getLastPullServerTime() async {
    final rows = await _db.query('sync_state', where: 'key = ?', whereArgs: [_kLastPull], limit: 1);
    return rows.isEmpty ? null : rows.first['value'] as String?;
  }

  @override
  Future<void> setLastPullServerTime(String value) => setState(_kLastPull, value);

  @override
  Future<String?> getState(String key) async {
    final rows = await _db.query('sync_state', where: 'key = ?', whereArgs: [key], limit: 1);
    return rows.isEmpty ? null : rows.first['value'] as String?;
  }

  @override
  Future<void> setState(String key, String value) => _db
      .insert('sync_state', {'key': key, 'value': value}, conflictAlgorithm: ConflictAlgorithm.replace);
}
