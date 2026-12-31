import 'models.dart';

/// Kho dữ liệu cục bộ: outbox + cache tham chiếu + trạng thái đồng bộ.
/// Bản thật: SqliteLocalStore (sqflite). Bản test: InMemoryLocalStore.
abstract class LocalStore {
  // ---- Outbox ----

  /// Thêm bản ghi. Trả false (không ghi đè) nếu clientRequestId đã tồn tại.
  Future<bool> insertOutbox(OutboxItem item);
  Future<OutboxItem?> getOutbox(String clientRequestId);
  Future<List<OutboxItem>> listOutbox(); // mới nhất trước
  Future<List<OutboxItem>> pendingOutbox({int limit = 200}); // cũ nhất trước
  Future<int> countByStatus(OutboxStatus status);
  Future<void> markSynced(String clientRequestId, String? serverId);
  Future<void> markRejected(String clientRequestId, String error);

  /// Bản ghi Rejected → Pending (xoá lỗi) để gửi lại. Trả false nếu không có hoặc không ở Rejected.
  Future<bool> resendRejected(String clientRequestId);

  /// Xoá bản ghi Rejected khỏi outbox. Trả false nếu không có hoặc không ở Rejected (Pending/Synced không xoá).
  Future<bool> deleteRejected(String clientRequestId);

  // ---- Cache tham chiếu (bảng: farmers, products, units, prices, scales) ----
  Future<void> upsertReference(String table, List<Map<String, dynamic>> rows);
  Future<void> deleteReference(String table, List<String> ids);
  Future<List<Map<String, dynamic>>> listReference(String table);

  // ---- sync_state ----
  Future<String?> getLastPullServerTime();
  Future<void> setLastPullServerTime(String value);

  /// Cặp khoá/giá trị chung trong sync_state (ngưỡng tiền mặt, cờ cảnh báo từng tạm ứng).
  Future<String?> getState(String key);
  Future<void> setState(String key, String value);
}
