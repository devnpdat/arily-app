import '../api/api_contract.dart';
import '../auth/auth_service.dart';
import '../data/local_store.dart';
import '../data/models.dart';

/// Chặn trộn dữ liệu khi đăng nhập tài khoản / máy chủ khác trên cùng máy (W-18 finding 1).
///
/// - Outbox còn Pending của tài khoản cũ → không cho đăng nhập tài khoản khác (phiếu sẽ bị
///   đẩy lên bằng token người khác hoặc sang server khác).
/// - Không còn Pending → xoá cache tham chiếu, bản sao công nợ và mốc pull trước khi đồng bộ.
class AccountSwitchGuard {
  AccountSwitchGuard(this.store, this.auth);

  final LocalStore store;
  final AuthService auth;

  /// Gọi TRƯỚC khi gửi mật khẩu. Trả true nếu [user]/[baseUrl] khác chủ dữ liệu hiện tại
  /// (cần [clearCache] sau khi đăng nhập thành công). Ném [AuthException] nếu còn phiếu chưa gửi.
  Future<bool> check(String user, String baseUrl) async {
    final owner = auth.outboxOwner;
    if (owner == null) return false;
    if (AuthService.sameAccount(owner.user, owner.baseUrl, user, baseUrl)) return false;
    final pending = await store.countByStatus(OutboxStatus.pending);
    if (pending > 0) {
      throw AuthException(
          'Máy còn $pending phiếu chưa gửi của tài khoản ${owner.user}. Đăng nhập lại tài khoản đó để gửi trước.');
    }
    return true;
  }

  /// Xoá cache tham chiếu (nông dân, sản phẩm, đơn...), bản sao công nợ và mốc lastPullServerTime.
  /// Chỉ dùng API sẵn có của [LocalStore].
  Future<void> clearCache() async {
    final farmers = await store.listReference(ApiContract.tFarmers);
    for (final f in farmers) {
      await store.setState(ApiContract.stateDebtLedger('${f['id']}'), '');
    }
    await store.setState(ApiContract.stateDebtBalances, '');
    for (final t in ApiContract.referenceTables) {
      final rows = await store.listReference(t);
      await store.deleteReference(t, [for (final r in rows) '${r['id']}']);
    }
    // Chuỗi rỗng = chưa pull lần nào (SyncClient.pull coi rỗng như null).
    await store.setLastPullServerTime('');
  }
}
