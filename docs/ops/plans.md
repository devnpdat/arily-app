# Gói cước và đăng ký tenant (W-15)

Chưa có cổng thanh toán. Host gán gói cho tenant bằng tay. Không có migration: gói và hạn mức lưu trong ABP FeatureValues, provider `T` (tenant).

## Feature

| Feature | Kiểu | Ý nghĩa |
|---|---|---|
| `Arily.Plan` | chuỗi | Tên gói: `Trial`, `Basic`, `Pro` |
| `Arily.MaxUsers` | số | Số user tối đa. `-1` = không giới hạn |
| `Arily.MaxPurchaseTicketsPerMonth` | số | Số phiếu cân tối đa mỗi tháng (UTC). `-1` = không giới hạn |
| `Arily.MaxDevices` | số | Số thiết bị tối đa (chỉ lưu giá trị, chưa chặn) |
| `Arily.ExcelExport` | bool | Cho phép xuất file CSV/HTML để mở bằng Excel (xem "Chặn vượt hạn mức") |

## Gói mặc định (`ArilyPlans`)

| Gói | MaxUsers | Phiếu/tháng | MaxDevices | Excel |
|---|---|---|---|---|
| Trial | 3 | 100 | 2 | không |
| Basic | 5 | 1000 | 3 | có |
| Pro | 20 | không giới hạn | 10 | có |

- Tenant chưa có giá trị riêng (tạo trước W-15) dùng mức Pro, để không siết tenant đang chạy.
- Host (`CurrentTenant.Id == null`) được miễn mọi giới hạn.

## Chặn vượt hạn mức

- Tạo user: kiểm tra `MaxUsers` trước khi tạo, lỗi `Arily:Plan:MaxUsersReached`. Hai đường tạo user được chặn:
  - `ArilyIdentityUserAppService` thay `IdentityUserAppService` (admin tạo user, `api/identity/users`).
  - `ArilyRegisterAccountAppService` thay `AccountAppService` của ABP (tự đăng ký, `api/account/register`).
  - Seed admin khi signup không bị chặn (tenant mới chưa có user). Code gọi thẳng `IdentityUserManager.CreateAsync` cũng không bị chặn.
- Xuất file: repo không có xuất `.xlsx`. Feature `Arily.ExcelExport = false` chặn các file CSV/HTML dùng để mở bằng Excel, lỗi `Arily:Plan:ExportNotAllowed`:
  - Sổ kinh doanh CSV (`BusinessLedgerAppService.ExportCsvAsync`).
  - Bảng kê thu mua CSV (`PurchaseStatementAppService.ExportCsvAsync`). Bản HTML để in ký thì không chặn.
  - Vườn thiếu toạ độ CSV (`FarmerGardenAppService.ExportMissingLocationCsvAsync`).
  - Sổ ghi chép vùng trồng CSV (`FarmingDiaryAppService.ExportGrowingAreaRecordCsvAsync`).
  - Xuất dữ liệu cá nhân theo yêu cầu chủ thể (`DataSubjectAppService.ExportAsync`) không chặn vì là nghĩa vụ pháp lý.
- Tạo phiếu cân: `WeighingTicketAppService.CreateAsync` đếm phiếu trong tháng hiện tại. Gửi lại cùng `ClientRequestId` trả phiếu cũ, không tính vào hạn mức. Lỗi `Arily:Plan:MaxTicketsReached`.

## API

- `GET api/app/plan/current`: gói, hạn mức và mức đã dùng của tenant hiện tại.
- `PUT api/app/plan/tenant/{id}`: chỉ host. Body `{ "plan": "Basic" }`. Ghi các giá trị preset vào FeatureValues của tenant.
- `api/app/features` (PUT/DELETE): chỉ host, để tenant không tự nâng gói. GET vẫn mở.

## Đăng ký công khai

`POST api/app/signup`, ẩn danh.

- Tắt mặc định: `App:Signup:Enabled=false`. Khi tắt trả 404.
- Giới hạn theo IP: `App:Signup:RateLimitPerMinute` (mặc định 5), quá hạn mức trả 429.
- Giới hạn theo IP chỉ đúng khi bật `App:ForwardedHeaders:Enabled=true` lúc API chạy sau proxy/ingress. Nếu không bật, `RemoteIpAddress` là IP của proxy nên mọi client chung một hạn mức 5 lần/phút. Khi bật, khai `KnownProxies`/`KnownNetworks` đúng dải IP của proxy. Nếu để trống thì client tự gửi `X-Forwarded-For` giả được và lách hạn mức.
- Body: `companyName`, `email`, `phone`, `password`.
- Số điện thoại chuẩn hoá về `+84...` bằng `PhoneNumberNormalizer`. Trùng SĐT hoặc email với bất kỳ tenant nào trả `Arily:Signup:AlreadyRegistered`.
- Tên tenant tự sinh: slug tên công ty + số ngẫu nhiên 4 chữ số.
- Tạo tenant, seed dữ liệu và user `admin` (email, mật khẩu theo input), gán gói Trial.
- Chưa xác minh SĐT/email.

## Vận hành

1. Bật đăng ký: đặt `App__Signup__Enabled=true`.
2. Nâng gói: đăng nhập host, gọi `PUT api/app/plan/tenant/{id}`.
3. Chỉnh hạn mức riêng cho một tenant: host dùng `PUT api/app/features?providerName=T&providerKey={tenantId}`.
4. Sau khi nâng gói, cache feature của tenant tự cập nhật theo ABP.
