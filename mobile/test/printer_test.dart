import 'dart:typed_data';

import 'package:arily_mobile/receipt/receipt_printer.dart';
import 'package:flutter_test/flutter_test.dart';

class FakeGateway implements BluetoothGateway {
  bool permission = true;
  bool enabled = true;
  bool connected = false;
  bool connectOk = true;
  List<bool> writeResults = [true];
  List<PairedPrinter> devices = const [PairedPrinter(name: 'MHT-P58', mac: 'AA:BB:CC:DD:EE:FF')];
  final List<String> connectCalls = [];
  final List<List<int>> written = [];
  int disconnects = 0;
  int _w = 0;

  @override
  Future<bool> ensurePermission() async => permission;
  @override
  Future<bool> isEnabled() async => enabled;
  @override
  Future<List<PairedPrinter>> pairedDevices() async => devices;
  @override
  Future<bool> isConnected() async => connected;
  @override
  Future<bool> connect(String mac) async {
    connectCalls.add(mac);
    connected = connectOk;
    return connectOk;
  }

  @override
  Future<bool> write(List<int> bytes) async {
    written.add(bytes);
    final r = writeResults[_w < writeResults.length ? _w : writeResults.length - 1];
    _w++;
    return r;
  }

  @override
  Future<void> disconnect() async {
    disconnects++;
    connected = false;
  }
}

Matcher _printerError(String text) =>
    throwsA(isA<PrinterException>().having((e) => e.message, 'message', contains(text)));

void main() {
  test('FakeReceiptPrinter ghi bytes ra bộ nhớ', () async {
    final p = FakeReceiptPrinter();
    await p.printBytes(Uint8List.fromList([1, 2, 3]));
    expect(p.jobs, hasLength(1));
    expect(p.jobs.first, [1, 2, 3]);
  });

  group('BluetoothThermalReceiptPrinter', () {
    late FakeGateway gw;
    late InMemoryPrinterSelectionStore sel;
    late BluetoothThermalReceiptPrinter printer;

    setUp(() async {
      gw = FakeGateway();
      sel = InMemoryPrinterSelectionStore();
      await sel.save(mac: 'AA:BB:CC:DD:EE:FF', name: 'MHT-P58');
      printer = BluetoothThermalReceiptPrinter(gateway: gw, selection: sel);
    });

    test('kết nối theo MAC đã chọn rồi ghi bytes', () async {
      await printer.printBytes(Uint8List.fromList([1, 2]));
      expect(gw.connectCalls, ['AA:BB:CC:DD:EE:FF']);
      expect(gw.written.single, [1, 2]);
    });

    test('đã kết nối thì không nối lại', () async {
      gw.connected = true;
      await printer.printBytes(Uint8List.fromList([9]));
      expect(gw.connectCalls, isEmpty);
      expect(gw.written, hasLength(1));
    });

    test('chưa chọn máy in', () async {
      await sel.clear();
      await expectLater(printer.printBytes(Uint8List(1)), _printerError('Chưa chọn máy in'));
    });

    test('Bluetooth tắt', () async {
      gw.enabled = false;
      await expectLater(printer.printBytes(Uint8List(1)), _printerError('Bluetooth đang tắt'));
    });

    test('chưa cấp quyền', () async {
      gw.permission = false;
      await expectLater(printer.printBytes(Uint8List(1)), _printerError('quyền Bluetooth'));
    });

    test('không nối được máy in', () async {
      gw.connectOk = false;
      await expectLater(printer.printBytes(Uint8List(1)), _printerError('Không kết nối được máy in'));
      expect(gw.written, isEmpty);
    });

    test('ghi lỗi lần đầu thì nối lại và gửi lại một lần', () async {
      gw.connected = true;
      gw.writeResults = [false, true];
      await printer.printBytes(Uint8List.fromList([5]));
      expect(gw.disconnects, 1);
      expect(gw.written, hasLength(2));
    });

    test('ghi lỗi cả hai lần thì báo lỗi', () async {
      gw.connected = true;
      gw.writeResults = [false];
      await expectLater(printer.printBytes(Uint8List(1)), _printerError('Gửi lệnh in thất bại'));
    });

    test('listPaired trả máy đã ghép đôi, báo lỗi khi tắt Bluetooth', () async {
      expect((await printer.listPaired()).single.name, 'MHT-P58');
      gw.enabled = false;
      await expectLater(printer.listPaired(), _printerError('Bluetooth đang tắt'));
    });
  });
}
