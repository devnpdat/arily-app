# Test tự động trên điện thoại thật

`farmer_flows_test.dart` chạy app thật trên máy (giao diện, HTTP, đồng bộ, in phiếu). Backend được thay bằng
server giả chạy ngay trong app ở 127.0.0.1, nên không cần mạng LAN, Postgres hay tài khoản thật.
Toàn bộ dữ liệu là dữ liệu giả.

Các luồng được kiểm:

1. Đăng nhập sai / đúng, đăng xuất.
2. Phiếu cân theo yến: kiểm lỗi nhập, tính cân tịnh, gửi lên đúng số kg, in phiếu.
3. Máy chủ lỗi: phiếu vẫn được lưu trên máy; có mạng lại thì bấm "Đồng bộ ngay" để gửi lên.
4. Tạm ứng: chặn số lẻ; tiền mặt vượt ngưỡng phải xác nhận; đồng bộ lên máy chủ.

## iPhone (qua cáp USB, dùng XCTest)

Chạy từ thư mục `mobile/`:

```sh
flutter build ios --config-only --release integration_test/farmer_flows_test.dart
cd ios
xcodebuild test -workspace Runner.xcworkspace -scheme Runner -configuration Release \
  -destination 'id=<UDID iPhone>' -allowProvisioningUpdates -allowProvisioningDeviceRegistration
```

- Lấy UDID iPhone bằng lệnh `xcrun xctrace list devices`.
- Kết quả từng test có dòng `[integration_test] PASS|FAIL <tên>`. Nếu có test lỗi, chi tiết nằm ở các dòng `flutter:` phía trên.
  Khi chờ quá giờ, test in ra chữ đang hiện trên màn hình và các request mà backend giả đã nhận.

Không dùng `flutter test integration_test -d <iPhone>`. Lệnh này cần Mac dò thấy iPhone qua mDNS, mà mạng công ty
hoặc VPN thường chặn mDNS. Khi đó app chỉ hiện màn hình trắng, rồi báo "Dart VM Service was not discovered".
XCTest chạy qua cáp USB nên không gặp lỗi này.

Nếu ký app bằng Personal Team miễn phí:

- App chỉ dùng được 7 ngày, hết hạn thì chạy lại lệnh trên để cài lại.
- Lần đầu cài, hoặc khi gặp lỗi "Developer App Certificate is not trusted": trên iPhone vào
  Cài đặt → Cài đặt chung → VPN & Quản lý thiết bị → chọn tài khoản nhà phát triển → Tin cậy.

## Android

```sh
flutter test integration_test -d <id máy>
```
