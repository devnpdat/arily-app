import 'dart:typed_data';

class PrinterException implements Exception {
  PrinterException(this.message);
  final String message;
  @override
  String toString() => message;
}

/// Giao tiếp máy in nhiệt. Gắn plugin thật bằng một cài đặt mới của interface này.
abstract class ReceiptPrinter {
  Future<void> printBytes(Uint8List bytes);
}

/// Ghi bytes ra bộ nhớ, dùng cho test.
class FakeReceiptPrinter implements ReceiptPrinter {
  final List<Uint8List> jobs = [];

  @override
  Future<void> printBytes(Uint8List bytes) async => jobs.add(bytes);
}

/// Chưa có plugin Bluetooth (không có trong pub cache).
///
/// TODO: thêm gói `print_bluetooth_thermal` vào pubspec.yaml, viết
/// `BluetoothThermalPrinter implements ReceiptPrinter` (quét/ghép máy in, kết nối,
/// gọi `PrintBluetoothThermal.writeBytes(bytes)`), rồi đổi cài đặt ở `lib/main.dart`.
class UnsupportedBluetoothPrinter implements ReceiptPrinter {
  @override
  Future<void> printBytes(Uint8List bytes) async {
    throw PrinterException('Chưa cài plugin Bluetooth');
  }
}
