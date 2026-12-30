# W-15 – Tự đăng ký tenant + khung gói cước

**Mục tiêu:** thương lái tự tạo tài khoản, có gói dùng thử, giới hạn theo gói. Chưa thu tiền.

**Yêu cầu:**
1. API công khai `POST api/app/signup` (không cần đăng nhập): tên vựa/cơ sở, họ tên, SĐT (bắt buộc, chuẩn hoá bằng `PhoneNumberNormalizer` đã có), email (tuỳ chọn), mật khẩu. Tạo tenant (ABP TenantManagement) + user admin của tenant + seed dữ liệu mặc định tenant như DbMigrator đang làm cho tenant mới (lý do khấu trừ, danh mục…). Trả tenant name để app đăng nhập.
   Chống lạm dụng: rate limit theo IP (dùng cơ chế RateLimiter đã có ở `FarmerPortalController`), SĐT/email đã có tenant thì báo lỗi riêng, tên tenant sinh tự động duy nhất (slug + số). Cờ `App:Signup:Enabled` (mặc định bật ở Development, tắt ở môi trường khác cho tới khi anh bật).
   Không gửi OTP thật (chưa có SMS) — để interface `ISignupVerification` với bản no-op, ghi rõ TODO.
2. Gói cước bằng ABP FeatureManagement (đã có package): định nghĩa features `Arily.Plan` (Trial/Basic/Pro), `Arily.MaxUsers`, `Arily.MaxFarmers`, `Arily.ZnsEnabled`, `Arily.EInvoiceEnabled`. Tenant mới = Trial 30 ngày (lưu ngày hết hạn). Hết trial: chỉ đọc (chặn tạo chứng từ mới với mã lỗi riêng, vẫn xem/xuất dữ liệu). Áp giới hạn MaxUsers/MaxFarmers khi tạo.
3. API host-admin xem danh sách tenant + đổi gói + gia hạn (quyền host).
4. Không nối cổng thanh toán.

**Không đụng:** Notifications/ZNS, Sync, mobile. Migration nếu cần (ngày hết hạn trial có thể dùng extra property/feature value — chọn cách ít đụng nhất, ghi lý do).
**Test:** đăng ký tạo đủ tenant/user/seed; trùng SĐT; rate limit; tắt cờ → 404/403; hết trial chặn tạo phiếu cân nhưng vẫn đọc; vượt MaxFarmers bị chặn; tenant A không thấy B.
**Verify:** `dotnet build -v q && dotnet test --no-build -v q`.
