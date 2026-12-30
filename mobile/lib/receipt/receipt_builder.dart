import 'package:intl/intl.dart';

import '../data/models.dart';

enum PaperWidth {
  mm58(32, 58),
  mm80(48, 80);

  const PaperWidth(this.chars, this.mm);
  final int chars;
  final int mm;
}

class ReceiptLine {
  const ReceiptLine(this.text, {this.bold = false, this.center = false});
  final String text;
  final bool bold;
  final bool center;
}

class ReceiptInput {
  const ReceiptInput({
    required this.clientRequestId,
    required this.ticket,
    required this.farmerName,
    this.farmerPhone,
    required this.productName,
    this.unitPricePerKg,
    this.scaleCode,
    this.scaleInspectionExpiresAt,
    this.serverTicketNo,
    this.shopName,
    this.syncedLabel,
  });

  final String clientRequestId;
  final WeighingTicketData ticket;
  final String farmerName;
  final String? farmerPhone;
  final String productName;
  final double? unitPricePerKg; // từ đơn mua; null = chưa chốt giá
  final String? scaleCode;
  final DateTime? scaleInspectionExpiresAt;
  final String? serverTicketNo; // null = chưa đồng bộ
  final String? shopName;
  final String? syncedLabel;
}

/// "090****123": giữ 3 số đầu và 3 số cuối.
String maskPhone(String? phone) {
  final digits = (phone ?? '').replaceAll(RegExp(r'[^0-9+]'), '');
  if (digits.length < 7) return digits.isEmpty ? '' : '*' * digits.length;
  return '${digits.substring(0, 3)}${'*' * (digits.length - 6)}${digits.substring(digits.length - 3)}';
}

/// Số phiếu tạm "TAM-" + 8 hex (xem [generateTicketNo]).
String tempTicketNo(String clientRequestId) => generateTicketNo(clientRequestId);

final NumberFormat _numFmt = NumberFormat('#,##0.###', 'vi_VN');
final NumberFormat _vndFmt = NumberFormat('#,##0', 'vi_VN');

String formatNumber(double v) => _numFmt.format(v);
/// Làm tròn nửa lên; cộng sai số nhỏ để 411088.49999999994 (lỗi số thực) vẫn thành 411.089.
String formatVnd(num v) => '${_vndFmt.format((v + 1e-6).round())} đ';

/// "12,5 tạ (1.250 kg)"; đơn vị kg thì chỉ "1.250 kg".
String formatWeight(double valueInUnit, WeightUnit unit) {
  final kg = valueInUnit * unit.kgFactor;
  if (unit == WeightUnit.kg) return '${formatNumber(kg)} kg';
  return '${formatNumber(valueInUnit)} ${unit.label} (${formatNumber(kg)} kg)';
}

/// Giờ Việt Nam (UTC+7) dạng dd/MM/yyyy HH:mm.
String formatVnTime(DateTime utc) {
  final t = utc.toUtc().add(const Duration(hours: 7));
  String two(int n) => n.toString().padLeft(2, '0');
  return '${two(t.day)}/${two(t.month)}/${t.year} ${two(t.hour)}:${two(t.minute)}';
}

String formatVnDate(DateTime d) {
  String two(int n) => n.toString().padLeft(2, '0');
  return '${two(d.day)}/${two(d.month)}/${d.year}';
}

