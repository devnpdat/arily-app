import 'dart:typed_data';

import 'package:arily_mobile/data/models.dart';
import 'package:arily_mobile/receipt/escpos_encoder.dart';
import 'package:arily_mobile/receipt/receipt_builder.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';

const _id = '3f2b8c1e-aaaa-4bbb-8ccc-1234567890ab';

ReceiptInput _input({
  WeightUnit unit = WeightUnit.kg,
  double gross = 100,
  double tare = 5,
  double? price = 20000,
  String farmer = 'Nguyễn Văn Đức',
  String? phone = '0901234123',
  String? serverNo,
  DateTime? scaleExp,
}) =>
    ReceiptInput(
      clientRequestId: _id,
      ticket: WeighingTicketData.fromInput(
        purchaseOrderId: 'po1',
        ticketNo: generateTicketNo(_id),
        unit: unit,
        grossInUnit: gross,
        tareInUnit: tare,
        weighedAt: DateTime.utc(2026, 12, 29, 17, 30), // 00:30 ngày 30 giờ VN
      ),
      unitPricePerKg: price,
      farmerName: farmer,
      farmerPhone: phone,
      productName: 'Cà phê nhân xô đặc biệt loại một',
      scaleCode: 'CAN-01',
      scaleInspectionExpiresAt: scaleExp,
      serverTicketNo: serverNo,
    );

String _text(List<ReceiptLine> l) => l.map((e) => e.text).join('\n');

void main() {
  setUpAll(() async {
    await initializeDateFormatting('vi_VN');
  });

  group('receipt builder', () {
    for (final paper in PaperWidth.values) {
      test('không dòng nào vượt bề rộng ${paper.chars}', () {
        final lines = buildReceipt(
          _input(farmer: 'Nguyễn Thị Thanh Thủy Tiên Rất Là Dài Tên', scaleExp: DateTime.utc(2025, 1, 1)),
          paper,
          now: DateTime.utc(2026, 12, 30),
        );
        for (final l in lines) {
          expect(l.text.runes.length, lessThanOrEqualTo(paper.chars), reason: l.text);
        }
      });
    }

    test('SĐT được che', () {
      expect(maskPhone('0901234123'), '090****123');
      final t = _text(buildReceipt(_input(), PaperWidth.mm58));
      expect(t, contains('090****123'));
      expect(t, isNot(contains('0901234123')));
    });

    test('chưa có số server thì in mã ngắn từ clientRequestId', () {
      final t = _text(buildReceipt(_input(), PaperWidth.mm58));
      expect(t, contains('TAM-3f2b8c1e'));
      final t2 = _text(buildReceipt(_input(serverNo: 'PC-0001'), PaperWidth.mm58));
      expect(t2, contains('PC-0001'));
      expect(t2, isNot(contains('TAM-')));
    });

    test('giờ cân theo giờ Việt Nam', () {
      expect(_text(buildReceipt(_input(), PaperWidth.mm58)), contains('30/12/2026 00:30'));
    });

    test('chưa chốt giá', () {
      final t = _text(buildReceipt(_input(price: null), PaperWidth.mm58));
      expect(t, contains('Chưa chốt giá'));
      expect(t, isNot(contains('Thành tiền')));
    });

    test('đơn giá, thành tiền làm tròn VND', () {
      // tịnh 95 kg × 20.000 = 1.900.000
      final t = _text(buildReceipt(_input(), PaperWidth.mm80));
      expect(t, contains('1.900.000 đ'));
      // 33,3 kg × 12.345 = 411.088,5 -> 411.089
      final t2 = _text(buildReceipt(_input(gross: 33.3, tare: 0, price: 12345), PaperWidth.mm80));
      expect(t2, contains('411.089 đ'));
    });

    test('đơn vị tạ kèm kg', () {
      expect(formatWeight(12.5, WeightUnit.ta), '12,5 tạ (1.250 kg)');
      final t = _text(buildReceipt(_input(unit: WeightUnit.ta, gross: 13, tare: 0.5), PaperWidth.mm80));
      expect(t, contains('12,5 tạ (1.250 kg)'));
    });

    test('đơn vị tấn', () {
      expect(formatWeight(1.2, WeightUnit.tan), '1,2 tấn (1.200 kg)');
    });

    test('cảnh báo hết hạn kiểm định', () {
      final t = _text(buildReceipt(_input(scaleExp: DateTime.utc(2026, 6, 1)), PaperWidth.mm58,
          now: DateTime.utc(2026, 12, 30)));
      expect(t, contains('hết hạn kiểm định'));
      expect(t, contains('CAN-01'));
    });

    test('có dòng ký tên', () {
      final t = _text(buildReceipt(_input(), PaperWidth.mm58));
      expect(t, contains('Thương lái'));
      expect(t, contains('Nông dân'));
    });
  });

  group('escpos', () {
    test('bắt đầu ESC @ và có lệnh cắt GS V', () {
      final bytes = EscPosEncoder.encode(buildReceipt(_input(), PaperWidth.mm58));
      expect(bytes.sublist(0, 2), [0x1B, 0x40]);
      expect(_contains(bytes, [0x1D, 0x56]), isTrue);
    });

    test('chế độ ASCII bỏ dấu: Nguyễn Văn Đức -> Nguyen Van Duc', () {
      expect(stripVietnamese('Nguyễn Văn Đức'), 'Nguyen Van Duc');
      final bytes = EscPosEncoder.encode(
        [const ReceiptLine('Nguyễn Văn Đức')],
        asciiOnly: true,
      );
      expect(String.fromCharCodes(bytes), contains('Nguyen Van Duc'));
      expect(bytes.every((b) => b < 0x80), isTrue);
    });

    test('bỏ dấu cả dạng tổ hợp NFD', () {
      expect(stripVietnamese('Nguyễn Văn D̂́'), startsWith('Nguyen Van D'));
    });

    test('chế độ UTF-8 giữ dấu', () {
      final bytes = EscPosEncoder.encode([const ReceiptLine('Đức')]);
      expect(_contains(bytes, [0xC4, 0x90]), isTrue); // Đ
    });

    test('đậm và căn giữa phát lệnh tương ứng', () {
      final bytes = EscPosEncoder.encode([const ReceiptLine('X', bold: true, center: true)]);
      expect(_contains(bytes, [0x1B, 0x45, 0x01]), isTrue);
      expect(_contains(bytes, [0x1B, 0x61, 0x01]), isTrue);
    });
  });
}

bool _contains(Uint8List hay, List<int> needle) {
  for (var i = 0; i <= hay.length - needle.length; i++) {
    var ok = true;
    for (var j = 0; j < needle.length; j++) {
      if (hay[i + j] != needle[j]) {
        ok = false;
        break;
      }
    }
    if (ok) return true;
  }
  return false;
}
