# W-07 – Zalo ZNS: OAuth OA + tự làm mới token

**Hiện trạng:** `TenantNotificationSetting.ZnsAccessTokenEncrypted` do thương lái dán tay (`NotificationAppService.cs:150`); `ZaloZnsSender.cs:80` dùng token đó gửi `POST {BaseUrl}/message/template`. Không có refresh → token hết hạn là gửi lỗi.

**Tài liệu Zalo:** xem mục "Nguồn" cuối file (Minh Khánh bổ sung). Làm theo đúng endpoint/tham số ở đó; chỗ nào tài liệu không rõ thì để cấu hình được và ghi vào báo cáo.

**Yêu cầu:**
1. Cấu hình app Zalo cấp hệ thống (không theo tenant): `App:ZaloOa:AppId`, `App:ZaloOa:SecretKey` (biến môi trường), `App:ZaloOa:RedirectUri`. Thiếu cấu hình → luồng OAuth báo lỗi rõ, giữ được cách dán token tay cũ.
2. API `GET api/app/notification-settings/zalo/connect-url`: sinh URL uỷ quyền OA kèm PKCE (code_verifier lưu phía server, gắn tenant + state ngẫu nhiên, hết hạn 10 phút).
   Callback `GET api/zalo/oauth/callback?code&state` (không cần đăng nhập, xác thực bằng state): đổi code lấy access + refresh token, lưu MÃ HOÁ (dùng `_encryption` hiện có) cùng thời điểm hết hạn của cả hai. State dùng 1 lần.
3. Thêm cột: `ZnsRefreshTokenEncrypted`, `ZnsAccessTokenExpiresAt`, `ZnsRefreshTokenExpiresAt`, `ZnsTokenStatus` (Ok/NeedsReconnect) + migration.
4. Làm mới: trước khi gửi, nếu access token còn < 1 giờ thì refresh; thêm background worker quét tenant sắp hết hạn (mỗi 30 phút). Refresh token mới trả về phải thay ngay token cũ trong cùng transaction. Khoá phân tán theo tenant để hai worker/instance không refresh đồng thời (refresh token có thể chỉ dùng 1 lần). Refresh lỗi vì token hỏng → `NeedsReconnect`, outbox ZNS chuyển kênh dự phòng (PrintOnly) như khi ZNS không khả dụng, có thông báo trong settings DTO.
5. Gửi trả lỗi token hết hạn/không hợp lệ (mã lỗi Zalo) → refresh 1 lần rồi gửi lại; vẫn lỗi → NeedsReconnect.
6. Token không bao giờ vào log/audit/DTO.

**Test:** HttpClient giả (`IZnsHttpClientFactory` đã có): đổi code, refresh xoay vòng token, refresh đồng thời chỉ gọi Zalo 1 lần, token hỏng → NeedsReconnect + chuyển kênh, state dùng lại bị từ chối, state hết hạn.
**Verify:** `dotnet build -v q && dotnet test --no-build -v q`.

## Nguồn
⚠️ **Chưa xác minh được với tài liệu chính thức** (31/12/2026): trang developers.zalo.me render bằng JS, công cụ đọc web chỉ lấy được tiêu đề; Chrome extension không kết nối.
Trang cần đối chiếu trước khi bật thật:
- https://developers.zalo.me/docs/official-account/bat-dau/xac-thuc-va-uy-quyen-cho-ung-dung-new
- https://developers.zalo.me/docs/zalo-notification-service/bat-dau/gioi-thieu-zalo-notification-service-api

Nguồn thứ cấp (không chính thức) mô tả: `POST https://oauth.zaloapp.com/v4/oa/access_token`, header `secret_key`, body form `app_id`, `code`, `grant_type=authorization_code` (đổi code) / `refresh_token`, `grant_type=refresh_token` (làm mới); URL uỷ quyền `https://oauth.zaloapp.com/v4/oa/permission?app_id&redirect_uri&code_challenge&state`.
(n8n template 8675 "Automated Zalo OA token management"; help.jarvis.cx hướng dẫn Zalo; @warriorteam/redai-zalo-sdk docs/AUTHENTICATION.md.)

**Do đó bắt buộc:** mọi URL (`App:ZaloOa:AuthorizeUrl`, `App:ZaloOa:TokenUrl`) và tên tham số chính để trong cấu hình/hằng số một chỗ; KHÔNG hardcode thời hạn token — đọc `expires_in` (và `refresh_token_expires_in` nếu có) từ response, thiếu thì mặc định thận trọng (access 1 giờ, refresh 30 ngày) và ghi log cảnh báo (không kèm token). Luôn coi refresh token là dùng 1 lần.
