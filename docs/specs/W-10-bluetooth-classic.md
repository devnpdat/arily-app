# W-10 – In Bluetooth Classic (Android) + giới hạn iOS

**Hiện trạng:** `mobile/lib/receipt/receipt_printer.dart` (ReceiptPrinter, PairedPrinter, BluetoothGateway, PluginBluetoothGateway dùng `print_bluetooth_thermal`), màn chọn máy in `mobile/lib/ui/printer_select_screen.dart`. Máy in nhiệt rẻ phổ biến ở VN (Xprinter, Gprinter, máy 58mm không tên) chủ yếu Bluetooth Classic SPP.

**Yêu cầu:**
1. Android: kiểm tra plugin hiện tại đã in được Classic SPP chưa (đọc mã nguồn plugin trong pub cache, KHÔNG đoán). Nếu đã hỗ trợ: chỉ cần đảm bảo màn chọn hiện máy đã ghép đôi Classic + quyền `BLUETOOTH_CONNECT/SCAN` (Android 12+) và `BLUETOOTH`/`ACCESS_FINE_LOCATION` (≤ 11) trong `AndroidManifest.xml`. Nếu chưa: thêm 1 gateway Classic (plugin có license MIT/BSD/Apache, ghi lý do chọn) sau interface `BluetoothGateway`, chọn gateway theo loại thiết bị.
2. iOS: chỉ BLE (Apple không cho SPP nếu không có MFi). Màn chọn máy in trên iOS hiện ghi chú "iPhone chỉ in được máy in Bluetooth BLE" + link xem danh sách máy in đã thử.
3. Tài liệu `docs/ops/printers.md`: bảng máy in (hãng/model, Classic/BLE, Android/iOS, khổ giấy, trạng thái "đã thử thật"/"theo thông số nhà sản xuất — chưa thử"). KHÔNG ghi "đã thử" cho máy chưa thử thật.
4. Lỗi kết nối (tắt BT, chưa ghép đôi, mất kết nối giữa chừng) hiện thông báo tiếng Việt, có nút thử lại; giữ phương án in qua "PrintOnly"/chia sẻ ảnh nếu đã có.

**Không đụng:** `mobile/lib/ui/login_screen.dart`, `mobile/lib/auth/`, `mobile/lib/main.dart`, `mobile/lib/sync/`, `mobile/lib/data/`.
**Test:** widget/unit test với gateway giả: danh sách thiết bị, lỗi BT tắt, mất kết nối khi đang in → báo lỗi + thử lại.
**Verify:** `cd mobile && flutter analyze && flutter test`.
