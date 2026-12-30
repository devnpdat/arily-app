import 'dart:typed_data';

import 'package:arily_mobile/receipt/receipt_printer.dart';
import 'package:arily_mobile/ui/printer_select_screen.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

class _Gateway implements BluetoothGateway {
  bool enabled = true;
  bool throwOnWrite = false;
  List<PairedPrinter> devices = const [
    PairedPrinter(name: 'Xprinter XP-58', mac: 'AA:BB:CC:DD:EE:01'),
    PairedPrinter(name: 'Gprinter GP-58', mac: 'AA:BB:CC:DD:EE:02'),
  ];
  bool connected = false;

  @override
  Future<bool> ensurePermission() async => true;
  @override
  Future<bool> isEnabled() async => enabled;
  @override
  Future<List<PairedPrinter>> pairedDevices() async => devices;
  @override
  Future<bool> isConnected() async => connected;
  @override
  Future<bool> connect(String mac) async => connected = true;
  @override
  Future<bool> write(List<int> bytes) async {
    if (throwOnWrite) throw Exception('mất kết nối');
    return true;
  }

  @override
  Future<void> disconnect() async => connected = false;
}

Widget _screen(BluetoothThermalReceiptPrinter p, {bool ios = false}) =>
    MaterialApp(home: PrinterSelectScreen(printer: p, isIOS: ios));

void main() {
  late _Gateway gw;
  late InMemoryPrinterSelectionStore sel;
  late BluetoothThermalReceiptPrinter printer;

  setUp(() {
    gw = _Gateway();
    sel = InMemoryPrinterSelectionStore();
    printer = BluetoothThermalReceiptPrinter(gateway: gw, selection: sel);
  });

  testWidgets('hiện danh sách máy đã ghép đôi và lưu máy được chọn', (t) async {
    await t.pumpWidget(MaterialApp(
      home: Builder(
        builder: (c) => TextButton(
          onPressed: () => Navigator.of(c).push(MaterialPageRoute<void>(
            builder: (_) => PrinterSelectScreen(printer: printer, isIOS: false),
          )),
          child: const Text('mở'),
        ),
      ),
    ));
    await t.tap(find.text('mở'));
    await t.pumpAndSettle();
    expect(find.text('Xprinter XP-58'), findsOneWidget);
    expect(find.text('Gprinter GP-58'), findsOneWidget);
    expect(find.textContaining('iPhone chỉ in được'), findsNothing);

    await t.tap(find.text('Gprinter GP-58'));
    await t.pumpAndSettle();
    expect(sel.selectedMac, 'AA:BB:CC:DD:EE:02');
  });

  testWidgets('Bluetooth tắt: báo tiếng Việt, bấm Thử lại sau khi bật thì có danh sách', (t) async {
    gw.enabled = false;
    await t.pumpWidget(_screen(printer));
    await t.pumpAndSettle();
    expect(find.textContaining('Bluetooth đang tắt'), findsOneWidget);

    gw.enabled = true;
    await t.tap(find.text('Thử lại'));
    await t.pumpAndSettle();
    expect(find.text('Xprinter XP-58'), findsOneWidget);
  });

  testWidgets('chưa ghép đôi máy nào: hướng dẫn ghép đôi', (t) async {
    gw.devices = const [];
    await t.pumpWidget(_screen(printer));
    await t.pumpAndSettle();
    expect(find.textContaining('Chưa có máy in nào được ghép đôi'), findsOneWidget);
  });

  testWidgets('iOS: hiện ghi chú chỉ in được BLE', (t) async {
    await t.pumpWidget(_screen(printer, ios: true));
    await t.pumpAndSettle();
    expect(find.textContaining('iPhone chỉ in được máy in Bluetooth BLE'), findsOneWidget);
  });

  test('mất kết nối giữa chừng khi in (gateway ném lỗi) → PrinterException tiếng Việt, in lại được sau khi nối lại', () async {
    await sel.save(mac: 'AA:BB:CC:DD:EE:01', name: 'Xprinter XP-58');
    gw.throwOnWrite = true;
    await expectLater(
      printer.printBytes(Uint8List(1)),
      throwsA(isA<PrinterException>().having((e) => e.message, 'message', contains('Lỗi khi in qua Bluetooth'))),
    );
    gw.throwOnWrite = false;
    await printer.printBytes(Uint8List(1)); // thử lại thành công
  });
}
