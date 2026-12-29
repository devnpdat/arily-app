# P1-02 – Link công nợ nông dân tự xem (không đăng nhập)

Nguồn: `05-roadmap.md` P1-02; `03-farmer-value.md` F2 và §4 (UX); `04-compliance.md` §4.4.
Nhãn: **[code]** thấy trong repo, **[suy luận]**, **(cần kiểm chứng)**.

## 1. Mục tiêu & persona

- **Mục tiêu:** nông dân mở 1 đường link nhận qua Zalo/SMS và thấy ngay mình còn nhận bao nhiêu, đã ứng bao nhiêu, các phiếu cân và khoản trừ. Không tài khoản, không mật khẩu, không cài app. Chỉ đọc.
- **Persona:** Chú Sáu (Android cũ, 3G chập chờn), chị H'Nhi (đọc tiếng Việt chậm, cần số to, có nút nghe), thương lái (muốn bớt cuộc gọi hỏi số dư), quản trị tenant (thu hồi link khi lộ).
- **Ngoài phạm vi:** sửa/ghi dữ liệu từ trang này (trừ nút "Tôi thấy sai" ở P1-03 và xem QR ở P1-04, chỉ gắn vào sau), đăng nhập nông dân.

## 2. User story & tiêu chí chấp nhận

| ID | Story | AC |
|---|---|---|
| US-01 | Nông dân mở link, thấy công nợ | **AC-01** Given link hợp lệ chưa hết hạn, When mở `GET /f/{token}`, Then trả HTML có: tổng còn nhận, danh sách ≤ 20 phát sinh gần nhất, kèm nút "Xem thêm". |
| | | **AC-02** Given số liệu, When hiển thị, Then bằng đúng `RunningBalance` mới nhất của `FarmerDebtLedger` của nông dân đó (P0-03), không tính lại ở tầng web. |
| US-02 | Chỉ thấy dữ liệu của mình | **AC-03** Given token của nông dân A, When đổi bất kỳ tham số nào (id, trang), Then không bao giờ trả dữ liệu nông dân B; id nông dân không nằm trong URL. |
| | | **AC-04** Given token thuộc tenant T1, When yêu cầu tới, Then toàn bộ truy vấn chạy trong `CurrentTenant.Change(T1)`; token không resolve được thì trả 404 chung. |
| US-03 | Link hết hạn/thu hồi | **AC-05** Given `ExpiresAt` đã qua hoặc `RevokedAt` có giá trị, When mở, Then trả 410 với trang "Link đã hết hạn, hãy hỏi thương lái gửi lại" (không lộ lý do cụ thể). |
| | | **AC-06** Given thương lái bấm "Thu hồi", When nông dân mở link, Then bị từ chối ngay (không chờ cache hết hạn). |
| US-04 | Bảo vệ bằng OTP (tuỳ chọn) | **AC-07** Given tenant bật `RequireOtp`, When mở link, Then trang yêu cầu OTP 6 số gửi về SĐT của nông dân; sai quá 5 lần/15 phút thì khoá 15 phút. |
| | | **AC-08** Given OTP đúng, When xác minh, Then cấp phiên ngắn (cookie `HttpOnly; Secure; SameSite=Lax`, 30 phút) chỉ gắn với token đó. |
| US-05 | Chống dò token | **AC-09** Given > 30 yêu cầu/phút/IP hoặc > 10 token sai/phút/IP, When thêm yêu cầu, Then trả 429, có `Retry-After`. |
| US-06 | Che dữ liệu cá nhân | **AC-10** Given trang hiển thị, When xem, Then tên chỉ hiện dạng "Bác Nguyễn V.", SĐT che `090****123`, không có địa chỉ, CCCD, số tài khoản. |
| US-07 | Chạy trên 3G | **AC-11** Given mạng mô phỏng 3G chậm (≈ 400 kbps, RTT 400 ms), When tải trang lần đầu, Then tổng dung lượng ≤ 100 KB (HTML+CSS nén gzip/br, không JS bắt buộc), hiện nội dung chính ≤ 3 giây (giả thuyết, đo bằng WebPageTest/Lighthouse). |
| US-08 | Ghi nhận lượt mở | **AC-12** Given mở link thành công, When tải xong, Then ghi `FarmerLinkAccessLog` (thời điểm, IP băm, UA rút gọn) để tính KPI "% nông dân mở link/tháng" (03 §6). |
| US-09 | Cấp link | **AC-13** Given nông dân có consent mục đích `DebtView` (P1-09), When thương lái cấp link, Then token sinh ra, URL đầy đủ chỉ hiện đúng 1 lần (lưu hash). Không có consent thì từ chối cấp. |

