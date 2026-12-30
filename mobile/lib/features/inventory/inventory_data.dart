import 'package:flutter/material.dart';

import '../common/common.dart';

/// Tải danh sách rồi lập bảng tra theo id (lô, sản phẩm...). Tối đa [take] dòng.
Future<Map<String, Map<String, dynamic>>> loadById(RestClient c, String path, {int take = 200}) async {
  final r = await c.getPaged(path, take: take);
  return {for (final e in r.items) '${e['id']}': e};
}

String shortId(Object? id) {
  final s = '$id';
  return s.length > 8 ? s.substring(0, 8) : s;
}

/// Nhãn hiển thị của lô: mã lô, nếu chưa tải được thì 8 ký tự đầu của id.
String lotLabel(Map<String, Map<String, dynamic>> lots, Object? lotId) =>
    (lots['$lotId']?['lotCode'] as String?) ?? shortId(lotId);

String productLabel(Map<String, Map<String, dynamic>> products, Object? productId) =>
    (products['$productId']?['name'] as String?) ?? 'Sản phẩm ${shortId(productId)}';

/// Chip trạng thái màu + nhãn tiếng Việt.
Widget statusChip(String label, Color color) => Chip(
      label: Text(label, style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700, color: Colors.white)),
      backgroundColor: color,
      visualDensity: VisualDensity.compact,
      side: BorderSide.none,
    );

/// LotStatus (số): 1 Trong kho, 2 Bán một phần, 3 Đã bán hết, 4 Hư hỏng, 5 Trả lại.
Widget lotStatusChip(Object? status) => switch (asNum(status)?.toInt()) {
      1 => statusChip('Trong kho', Colors.green.shade700),
      2 => statusChip('Đã bán một phần', Colors.orange.shade800),
      3 => statusChip('Đã bán hết', Colors.grey.shade700),
      4 => statusChip('Hư hỏng', Colors.red.shade700),
      5 => statusChip('Trả lại', Colors.brown.shade600),
      _ => statusChip('Không rõ', Colors.grey),
    };

/// CommonStatus (số): 1 Active, 0 Inactive.
bool isActive(Object? status) => asNum(status)?.toInt() != 0;

const lossReasons = <String, String>{
  'DRYING': 'Hao do phơi, sấy',
  'MOISTURE': 'Giảm độ ẩm',
  'SPILL': 'Rơi vãi, đổ vỡ',
  'DAMAGED': 'Hư hỏng, mốc',
  'OTHER': 'Lý do khác',
};

String lossReasonLabel(Object? code) => code == null ? '' : (lossReasons['$code'] ?? '$code');
