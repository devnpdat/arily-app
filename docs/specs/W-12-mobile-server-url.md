# W-12 – Mobile: cài sẵn URL server, ẩn ô URL

**Hiện trạng:** `mobile/lib/ui/login_screen.dart:23` bắt người dùng gõ URL server; `mobile/lib/main.dart:27,55` mặc định `http://localhost/`.

**Yêu cầu:**
- URL server lấy từ `--dart-define=ARILY_API_BASE_URL=...` (đặt mặc định cho các flavor/biến thể: `dev` = máy local, `prod` = placeholder `https://api.arily.vn/` ghi rõ TODO chờ domain thật). Không bắt buộc tạo Android flavor/iOS scheme nếu dart-define đủ; nếu làm flavor thì không được làm hỏng `flutter build apk --release` hiện có (ký từ key.properties, xem commit 6a8868f).
- Màn đăng nhập: chỉ hiện tài khoản + mật khẩu (+ tenant nếu đang có). Ô URL nằm trong mục "Nâng cao" thu gọn; người dùng sửa thì lưu như hiện tại (`auth_service.dart` key `baseUrl`), có nút "Dùng mặc định".
- Ưu tiên: URL người dùng đã lưu > dart-define > mặc định.
- Test widget: mặc định không thấy ô URL; mở "Nâng cao" thì thấy; lưu URL tuỳ chỉnh được dùng.

**Được đụng:** `mobile/lib/ui/login_screen.dart`, `mobile/lib/auth/`, `mobile/lib/main.dart`, `mobile/test/`, `mobile/README.md`. Không đụng `mobile/lib/sync/`, `mobile/lib/data/`, `mobile/lib/features/`.
**Verify:** `cd mobile && flutter analyze && flutter test`.
