import 'dart:typed_data';

import 'package:arily_mobile/receipt/receipt_printer.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  test('FakeReceiptPrinter ghi bytes ra bộ nhớ', () async {
    final p = FakeReceiptPrinter();
    await p.printBytes(Uint8List.fromList([1, 2, 3]));
    expect(p.jobs, hasLength(1));
    expect(p.jobs.first, [1, 2, 3]);
  });

  test('UnsupportedBluetoothPrinter báo chưa cài plugin', () async {
    expect(
      () => UnsupportedBluetoothPrinter().printBytes(Uint8List(0)),
      throwsA(isA<PrinterException>().having((e) => e.message, 'message', 'Chưa cài plugin Bluetooth')),
    );
  });
}
