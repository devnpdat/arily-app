# arily_mobile

Ứng dụng Flutter cho thương lái: cân ở vườn không có mạng vẫn tạo và in phiếu, có mạng thì tự đồng bộ (outbox).

## Chạy

```
cd mobile
flutter pub get --offline   # chỉ dùng gói đã có trong pub cache
flutter analyze
flutter test                # thuần Dart, không cần thiết bị
flutter run                 # cần máy ảo/thiết bị Android hoặc iOS
```

## Địa chỉ máy chủ

URL máy chủ cài sẵn lúc build bằng `--dart-define=ARILY_API_BASE_URL=...`, màn đăng nhập chỉ hỏi tài khoản và mật khẩu. Ô URL nằm trong mục "Nâng cao" (có nút "Dùng mặc định"). Thứ tự ưu tiên: URL người dùng đã lưu > dart-define > `http://localhost/`.

```
# dev (không truyền gì = http://localhost/; máy ảo Android dùng http://10.0.2.2:<cổng>/)
flutter run --dart-define=ARILY_API_BASE_URL=http://10.0.2.2:44300/
# prod (TODO: https://api.arily.vn/ là placeholder, thay bằng domain thật khi có)
flutter build apk --release --dart-define=ARILY_API_BASE_URL=https://api.arily.vn/
```

Không dùng Android flavor, nên `flutter build apk --release` (ký bằng key.properties) giữ nguyên. Hằng số nằm ở `lib/auth/server_config.dart`.

Lần đầu phải có mạng để đăng nhập (tài khoản, mật khẩu) và kéo danh sách nông dân/sản phẩm/cân/giá. Sau đó cân và in offline.

## Gắn plugin Bluetooth

Máy in đi qua interface `ReceiptPrinter` (`lib/receipt/receipt_printer.dart`). Hiện có `FakeReceiptPrinter` (test) và `UnsupportedBluetoothPrinter` (báo "Chưa cài plugin Bluetooth").

1. Thêm `print_bluetooth_thermal` vào `pubspec.yaml` (khi có mạng), khai báo quyền Bluetooth trong `android/` và `ios/`.
2. Viết `BluetoothThermalPrinter implements ReceiptPrinter`, gọi `PrintBluetoothThermal.writeBytes(bytes)`.
3. Đổi `UnsupportedBluetoothPrinter()` trong `lib/main.dart` (có dòng TODO).

Phiếu dựng ở `lib/receipt/receipt_builder.dart`, mã hoá ESC/POS ở `lib/receipt/escpos_encoder.dart` (chế độ bỏ dấu cho máy chỉ ASCII; máy có dấu có thể cần chọn code page, xem TODO trong file).

## Chỉnh hợp đồng API

Mọi đường dẫn và tên trường nằm trong `lib/api/api_contract.dart`: push, pull, token, tên trường payload phiếu cân, mã đơn vị (`kg`/`ta`/`ton`), tên loại tombstone, `client_id`/scope đăng nhập. Backend đổi thì chỉ sửa file này, rồi chạy lại `flutter test`.

## Cấu trúc

- `lib/data`: `LocalStore` (interface), `SqliteLocalStore` (sqflite), `InMemoryLocalStore` (test), model.
- `lib/sync`: `SyncClient` (push/pull), `SyncRunner` (không chạy chồng, lùi thời gian 30s→10 phút).
- `lib/auth`: đăng nhập password grant. Token lưu bằng shared_preferences (TODO: đổi sang secure storage).
- `lib/state`: `AppState` (provider), tự đồng bộ khi connectivity_plus báo có mạng lại.
- `lib/ui`: màn hình tiếng Việt, chữ to, nút lớn.

## Ghi chú

- `sqflite_common_ffi` không có trong pub cache nên test outbox dùng `InMemoryLocalStore`; `SqliteLocalStore` chưa có test tự động.
- App không log SĐT hoặc token.
