import 'dart:convert';
import 'dart:typed_data';

import 'receipt_builder.dart';

const _fromChars =
    'àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ'
    'ÀÁẠẢÃÂẦẤẬẨẪĂẰẮẶẲẴÈÉẸẺẼÊỀẾỆỂỄÌÍỊỈĨÒÓỌỎÕÔỒỐỘỔỖƠỜỚỢỞỠÙÚỤỦŨƯỪỨỰỬỮỲÝỴỶỸĐ';
const _toChars =
    'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd'
    'AAAAAAAAAAAAAAAAAEEEEEEEEEEEIIIIIOOOOOOOOOOOOOOOOOUUUUUUUUUUUYYYYYD';

/// Bỏ dấu tiếng Việt (đ→d) cho máy in chỉ có ASCII. Chuẩn hoá dấu tổ hợp (NFD) cũng được xử lý.
String stripVietnamese(String s) {
  // Gỡ dấu tổ hợp rời (U+0300..U+036F) nếu chuỗi ở dạng NFD.
  final noCombining = s.replaceAll(RegExp('[̀-ͯ]'), '');
  final sb = StringBuffer();
  for (final rune in noCombining.runes) {
    final ch = String.fromCharCode(rune);
    final i = _fromChars.indexOf(ch);
    sb.write(i >= 0 ? _toChars[i] : ch);
  }
  return sb.toString();
}

class EscPosEncoder {
  static const int esc = 0x1B;
  static const int gs = 0x1D;

  /// [asciiOnly] true: bỏ dấu, mọi ký tự ngoài ASCII in ra '?'.
  /// false: gửi UTF-8.
  /// TODO: nhiều máy in nhiệt cần chọn code page (WPC1258/TCVN3) bằng `ESC t n` trước khi in có dấu;
  /// chỉnh khi thử với máy in thật.
  static Uint8List encode(List<ReceiptLine> lines, {bool asciiOnly = false, int feedBeforeCut = 3}) {
    final b = BytesBuilder();
    b.add([esc, 0x40]); // ESC @ : khởi tạo máy in
    for (final line in lines) {
      b.add([esc, 0x61, line.center ? 1 : 0]); // ESC a n : căn lề
      b.add([esc, 0x45, line.bold ? 1 : 0]); // ESC E n : đậm
      var text = line.text;
      if (asciiOnly) {
        text = stripVietnamese(text).replaceAll(RegExp(r'[^\x20-\x7E]'), '?');
        b.add(ascii.encode(text));
      } else {
        b.add(utf8.encode(text));
      }
      b.add([0x0A]);
    }
    b.add([esc, 0x45, 0]);
    b.add([esc, 0x61, 0]);
    b.add([esc, 0x64, feedBeforeCut]); // ESC d n : đẩy giấy
    b.add([gs, 0x56, 0x42, 0x00]); // GS V B 0 : cắt giấy (đẩy giấy rồi cắt)
    return b.toBytes();
  }
}
