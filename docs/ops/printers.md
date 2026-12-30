# Máy in nhiệt hỗ trợ

App dùng plugin `print_bluetooth_thermal` 1.2.5 (BSD-3).

- **Android**: Bluetooth Classic SPP. Plugin mở socket RFCOMM với UUID SPP `00001101-0000-1000-8000-00805F9B34FB`
  (`android/src/main/kotlin/app/web/groons/print_bluetooth_thermal/PrintBluetoothThermalPlugin.kt:252-253`)
  và liệt kê máy đã ghép đôi bằng `bondedDevices` (dòng 392).
- **iOS**: plugin dùng CoreBluetooth (`CBCentralManager`, `CBPeripheral`), tức là chỉ BLE. Apple không cho SPP nếu không có MFi.
  Máy in Bluetooth thường (SPP) không dùng được trên iPhone.

Ghép đôi máy in trong Cài đặt > Bluetooth của điện thoại trước, rồi chọn trong app: Cài đặt > Máy in.

## Bảng máy in

Trạng thái: "đã thử thật" chỉ ghi khi đã in thử trên máy thật. Các dòng còn lại là theo thông số nhà sản xuất, chưa thử.

| Hãng / model | Kết nối | Android | iOS | Khổ giấy | Trạng thái |
|---|---|---|---|---|---|
| Xprinter XP-P300 / XP-58 (bản Bluetooth) | Classic SPP | Dùng được (theo thông số) | Không | 58 mm | Theo thông số nhà sản xuất, chưa thử |
| Gprinter GP-58 / GP-5890 (bản Bluetooth) | Classic SPP | Dùng được (theo thông số) | Không | 58 mm | Theo thông số nhà sản xuất, chưa thử |
| Máy 58 mm không tên (MHT-P58 và tương tự) | Classic SPP | Dùng được (theo thông số) | Không | 58 mm | Theo thông số nhà sản xuất, chưa thử |
| Máy in nhiệt BLE 58/80 mm (loại có BLE) | BLE | Chưa rõ: plugin Android chỉ nối SPP | Dùng được (theo mã plugin iOS) | 58/80 mm | Chưa thử |

Khi thử máy thật, sửa cột "Trạng thái" thành "Đã thử thật" kèm ngày và phiên bản app.
