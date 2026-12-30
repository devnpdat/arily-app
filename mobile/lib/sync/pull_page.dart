import '../api/api_contract.dart';

class Tombstone {
  const Tombstone(this.table, this.id);
  final String table;
  final String id;
}

/// Một trang response của GET api/app/sync/pull.
class PullPage {
  PullPage({
    this.serverTime,
    this.nextSince,
    this.hasMore = false,
    required this.rows,
    required this.deleted,
    required this.restrictedTypes,
    this.nonCashThresholdVnd,
  });

  /// Ngưỡng cảnh báo tiền mặt (VND) server trả; null nếu server cũ không trả. ≤ 0 = tắt.
  final int? nonCashThresholdVnd;

  final String? serverTime;
  final String? nextSince;
  final bool hasMore;

  /// Theo tên bảng cache: farmers, products, units, prices, scales, purchaseOrders.
  final Map<String, List<Map<String, dynamic>>> rows;
  final List<Tombstone> deleted;
  final List<String> restrictedTypes;

  factory PullPage.fromJson(Map<String, dynamic> j) {
    final rows = <String, List<Map<String, dynamic>>>{
      for (final t in ApiContract.referenceTables)
        t: (j[t] as List<dynamic>? ?? const []).whereType<Map<String, dynamic>>().toList(),
    };
    final deleted = <Tombstone>[];
    for (final d in (j[ApiContract.pullDeletedKey] as List<dynamic>? ?? const [])) {
      if (d is! Map<String, dynamic>) continue;
      final table = ApiContract.tableForTombstoneType(d[ApiContract.deletedTypeKey]?.toString());
      final id = d[ApiContract.deletedIdKey]?.toString();
      if (table == null || id == null) continue;
      deleted.add(Tombstone(table, id));
    }
    return PullPage(
      serverTime: j[ApiContract.pullServerTimeKey]?.toString(),
      nextSince: j[ApiContract.pullNextSinceKey]?.toString(),
      hasMore: j[ApiContract.pullHasMoreKey] == true,
      nonCashThresholdVnd: (j[ApiContract.pullNonCashThresholdKey] as num?)?.toInt(),
      rows: rows,
      deleted: deleted,
      restrictedTypes: (j[ApiContract.pullRestrictedTypesKey] as List<dynamic>? ?? const [])
          .map((e) => e.toString())
          .toList(),
    );
  }
}
