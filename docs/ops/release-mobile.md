# Phát hành app mobile: TestFlight và Google Play (nội bộ)

> **Chưa chạy lần nào.** Các bước cần tài khoản Apple Developer / Google Play Console của anh Đạt và có tốn phí. Minh Khánh chỉ chuẩn bị, **không tự nộp**.

Hiện trạng (31/12/2026):

| Mục | Giá trị | Nguồn |
|---|---|---|
| Version | `1.0.0+1` | `mobile/pubspec.yaml` |
| Android applicationId | `vn.arily.arily_mobile` | `mobile/android/app/build.gradle.kts` |
| iOS bundle id | `vn.arily.arilyMobile` | `mobile/ios/Runner.xcodeproj/project.pbxproj` |
| iOS team | đã đặt `DEVELOPMENT_TEAM` | như trên |
| URL API | **Bắt buộc** `--dart-define=ARILY_API_BASE_URL=https://...` khi build release. Thiếu thì app không có địa chỉ mặc định (không rơi về localhost), màn đăng nhập bắt người dùng tự nhập. Release chỉ nhận `https`. `api.arily.vn` mới là placeholder | `mobile/lib/auth/server_config.dart` |
| Ký Android | đọc `mobile/android/key.properties` (đã gitignore, mẫu `key.properties.example`). Thiếu file, thiếu khoá hoặc `storeFile` không tồn tại thì build release **báo lỗi**; chỉ ký debug khi đặt `ARILY_ALLOW_DEBUG_SIGNING=1` (build thử, không nộp store) | `build.gradle.kts` |

## 0. Việc anh phải làm trước (tốn tiền / cần tài khoản)

1. Apple Developer Program (99 USD/năm), tạo App ID `vn.arily.arilyMobile` và app trên App Store Connect.
2. Google Play Console (25 USD một lần), tạo app `vn.arily.arily_mobile`, bật Play App Signing.
3. Domain + server API thật (thay placeholder `api.arily.vn`) có HTTPS.
4. Trang chính sách quyền riêng tư công khai (bắt buộc cả hai store; app thu SĐT, vị trí, Bluetooth).
5. Hai store đều hỏi khai báo dữ liệu thu thập (App Privacy / Data safety): SĐT, địa chỉ, vị trí vườn, CCCD nếu có.

## 1. Chuẩn bị chung

```bash
cd mobile
flutter pub get
flutter analyze && flutter test          # phải xanh
```

Tăng version mỗi lần nộp: sửa `version: 1.0.0+N` trong `pubspec.yaml`. Số sau `+` phải tăng dần, store không nhận lại số cũ.

## 2. Android, track Internal testing

### 2.1 Tạo khoá upload (một lần, giữ kỹ như khoá PII)

```bash
keytool -genkey -v -keystore ~/.ssh/keys/arily-upload.jks -keyalg RSA -keysize 2048 -validity 10000 -alias upload
```

Tạo `mobile/android/key.properties` từ mẫu (không commit): `cp mobile/android/key.properties.example mobile/android/key.properties` rồi điền:

```
storePassword=<anh tự nhập>
keyPassword=<anh tự nhập>
keyAlias=upload
storeFile=/Users/<user>/.ssh/keys/arily-upload.jks
```

Cất file `.jks` + mật khẩu vào trình quản lý mật khẩu. Mất khoá upload thì phải xin Google đặt lại (mất vài ngày).

Thiếu `key.properties` (hoặc thiếu `storeFile`/`storePassword`/`keyAlias`/`keyPassword`, hoặc `storeFile` trỏ sai) thì `flutter build apk|appbundle --release` dừng với lỗi chỉ cách sửa. Build debug không bị ảnh hưởng. Chỉ để build thử (vd CI) mới đặt `ARILY_ALLOW_DEBUG_SIGNING=1`: bản đó ký bằng khoá debug, Play từ chối.

### 2.2 Build

```bash
flutter build appbundle --release --dart-define=ARILY_API_BASE_URL=https://<domain API thật>
# kết quả: build/app/outputs/bundle/release/app-release.aab
```

Kiểm đã ký đúng khoá upload, không phải debug:

```bash
keytool -printcert -jarfile build/app/outputs/bundle/release/app-release.aab | grep -i "owner"
# Không được là "CN=Android Debug"
```

### 2.3 Nộp

Play Console → Testing → Internal testing → Create release → tải `.aab` → thêm email tester → Review → Rollout. (Anh tự bấm.)

## 3. iOS, TestFlight

```bash
flutter build ipa --release --dart-define=ARILY_API_BASE_URL=https://<domain API thật>
# kết quả: build/ios/ipa/*.ipa
```

- Lần đầu: mở `ios/Runner.xcworkspace` bằng Xcode, Signing & Capabilities → chọn team, bật "Automatically manage signing".
- `Info.plist` đã có `NSBluetoothAlwaysUsageDescription` (máy in phiếu cân) và `NSLocalNetworkUsageDescription`, nhưng câu thứ hai nói "khi chạy thử" nên sửa lại trước khi nộp. Nếu app có xin vị trí (toạ độ vườn) thì phải thêm `NSLocationWhenInUseUsageDescription`, thiếu là Apple từ chối. Chưa kiểm app có xin vị trí trên iOS không.
- Tải lên bằng app Transporter hoặc `xcrun altool --upload-app` (đăng nhập bằng tài khoản anh). Sau 10–30 phút bản build hiện trong TestFlight → thêm tester nội bộ.

## 4. Kiểm trước khi gửi tester

- [ ] Đăng nhập được vào server thật (không phải localhost)
- [ ] Mất mạng: tạo phiếu cân, ứng tiền, trả tiền nông dân vẫn lưu; có mạng lại thì đồng bộ (W-11)
- [ ] In phiếu trên máy in Bluetooth thật (chưa từng thử trên phần cứng, xem `printers.md`)
- [ ] Integration test trên máy thật: `flutter test integration_test/farmer_flows_test.dart -d <device>` (W-13)

## 5. Việc còn mở

- TODO iOS (W-18 #7): `mobile/ios/Runner/Info.plist` vẫn bật `NSAllowsLocalNetworking` cho mọi cấu hình, kể cả Release. App đã chặn http ở bản release, nên rủi ro còn lại thấp. Để tách hẳn thì dùng Info-Debug.plist riêng (`INFOPLIST_FILE` theo cấu hình Debug trong `project.pbxproj`), hoặc thêm bước Run Script xoá khoá này khi `CONFIGURATION=Release`. Chưa làm vì phải sửa `project.pbxproj`.
- Android đã tắt backup (`allowBackup=false`, `dataExtractionRules`). Outbox SQLite vẫn chưa mã hoá (sqlcipher), chờ trưởng nhóm quyết (W-18 #8).
- Script tự động (fastlane hoặc CI) chưa làm. Nên đợi nộp tay thành công một lần rồi mới tự động hoá.