## 3. Thiết kế dữ liệu

Quy ước: `FullAuditedAggregateRoot<Guid>` + `IMultiTenant` [code: `FarmerDebtLedger.cs:11-13`], Postgres.

### 3.1 `FarmerAccessLink` (bảng `AppFarmerAccessLinks`)

| Trường | Kiểu | Ghi chú |
|---|---|---|
| Id | Guid | |
| TenantId | Guid? | |
| FarmerId | Guid | |
| TokenHash | varchar(64) | SHA-256 hex của token (xem §3.3) |
| TokenPrefix | varchar(8) | 8 ký tự đầu của **id công khai**, chỉ để hỗ trợ tra cứu khi cần, không đủ để dùng link |
| Scope | int | `FarmerLinkScope`: `DebtView = 1` (mở rộng sau: `TicketView`) |
| RequireOtp | bool | |
| OtpPhoneHash | varchar(64)? | HMAC của SĐT lúc cấp, để phát hiện SĐT đã đổi |
| ExpiresAt | timestamptz | mặc định +7 ngày, tối đa 30 ngày (cấu hình tenant) |
| RevokedAt / RevokedByUserId / RevokeReason | timestamptz? / Guid? / varchar(200)? | |
| IssuedByUserId | Guid | |
| FirstAccessedAt / LastAccessedAt / AccessCount | timestamptz? / timestamptz? / int | |
| FailedAttemptCount / LockedUntil | int / timestamptz? | cho OTP |
| ClientRequestId | Guid? | idempotency khi cấp link |

Index: **unique** `TokenHash`; `(TenantId, FarmerId, ExpiresAt)`; `(TenantId, RevokedAt)`.

### 3.2 `FarmerLinkAccessLog` (chỉ thêm)

`Id, TenantId, LinkId, AccessedAt, Result (Ok/Expired/Revoked/OtpFail/RateLimited/NotFound), IpHash (varchar 64, HMAC có muối), UserAgentShort (varchar 80)`. Index `(TenantId, LinkId, AccessedAt)`. Retention mặc định 6 tháng (cần kiểm chứng).

### 3.3 Token

- Dạng: `{tenantKey}.{secret}` trong URL `/f/{tenantKey}.{secret}` (hoặc subdomain tenant, tuỳ hạ tầng).
  - `secret`: 32 byte từ `RandomNumberGenerator` (256 bit, vượt yêu cầu ≥ 128 bit), mã hoá Base64Url (43 ký tự).
  - `tenantKey`: mã ngắn công khai ánh xạ ra `TenantId` (không dùng `TenantId` Guid thô để khỏi lộ). Dùng để resolve tenant **trước** khi truy vấn bảng có `IMultiTenant`.
- Lưu: `TokenHash = SHA-256(secret)`. Không lưu `secret`. SHA-256 đủ vì secret có entropy cao (không cần bcrypt) [suy luận]. So sánh bằng `CryptographicOperations.FixedTimeEquals`.
- Không đưa token vào log. Cấu hình middleware logging che đoạn `/f/*`.
- Một nông dân có thể có nhiều link còn hạn; cấp link mới **không** tự thu hồi link cũ, thương lái chọn "thu hồi các link cũ".

### 3.4 Resolve tenant từ token (ABP)