/// Dựng phiếu hoàn toàn trên máy, không cần mạng.
List<ReceiptLine> buildReceipt(ReceiptInput r, PaperWidth paper, {DateTime? now}) {
  final w = paper.chars;
  final lines = <ReceiptLine>[];
  final t = r.ticket;
  final today = (now ?? DateTime.now()).toUtc();

  void add(String s, {bool bold = false, bool center = false}) {
    for (final part in wrapText(s, w)) {
      lines.add(ReceiptLine(part, bold: bold, center: center));
    }
  }

  void kv(String label, String value, {bool bold = false}) {
    final one = '$label $value';
    if (one.runes.length <= w) {
      final pad = w - label.runes.length - value.runes.length;
      lines.add(ReceiptLine('$label${' ' * pad}$value', bold: bold));
    } else {
      add(label, bold: bold);
      for (final part in wrapText(value, w - 2)) {
        lines.add(ReceiptLine('  $part', bold: bold));
      }
    }
  }

  void rule() => lines.add(ReceiptLine('-' * w));

  if ((r.shopName ?? '').isNotEmpty) add(r.shopName!, bold: true, center: true);
  add('PHIẾU CÂN NÔNG SẢN', bold: true, center: true);
  rule();
  kv('Số phiếu:', r.serverTicketNo ?? t.ticketNo);
  if (r.serverTicketNo == null) add('(Số tạm, chưa đồng bộ)', center: true);
  kv('Giờ cân:', formatVnTime(t.weighedAt));
  rule();
  kv('Nông dân:', r.farmerName);
  // Server đã che sẵn SĐT; chuỗi đã có '*' thì giữ nguyên, ngược lại tự che.
  final rawPhone = r.farmerPhone ?? '';
  final phone = rawPhone.contains('*') ? rawPhone : maskPhone(rawPhone);
  if (phone.isNotEmpty) kv('SĐT:', phone);
  kv('Sản phẩm:', r.productName);
  rule();
  kv('Cân tổng:', formatWeight(t.grossInUnit, t.unit));
  kv('Bì:', formatWeight(t.tareInUnit, t.unit));
  kv('Cân tịnh:', formatWeight(t.netInUnit, t.unit), bold: true);
  rule();
  final price = r.unitPricePerKg;
  if (price == null || price <= 0) {
    add('Chưa chốt giá', bold: true, center: true);
  } else {
    kv('Đơn giá:', '${formatVnd(price)}/kg');
    kv('Thành tiền:', formatVnd(t.netKg * price), bold: true);
  }
  rule();
  if ((r.scaleCode ?? '').isNotEmpty) {
    kv('Cân số:', r.scaleCode!);
    final exp = r.scaleInspectionExpiresAt; // ngày hết hạn (UTC 00:00)
    if (exp != null) {
      if (exp.toUtc().isBefore(today)) {
        add('CẢNH BÁO: cân hết hạn kiểm định', bold: true);
        add('(hết hạn ${formatVnDate(exp)})', bold: true);
      } else if (exp.toUtc().difference(today).inDays <= 30) {
        add('Lưu ý: cân sắp hết hạn kiểm định (${formatVnDate(exp)})');
      } else {
        kv('Hạn kiểm định:', formatVnDate(exp));
      }
    }
  }
  lines.add(const ReceiptLine(''));
  final half = (w - 2) ~/ 2;
  String col(String s) => s.padRight(half).substring(0, half);
  lines.add(ReceiptLine('${col('Thương lái')}  ${col('Nông dân')}'));
  lines.add(const ReceiptLine('(Ký, ghi rõ họ tên)'));
  lines.add(const ReceiptLine(''));
  lines.add(const ReceiptLine(''));
  lines.add(const ReceiptLine(''));
  return lines;
}

/// Ngắt dòng theo từ, ngắt cứng nếu một từ dài hơn [width]. Đếm theo ký tự (rune).
List<String> wrapText(String text, int width) {
  if (text.runes.length <= width) return [text];
  final out = <String>[];
  var cur = '';
  for (final word in text.split(' ')) {
    var wd = word;
    while (wd.runes.length > width) {
      if (cur.isNotEmpty) {
        out.add(cur);
        cur = '';
      }
      final rs = wd.runes.toList();
      out.add(String.fromCharCodes(rs.take(width)));
      wd = String.fromCharCodes(rs.skip(width));
    }
    final candidate = cur.isEmpty ? wd : '$cur $wd';
    if (candidate.runes.length <= width) {
      cur = candidate;
    } else {
      out.add(cur);
      cur = wd;
    }
  }
  if (cur.isNotEmpty) out.add(cur);
  return out;
}
