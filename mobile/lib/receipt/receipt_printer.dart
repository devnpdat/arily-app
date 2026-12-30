import 'dart:typed_data';

import 'package:print_bluetooth_thermal/print_bluetooth_thermal.dart';
import 'package:shared_preferences/shared_preferences.dart';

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

/// Máy in Bluetooth đã ghép đôi với điện thoại.
class PairedPrinter {
  const PairedPrinter({required this.name, required this.mac});
  final String name;
  final String mac;
}

/// Lớp mỏng bọc plugin native để test không cần thiết bị.
abstract class BluetoothGateway {
  /// Android 12+: xin quyền BLUETOOTH_CONNECT nếu chưa có. Trả true nếu đã được cấp.
  Future<bool> ensurePermission();
  Future<bool> isEnabled();
  Future<List<PairedPrinter>> pairedDevices();
  Future<bool> isConnected();
  Future<bool> connect(String mac);
  Future<bool> write(List<int> bytes);
  Future<void> disconnect();
}

/// Cài đặt thật dựa trên print_bluetooth_thermal.
class PluginBluetoothGateway implements BluetoothGateway {
  @override
  Future<bool> ensurePermission() => PrintBluetoothThermal.isPermissionBluetoothGranted;

  @override
  Future<bool> isEnabled() => PrintBluetoothThermal.bluetoothEnabled;

  @override
  Future<List<PairedPrinter>> pairedDevices() async => [
        for (final d in await PrintBluetoothThermal.pairedBluetooths) PairedPrinter(name: d.name, mac: d.macAdress),
      ];

  @override
  Future<bool> isConnected() => PrintBluetoothThermal.connectionStatus;

  @override
  Future<bool> connect(String mac) => PrintBluetoothThermal.connect(macPrinterAddress: mac);

  @override
  Future<bool> write(List<int> bytes) => PrintBluetoothThermal.writeBytes(bytes);

  @override
  Future<void> disconnect() async {
    await PrintBluetoothThermal.disconnect;
  }
}

/// Lưu địa chỉ MAC máy in đã chọn (MAC không phải dữ liệu nhạy cảm).
abstract class PrinterSelectionStore {
  String? get selectedMac;
  String? get selectedName;
  Future<void> save({required String mac, required String name});
  Future<void> clear();
}

class PrefsPrinterSelectionStore implements PrinterSelectionStore {
  PrefsPrinterSelectionStore(this._prefs);
  final SharedPreferences _prefs;

  static const kMac = 'printerMac';
  static const kName = 'printerName';

  @override
  String? get selectedMac => _prefs.getString(kMac);

  @override
  String? get selectedName => _prefs.getString(kName);

  @override
  Future<void> save({required String mac, required String name}) async {
    await _prefs.setString(kMac, mac);
    await _prefs.setString(kName, name);
  }

  @override
  Future<void> clear() async {
    await _prefs.remove(kMac);
    await _prefs.remove(kName);
  }
}

/// Bản trong bộ nhớ cho test.
class InMemoryPrinterSelectionStore implements PrinterSelectionStore {
  String? _mac;
  String? _name;

  @override
  String? get selectedMac => _mac;

  @override
  String? get selectedName => _name;

  @override
  Future<void> save({required String mac, required String name}) async {
    _mac = mac;
    _name = name;
  }

  @override
  Future<void> clear() async {
    _mac = null;
    _name = null;
  }
}

/// In qua Bluetooth cổ điển (SPP) bằng print_bluetooth_thermal.
/// Không log MAC, nội dung phiếu hay tên khách.
class BluetoothThermalReceiptPrinter implements ReceiptPrinter {
  BluetoothThermalReceiptPrinter({required this.gateway, required this.selection});

  final BluetoothGateway gateway;
  final PrinterSelectionStore selection;

  /// Danh sách máy đã ghép đôi, cho màn hình chọn máy in.
  Future<List<PairedPrinter>> listPaired() async {
    await _requireReady();
    return gateway.pairedDevices();
  }

  Future<void> _requireReady() async {
    if (!await gateway.ensurePermission()) {
      throw PrinterException('Chưa cấp quyền Bluetooth cho ứng dụng. Vào Cài đặt để cấp quyền.');
    }
    if (!await gateway.isEnabled()) {
      throw PrinterException('Bluetooth đang tắt. Hãy bật Bluetooth rồi in lại.');
    }
  }

  @override
  Future<void> printBytes(Uint8List bytes) async {
    final mac = selection.selectedMac;
    if (mac == null || mac.isEmpty) {
      throw PrinterException('Chưa chọn máy in. Vào "Chọn máy in" để chọn.');
    }
    await _requireReady();
    try {
      if (!await gateway.isConnected()) {
        if (!await gateway.connect(mac)) {
          throw PrinterException('Không kết nối được máy in. Kiểm tra máy in đã bật và ở gần.');
        }
      }
      if (!await gateway.write(bytes)) {
        // Kết nối cũ có thể đã chết: thử nối lại một lần rồi gửi lại.
        await gateway.disconnect();
        if (!await gateway.connect(mac) || !await gateway.write(bytes)) {
          throw PrinterException('Gửi lệnh in thất bại. Kiểm tra giấy và máy in.');
        }
      }
    } on PrinterException {
      rethrow;
    } on Exception catch (_) {
      throw PrinterException('Lỗi khi in qua Bluetooth. Thử lại hoặc chọn lại máy in.');
    }
  }
}