- Bảng ánh xạ `TenantLinkKey` nằm ở host (không `IMultiTenant`): `(TenantKey unique, TenantId)`.
- Pipeline: `AnonymousFarmerLinkMiddleware` chạy **trước** `UseMultiTenancy`/trong cùng bước đó, đọc `tenantKey` từ route, tra bảng host, gọi `ICurrentTenant.Change(tenantId)` cho phạm vi request. Cách khác: thêm `ITenantResolveContributor` tuỳ biến đọc route `/f/{tenantKey}.*` và trả `TenantId` (đúng cơ chế ABP, ưu tiên cách này) [suy luận, cần thử với ABP 9.2.0 trong repo].
- Cần xác nhận cấu hình multi-tenancy hiện tại của host (cách resolve tenant mặc định) trước khi cài đặt: **KHÔNG THẤY trong phạm vi đã đọc**, dev kiểm `ArilyHttpApiHostModule`.

## 4. API

### 4.1 Permission mới

```
Arily.FarmerAccessLinks            (Default: xem danh sách link)
Arily.FarmerAccessLinks.Issue      (cấp link)
Arily.FarmerAccessLinks.Revoke     (thu hồi)
Arily.FarmerAccessLinks.ViewFullPhone   (dùng chung với P1-09, xem SĐT đầy đủ)
```

### 4.2 Endpoint cho thương lái (đã đăng nhập)

| Method + route | Quyền | Mô tả |
|---|---|---|
| `POST api/app/farmer-access-links` | `.Issue` | Body `IssueFarmerLinkInput { Guid FarmerId, Guid ClientRequestId, int? ValidDays, bool? RequireOtp, string Channel }`. Trả `IssuedLinkDto { Guid LinkId, string Url, DateTime ExpiresAt }` (**`Url` chỉ trả 1 lần**). Idempotent theo `(TenantId, ClientRequestId)`: gọi lại trả `LinkId` cũ nhưng **không** trả lại `Url` (báo cần cấp mới). |
| `GET api/app/farmer-access-links?farmerId=` | mặc định | Danh sách (không có token): trạng thái, hạn, lượt mở. |
| `POST api/app/farmer-access-links/{id}/revoke` | `.Revoke` | Body `{ Reason }`. |
| `POST api/app/farmer-access-links/{id}/send` | `.Issue` | Tạo `NotificationOutbox` (P1-01) gửi link qua kênh có consent. |

### 4.3 Endpoint ẩn danh (nông dân)

Dùng `[AllowAnonymous]` trên controller riêng `FarmerPortalController` (không kế thừa `[Authorize]` của controller khác).

| Route | Trả | Ghi chú |
|---|---|---|
| `GET /f/{token}` | HTML (SSR Razor/Minimal) | trang tổng quan, 20 dòng gần nhất |
| `GET /f/{token}/more?cursor=` | HTML fragment hoặc trang kế | phân trang theo cursor `(TransactionDate,Id)` |
| `GET /f/{token}/otp` , `POST /f/{token}/otp` | HTML | nhập/xác minh OTP |
| `POST /f/{token}/otp/resend` | 204 | giới hạn 3 lần/giờ |
| `GET /f/{token}/data.json` | JSON | cùng dữ liệu, cho nhu cầu tương lai; mặc định tắt |

Header bắt buộc: `Cache-Control: no-store`, `Referrer-Policy: no-referrer`, `X-Content-Type-Options: nosniff`, `Content-Security-Policy: default-src 'none'; style-src 'self'; img-src 'self' data:; form-action 'self'`, `X-Robots-Tag: noindex, nofollow`. Route `/f/*` bị `robots.txt` chặn. Lý do `no-referrer`: tránh rò token qua header Referer khi bấm link ngoài.

### 4.4 DTO hiển thị (`FarmerPortalViewModel`)

