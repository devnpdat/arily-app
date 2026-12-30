import 'sync_client.dart';

class SyncReport {
  SyncReport({required this.push, required this.pull});
  final PushOutcome push;
  final PullOutcome? pull;

  bool get ok => push.ok && (pull?.ok ?? true);
  bool get needsLogin =>
      push.failure == SyncFailure.auth || pull?.failure == SyncFailure.auth;
  bool get shouldRetry {
    bool retry(SyncFailure f) => f == SyncFailure.network || f == SyncFailure.server;
    return retry(push.failure) || (pull != null && retry(pull!.failure));
  }

  String? get message => push.message ?? pull?.message;
}

/// Chạy push rồi pull, không cho chạy chồng, tính thời gian chờ lùi dần khi lỗi.
class SyncRunner {
  SyncRunner(this.client, {this.refreshToken});
  final SyncClient client;

  /// Gọi khi server trả 401: đổi refresh_token lấy access token mới. true = chạy lại 1 lần.
  final Future<bool> Function()? refreshToken;

  bool _running = false;
  int consecutiveFailures = 0;

  bool get isRunning => _running;

  /// 30s, 60s, 120s ... tối đa 10 phút.
  static Duration backoff(int failures) {
    if (failures <= 0) return Duration.zero;
    final secs = 30 * (1 << (failures - 1).clamp(0, 10));
    return Duration(seconds: secs > 600 ? 600 : secs);
  }

  Duration get nextDelay => backoff(consecutiveFailures);

  /// Trả null nếu đang có lượt đồng bộ khác chạy.
  Future<SyncReport?> run() async {
    if (_running) return null;
    _running = true;
    try {
      var push = await client.push();
      if (push.failure == SyncFailure.auth && refreshToken != null && await refreshToken!()) {
        push = await client.push();
      }
      // Push lỗi mạng thì pull cũng sẽ lỗi: bỏ qua để đỡ chờ timeout.
      var pull = push.failure == SyncFailure.none || push.failure == SyncFailure.server
          ? await client.pull()
          : null;
      if (pull != null && pull.failure == SyncFailure.auth && refreshToken != null && await refreshToken!()) {
        pull = await client.pull();
      }
      final report = SyncReport(push: push, pull: pull);
      consecutiveFailures = report.shouldRetry ? consecutiveFailures + 1 : 0;
      return report;
    } finally {
      _running = false;
    }
  }
}