```csharp
record FarmerPortalViewModel(
  string DisplayName,                 // "Bác Nguyễn V."
  string MaskedPhone,                 // "090****123"
  string TraderName,
  decimal BalanceVnd,                 // còn nhận (dương) / còn nợ (âm), quy ước dấu cần chốt với P0-03
  DateTime AsOf,
  IReadOnlyList<PortalLedgerRow> Rows,
  string? NextCursor);
record PortalLedgerRow(DateTime Date, string Kind /* "Bán hàng","Ứng tiền","Trừ hao hụt","Đã trả" */,
  string? Ref /* số phiếu */, decimal AmountVnd, decimal BalanceAfterVnd, string? ExplainText /* P1-03 */);
```

Ánh xạ `FarmerDebtLedgerType` (`Purchase/Advance/LossAdjustment/Payment/Return`) [code: `DebtLedgerType.cs`] sang nhãn tiếng Việt đời thường ("Tiền còn lại bác nhận" thay vì tên trường, 03 §4).

## 5. Luồng & trạng thái

Trạng thái link (suy ra, không lưu cột riêng): `Active` (chưa hết hạn, chưa thu hồi) → `Expired` (`now > ExpiresAt`) | `Revoked` (`RevokedAt != null`) | `Locked` (`LockedUntil > now`).

```
Thương lái: Issue -> (consent OK?) -> sinh secret -> lưu hash -> trả URL 1 lần -> Send (P1-01)
Nông dân: GET /f/{token}
  -> rate limit -> resolve tenant -> tra hash (fixed-time)
  -> hết hạn/thu hồi? 410 | không thấy? 404 chung
  -> RequireOtp & chưa có phiên? -> trang OTP -> xác minh -> cấp phiên
  -> đọc FarmerDebtLedger (chỉ đọc) -> render -> ghi AccessLog
```

OTP: 6 chữ số, hiệu lực 5 phút, lưu hash trong cache (Redis, TTL 5 phút) hoặc bảng `FarmerLinkOtp`; gửi qua `INotificationSender` (SMS ưu tiên vì mục đích xác thực, cần kiểm chứng việc dùng ZNS cho OTP) tới đúng SĐT hiện tại của `Farmer`. Nếu `OtpPhoneHash` khác SĐT hiện tại (đổi SĐT) thì từ chối và yêu cầu cấp link mới.

## 6. Case biên

1. Nông dân chuyển tiếp link cho người khác: link ai cầm cũng xem được. Giảm nhẹ: hạn ngắn, `RequireOtp` tuỳ chọn, che PII, thu hồi được. Ghi rõ trong tài liệu cho tenant.
2. Zalo/SMS "preview" link (bot quét URL): chỉ làm tăng `AccessCount`. Phân biệt bằng UA bot, không tính vào KPI; trang không thay đổi trạng thái khi GET.
3. Thương lái nhập sai SĐT, link gửi nhầm người: thu hồi; bật OTP làm mặc định cho tenant mới (đề xuất, chủ dự án chốt).
4. Nông dân bị `Status` không Active hoặc đã ẩn danh hoá (P1-09): mọi link của họ trả 410.
5. Sổ công nợ rỗng: hiện "Chưa có phát sinh".
6. Số rất lớn (tỷ đồng): định dạng `1.250.000.000đ`, không tràn khung hẹp.
7. Phát sinh mới trong lúc xem: số `AsOf` hiển thị; không tự cập nhật.
8. Tenant bị khoá/hết hạn gói: link trả 410.
9. Token chứa ký tự lạ/quá dài: từ chối sớm ở bước validate độ dài (≠ 43) trước khi chạm DB.
10. Đồng hồ máy chủ lệch: dùng `IClock` của ABP, UTC.
11. Trình duyệt cũ không hỗ trợ CSS hiện đại: trang chỉ dùng CSS cơ bản, không JS.
12. Đọc số bằng giọng nói (nút loa, 03 §4): dùng Web Speech API phía client nếu có; fallback ẩn nút. Không bắt buộc ở bản đầu (cần kiểm chứng hỗ trợ tiếng Việt trên Android thấp).

## 7. Bảo mật & pháp lý

- Chỉ cấp khi có consent mục đích xem công nợ (P1-09). Rút consent thì thu hồi toàn bộ link của nông dân (job/handler).
- Công nợ + điểm uy tín được coi gần nhạy cảm (04 §4.3): **không** hiển thị `ReputationScore`, không hiển thị tọa độ.
- Chống dò: token 256 bit; rate limit theo IP và theo `tenantKey`; phản hồi 404 giống nhau cho "không có" và "sai định dạng" (tránh oracle). Dùng `AspNetCore RateLimiter` (có sẵn trong .NET), kho bộ đếm Redis (đã có `Volo.Abp.Caching.StackExchangeRedis` [code]) nếu chạy nhiều instance.
- IP chỉ lưu dạng HMAC có muối, UA rút gọn: giảm dữ liệu cá nhân trong log.
- CSRF cho `POST` OTP: antiforgery token; cookie phiên `Path=/f/{token}`.
- Không đưa token vào Redis key dạng thô (dùng hash). Cache DTO công nợ nếu có thì TTL ≤ 60 giây và không chứa PII đầy đủ (P1-11).
- Pentest/kiểm tra nội bộ trước khi bật cho tenant thật: IDOR, enumerate, replay sau thu hồi, host header, open redirect.
- Căn cứ pháp lý: Luật 91/2025 + NĐ 356/2025 (hiệu lực 01/01/2026, `00-verified-facts.md`). Yêu cầu cụ thể về thông báo/ghi nhận trong trang (vd hiển thị chính sách quyền riêng tư): (cần kiểm chứng). Thêm chân trang link chính sách + cách rút consent.

## 8. Test cần viết

Đơn vị:
1. Sinh token: độ dài, entropy cơ bản (2 token khác nhau), chỉ lưu hash; hash không suy ngược ra secret.
2. `FixedTimeEquals` được dùng (review code) và hàm validate token từ chối độ dài sai.
3. Quy tắc trạng thái link: hết hạn/thu hồi/khoá.
4. Che PII: `DisplayName`, `MaskedPhone` cho tên 1 từ, tên có dấu, SĐT quốc tế.

Tích hợp:
5. **Token tenant A không đọc được tenant B**, kể cả khi ghép `tenantKey` A với `secret` B (AC-03, AC-04).
6. Thu hồi có hiệu lực ngay, kể cả khi đã có cache (AC-06).
7. Rate limit trả 429 và `Retry-After` (AC-09).
8. OTP: sai 5 lần khoá; đúng cấp phiên; phiên không dùng được cho token khác (AC-07, AC-08).
9. Idempotent cấp link: cùng `ClientRequestId` không tạo link thứ hai, không trả lại URL.
10. Số trên trang bằng `RunningBalance` cuối cùng của sổ cái (AC-02), dùng dữ liệu mẫu của P0-03 (cân 1.000 kg, ứng 2 lần, trả nốt).
11. Header bảo mật có mặt; `Cache-Control: no-store`.
12. Kích thước phản hồi ≤ 100 KB sau nén với 20 dòng (AC-11); kiểm tự động bằng test đo `Content-Length` sau gzip.
13. Bảo mật: thử `../`, SQL/HTML trong `cursor`, token cực dài.

## 9. Ước lượng

**M–L** (khoảng 2–3 tuần): entity + cấp/thu hồi (S), tenant resolve bằng token (M, rủi ro kỹ thuật ở ABP), trang SSR nhẹ (S), OTP + rate limit (M), kiểm thử bảo mật (S–M).

## 10. Phụ thuộc

- **P0-03** (sổ công nợ, `FarmerDebtLedger`) bắt buộc; **P0-04** (`Payment`/enum) để dòng "Đã trả" đầy đủ.
- **P1-09** consent (điều kiện cấp link) và quy tắc che PII.
- **P1-01** để gửi link và gửi OTP.
- **P1-03** gắn giải thích khấu trừ và nút "Tôi thấy sai"; **P1-04** gắn QR/biên nhận sau.
- **P1-11** (mã hoá, TTL cache).
- Quyết định miền/subdomain triển khai trang ẩn danh và cách resolve tenant ở host.
