# P1-01 – Phiếu cân điện tử gửi nông dân (Zalo ZNS / SMS brandname / in giấy)

Nguồn: `docs/vn-review/05-roadmap.md` §3 Giai đoạn 1; `03-farmer-value.md` F1; `00-verified-facts.md` (dòng Zalo ZNS).
Quy ước nhãn: **[code]** thấy trong repo, **[suy luận]**, **(cần kiểm chứng)**.

## 1. Mục tiêu & persona

- **Mục tiêu:** ngay sau khi cân xong, nông dân nhận phiếu cân điện tử (số phiếu, hàng, gross/tare/net, giá, thành tiền, giờ, ảnh cân). Tin lỗi được gửi lại và chuyển kênh dự phòng. Mọi lần gửi đều có log.
- **Persona:**
  - Nhân viên cân / thương lái: bấm "Chốt cân", không muốn chờ hay quan tâm kênh gửi.
  - Chú Sáu (nông dân sầu riêng, điện thoại Android cũ, có Zalo): cần bằng chứng cân tại chỗ (03 §1 P1).
  - Chị H'Nhi (cà phê, sóng yếu): nhận SMS khi không có Zalo.
  - Quản trị tenant: bật/tắt kênh, nhập thông tin nhà cung cấp, xem log.
- **Ngoài phạm vi:** link công nợ (P1-02), khiếu nại (P1-03), QR thanh toán (P1-04), in Bluetooth (P1-08), bảng giá (P1-05).

## 2. User story & tiêu chí chấp nhận

| ID | Story | AC |
|---|---|---|
| US-01 | Là nông dân, tôi nhận phiếu cân ngay sau khi cân | **AC-01** Given nông dân có consent kênh `ZaloZns` hoặc `SmsBrandname` (P1-09) và SĐT hợp lệ, When phiếu cân được tạo thành công, Then trong cùng unit of work có 1 dòng `NotificationOutbox` trạng thái `Pending`; job gửi lần đầu chạy ≤ 30 giây sau đó (giả thuyết mục tiêu ≤ 1 phút end-to-end theo roadmap). |
| | | **AC-02** Given nhà cung cấp trả thành công, When job xử lý xong, Then outbox `Sent`, có 1 dòng `NotificationLog` `Success` kèm `ProviderMessageId`. |
| US-02 | Là thương lái, tin lỗi tự gửi lại | **AC-03** Given nhà cung cấp trả lỗi tạm thời (timeout, 5xx, 429), When job chạy, Then tăng `AttemptCount`, đặt `NextAttemptAt` theo backoff (xem §5), ghi log `Failed`. |
| | | **AC-04** Given gửi thất bại hết số lần thử của kênh chính, When còn kênh dự phòng đã bật và có consent, Then tạo outbox mới ở kênh kế tiếp (cùng `CorrelationId`), outbox cũ `Failed`. |
| | | **AC-05** Given mọi kênh đều thất bại hoặc không có kênh hợp lệ, When hết lượt, Then outbox `DeadLetter`, phiếu hiện cờ "Chưa gửi được, hãy in phiếu giấy" ở app thương lái. |
| US-03 | Là nông dân, không nhận trùng | **AC-06** Given cùng `IdempotencyKey` (`{TenantId}:{TicketId}:{Channel}:{TemplateCode}:{Revision}`), When enqueue 2 lần (retry client, job chạy lại), Then chỉ có 1 dòng outbox và nhà cung cấp chỉ nhận 1 lần gửi (unique index, xem §3). |
| US-04 | Là nông dân chưa đồng ý, tôi không bị gửi | **AC-07** Given không có `ConsentRecord` hiệu lực cho mục đích `TicketNotification` + kênh đó, When tạo phiếu, Then không tạo outbox gửi ra ngoài; chỉ tạo bản ghi `PrintOnly` (nếu tenant bật in) và log `SkippedNoConsent`. |
| | | **AC-08** Given nông dân rút consent khi outbox còn `Pending`, When job chạy, Then outbox chuyển `Cancelled`, không gọi nhà cung cấp. |
| US-05 | Là nông dân, tôi xem được ảnh cân | **AC-09** Given nhân viên chụp ảnh khi cân, When upload thành công, Then ảnh lưu blob (MinIO), `WeighingTicketPhoto` gắn phiếu, tin gửi kèm link ảnh có thời hạn (xem §4). |
| US-06 | Là quản trị tenant, tôi cấu hình kênh | **AC-10** Given tenant chưa có cấu hình nhà cung cấp, When bật kênh, Then bị từ chối với thông báo rõ; bí mật (API key, OA token) lưu mã hoá, không trả ra API. |
| US-07 | Là thương lái, tôi tra được log | **AC-11** Given quyền `Notifications.ViewLog`, When tra theo phiếu hoặc nông dân, Then thấy mọi lần gửi với kênh, trạng thái, mã lỗi, thời điểm; SĐT bị che. |
| US-08 | Phiếu sửa sau khi gửi | **AC-12** Given phiếu đã gửi và sau đó bị sửa (nếu P1-12 cho phép), When lưu, Then tăng `Revision`, gửi tin "phiếu điều chỉnh" mới nêu rõ khác biệt, không ghi đè tin cũ. |

## 3. Thiết kế dữ liệu

Tất cả entity: `FullAuditedAggregateRoot<Guid>` hoặc `CreationAuditedEntity` (log), `IMultiTenant` (`TenantId`), theo quy ước hiện có [code] (`src/Arily.Domain/Collection/WeighingTicket.cs:9`). Postgres (`Volo.Abp.EntityFrameworkCore.PostgreSql` 9.2.0 [code]). Enum đặt trong `src/Arily.Domain.Shared/Enums/`.

### 3.1 Enum

```csharp
public enum NotificationChannel { PrintOnly = 0, ZaloZns = 1, SmsBrandname = 2 }
public enum NotificationStatus  { Pending = 0, Sending = 1, Sent = 2, Failed = 3, Cancelled = 4, DeadLetter = 5 }
public enum NotificationFailureKind { None = 0, Transient = 1, Permanent = 2, NoConsent = 3, InvalidRecipient = 4, TemplateRejected = 5, QuotaExceeded = 6 }
```

### 3.2 `NotificationOutbox` (bảng `AppNotificationOutbox`)

| Trường | Kiểu | Ghi chú |
|---|---|---|
| Id | Guid | |
| TenantId | Guid? | index đầu của mọi index tenant |
| CorrelationId | Guid | gom các lần thử/kênh của 1 phiếu |
| IdempotencyKey | varchar(200) | **unique** `(TenantId, IdempotencyKey)` |
| Channel | int | `NotificationChannel` |
| TemplateCode | varchar(50) | vd `WEIGHING_TICKET_V1` |
| TemplateVersion | int | |
| SubjectType / SubjectId | varchar(50) / Guid | `WeighingTicket` / TicketId |
| FarmerId | Guid | |
| RecipientEncrypted | text | SĐT E.164, mã hoá (P1-09 §3.5) |
| RecipientHash | varchar(64) | HMAC-SHA256 để tra/log, không lưu SĐT thô |
| PayloadJson | jsonb | tham số template (số phiếu, kg, tiền…); **không** chứa CCCD, số tài khoản |
| Status | int | |
| AttemptCount | int | |
| MaxAttempts | int | mặc định theo kênh (§5) |
| NextAttemptAt | timestamptz | |
| LockedUntil | timestamptz? | khoá mềm chống 2 worker cùng xử lý |
| LastFailureKind | int | |
| LastError | varchar(500) | đã lọc PII |
| SentAt | timestamptz? | |
| ProviderMessageId | varchar(100)? | |

Index: `(TenantId, Status, NextAttemptAt)` cho job quét; `(TenantId, SubjectType, SubjectId)`; `(TenantId, FarmerId, CreationTime)`.

### 3.3 `NotificationLog` (bảng `AppNotificationLogs`, chỉ thêm, không sửa)

`Id, TenantId, OutboxId, AttemptNo, Channel, Result (Success/Failed/Skipped), FailureKind, ProviderCode (varchar 50), ProviderMessage (varchar 500, đã lọc PII), LatencyMs, CostVnd (decimal(18,0)?, nếu nhà cung cấp trả), RecipientHash, CreationTime`. Index `(TenantId, OutboxId)`, `(TenantId, CreationTime)`. Giữ log theo retention tenant (mặc định 12 tháng, cấu hình, **(cần kiểm chứng)** với thời hạn lưu chứng từ tại 04 §4.4 #9).

### 3.4 `TenantNotificationSetting` (bảng `AppTenantNotificationSettings`, 1 dòng/tenant)

`TenantId (unique), EnabledChannelsOrder (varchar, vd "ZaloZns,SmsBrandname,PrintOnly"), ZnsOaId, ZnsTemplateIdTicket, ZnsApiCredentialEncrypted, SmsBrandName (varchar 11), SmsApiCredentialEncrypted, SmsProviderCode, SendPhotoLink (bool), PhotoLinkTtlHours (int, mặc định 72), QuietHoursStart/End (time?, tuỳ chọn), RetentionMonthsLog (int)`. Bí mật dùng `IStringEncryptionService` (xem P1-09 §3.5), không trả ra DTO.

Ghi chú: ABP `SettingManagement` có sẵn nhưng chỉ hợp với giá trị đơn; bí mật nhiều trường nên dùng bảng riêng [suy luận].

### 3.5 `WeighingTicketPhoto` (bảng `AppWeighingTicketPhotos`)

`Id, TenantId, WeighingTicketId, BlobName (varchar 200), ContentType, SizeBytes, Sha256 (varchar 64), CapturedAt, CapturedByUserId, Width, Height`. Index `(TenantId, WeighingTicketId)`. Tối đa 3 ảnh/phiếu (cấu hình).

### 3.6 Lưu ảnh: ABP BlobStoring + MinIO

- Repo hiện **KHÔNG THẤY** gói `Volo.Abp.BlobStoring*` trong các `.csproj` [code: grep `BlobStoring|Minio` không ra]. Cần thêm `Volo.Abp.BlobStoring` (+ `Volo.Abp.BlobStoring.Minio`) cùng phiên bản ABP 9.2.0. MinIO đã nằm trong docker-compose theo `docs/planning/00-progress-summary.md:110` [doc].
- Container `weighing-photos`, `IBlobContainer<WeighingPhotoContainer>`. Bật `IsMultiTenant = true` để ABP tự thêm tiền tố tenant vào đường dẫn. Tên blob: `{ticketId}/{photoId}.jpg`.
- Client nén trước khi upload: cạnh dài ≤ 1280 px, JPEG ≤ 300 KB (giả thuyết cho 3G). Server kiểm tra magic bytes, từ chối > 2 MB, loại bỏ EXIF GPS nếu tenant không bật (vị trí là dữ liệu cá nhân, 04 §4.3).
- Bucket **riêng tư**. Nông dân xem ảnh qua link ký có hạn (§4), không public bucket.

## 4. API

Quy ước route `api/app/...`, controller `[ApiController]` + `[Authorize(permission)]` [code: `WeighingTicketController.cs:12-14`].

### 4.1 Permission mới (thêm vào `ArilyPermissions`)

```
Arily.Notifications            (Default: xem log của tenant)
Arily.Notifications.Resend     (gửi lại thủ công)
Arily.Notifications.Settings   (xem/sửa cấu hình kênh)
Arily.WeighingTicketPhotos     (Default: xem) / .Create / .Delete
```

### 4.2 Endpoint

| Method + route | Quyền | Mô tả |
|---|---|---|
| `POST api/app/weighing-tickets/{id}/photos` (multipart) | `WeighingTicketPhotos.Create` | Upload ảnh. Trả `WeighingTicketPhotoDto {Id, ThumbUrl, CapturedAt}`. |
| `GET api/app/weighing-tickets/{id}/photos` | `WeighingTicketPhotos` | Danh sách ảnh (URL ký, hạn 10 phút cho app thương lái). |
| `DELETE api/app/weighing-ticket-photos/{id}` | `WeighingTicketPhotos.Delete` | Xoá mềm; chặn nếu phiếu đã chốt (P1-12). |
| `GET api/app/notifications?ticketId=&farmerId=&status=&skip=&max=` | `Notifications` | Log/outbox, SĐT che (`090****123`). |
| `POST api/app/notifications/{outboxId}/resend` | `Notifications.Resend` | Tạo outbox mới, `IdempotencyKey` có hậu tố `:manual:{n}`; vẫn kiểm consent. |
| `GET/PUT api/app/notification-settings` | `Notifications.Settings` | `PUT` nhận bí mật dạng write-only; `GET` chỉ trả `HasZnsCredential: bool`. |
| `POST api/app/notification-settings/test` | `Notifications.Settings` | Gửi thử đến SĐT của chính người dùng, ghi log `IsTest=true`. |
| `GET /t/p/{token}` | Ẩn danh | Link xem ảnh/phiếu: dùng cơ chế token của P1-02 (không tạo cơ chế token thứ hai). |

### 4.3 DTO chính

```csharp
public record WeighingTicketMessageModel(        // nội dung đưa vào template, không chứa PII ngoài tên gọi
    string TicketNo, string ProductName, decimal GrossKg, decimal TareKg, decimal NetKg,
    decimal UnitPrice, decimal TotalAmount, DateTime WeighedAt, string TraderDisplayName, string? ShortLink);

public interface INotificationSender                // Arily.Domain/Notifications
{
    NotificationChannel Channel { get; }
    Task<bool> IsAvailableAsync(Guid? tenantId, CancellationToken ct);              // đủ cấu hình?
    Task<SendResult> SendAsync(NotificationMessage message, CancellationToken ct);  // KHÔNG ném lỗi nghiệp vụ, trả SendResult
}
public record NotificationMessage(Guid OutboxId, string RecipientE164, string TemplateCode, int TemplateVersion,
    IReadOnlyDictionary<string,string> Params, string IdempotencyKey);
public record SendResult(bool Success, NotificationFailureKind Failure, string? ProviderMessageId,
    string? ProviderCode, string? ProviderMessage, TimeSpan? RetryAfter);
```

Hiện thực: `ZaloZnsSender`, `SmsBrandnameSender` (nhà cung cấp cụ thể **chưa chốt**, xem mục 6 câu 2 của roadmap), `PrintOnlySender` (không gọi mạng; đánh dấu "cần in", trả `Success`). Đăng ký bằng `ITransientDependency`; `INotificationSenderResolver` chọn theo `Channel`. Thêm nhà cung cấp mới không sửa luồng gọi (mở/đóng).

### 4.4 Template nội dung (có dấu, giới hạn ký tự)

Tiêu đề ZNS: có dấu, ≤ 65 ký tự và phải được Zalo duyệt (`00-verified-facts.md`, dòng Zalo ZNS). Giới hạn nội dung/tham số ZNS: **(cần kiểm chứng)** theo tài liệu nhà cung cấp tại thời điểm đăng ký.

| Mã | Kênh | Nội dung (tham số trong `{}`) | Giới hạn |
|---|---|---|---|
| `WEIGHING_TICKET_V1` | ZaloZns | Tiêu đề: `Phiếu cân {TicketNo} – {TraderDisplayName}` (≤ 65). Tham số: số phiếu, tên hàng, kg tịnh, đơn giá, thành tiền, giờ cân, link. | mẫu do Zalo duyệt, không đổi tự do |
| `WEIGHING_TICKET_V1` | SmsBrandname | `{Trader}: Phieu can {TicketNo} {Product} {NetKg}kg x {Price}d = {Total}d luc {HH:mm dd/MM}. Xem: {Link}` | 1 SMS GSM-7 = 160 ký tự; có dấu (UCS-2) = 70 ký tự. **Quyết định:** SMS gửi **không dấu** để giữ ≤ 160 ký tự/1 tin; nội dung ZNS và giấy có dấu. Quy định SMS brandname về có dấu/mẫu duyệt: (cần kiểm chứng) với nhà mạng/nhà cung cấp. |
| `WEIGHING_TICKET_AMEND_V1` | cả hai | Như trên + "Điều chỉnh lần {Revision}" | tương tự |
| `PRINT_TICKET_V1` | PrintOnly | Bố cục giấy 58/80 mm do P1-08 | |

Định dạng: tiền `1.250.000đ`, kg `1.234,5 kg` (03 §4 nguyên tắc 2), giờ `HH:mm dd/MM/yyyy`, múi giờ Asia/Ho_Chi_Minh. Hàm `TemplateRenderer` kiểm độ dài sau render và cắt tên hàng/tên thương lái trước khi cắt link. Ghi `TemplateVersion` vào outbox để tái hiện đúng nội dung đã gửi.

## 5. Luồng & trạng thái

```
[WeighingTicket created]  --(IDistributedEventBus/LocalEvent trong cùng UoW)-->  OutboxEnqueuer
      Pending --(job claim: Status=Sending, LockedUntil=now+2'))--> Sending
      Sending --success--> Sent
      Sending --Transient, Attempt<Max--> Pending (NextAttemptAt = backoff)
      Sending --Transient/Permanent, hết Max--> Failed --(còn kênh dự phòng+consent)--> outbox mới Pending
      Failed --(không còn kênh)--> DeadLetter
      Pending --(rút consent|phiếu huỷ)--> Cancelled
```

- **Enqueue:** handler `WeighingTicketCreatedEventHandler` chạy **trong cùng UoW** với việc tạo phiếu (transactional outbox). Không gọi mạng trong request cân. Lưu ý: nhân viên khác đang sửa `WeighingTicketAppService` (đề bài) nên spec chỉ yêu cầu phát domain event `WeighingTicketCreatedEto`, không quy định sửa AppService.
- **Job:** `NotificationDispatchWorker : AsyncPeriodicBackgroundWorkerBase` (chu kỳ 5 giây, `Volo.Abp.BackgroundWorkers`), claim bằng câu lệnh `UPDATE ... WHERE Status=Pending AND NextAttemptAt<=now ... FOR UPDATE SKIP LOCKED` (Postgres) nhằm chạy nhiều instance an toàn. Mỗi tenant xử lý trong `CurrentTenant.Change(tenantId)`. Trước khi gửi, kiểm lại consent (AC-08).
  - Phương án thay thế đã cân nhắc: `IBackgroundJobManager` (ABP, đã có gói `BackgroundJobs.EntityFrameworkCore` [code]) với `Enqueue` có delay. Ưu: ít code. Nhược: khó kiểm soát claim/idempotent, khó hiển thị trạng thái. **Khuyến nghị:** outbox table + worker, và dùng `IBackgroundJobManager` chỉ để "đánh thức" gửi sớm cho tin vừa tạo.
- **Backoff** (cấu hình, giá trị khởi điểm): lần 1 +15 s, 2 +1 phút, 3 +5 phút, 4 +30 phút, tối đa 5 lần/kênh; thêm jitter ±20%. `RetryAfter` của nhà cung cấp ưu tiên nếu có.
- **Phân loại lỗi:** `Permanent`/`InvalidRecipient`/`TemplateRejected` không thử lại cùng kênh, chuyển ngay kênh dự phòng. `QuotaExceeded` tạm dừng kênh của tenant, cảnh báo quản trị.
- **Idempotent phía nhà cung cấp:** gửi `IdempotencyKey`/`tracking_id` nếu nhà cung cấp hỗ trợ (cần kiểm chứng); nếu không, tránh gửi lại khi trạng thái không rõ: outbox kẹt `Sending` quá `LockedUntil` được chuyển về `Pending` và đánh dấu `PossiblyDuplicate` trong log (chấp nhận rủi ro gửi trùng 1 tin hơn là mất tin).
- **Giờ yên tĩnh** (tuỳ chọn): ngoài khung giờ thì chờ, trừ phiếu cân vừa tạo.

## 6. Case biên

1. Nông dân không có SĐT (cho phép trống, 04 §4.4 #3): chỉ `PrintOnly`; log `Skipped/InvalidRecipient`.
2. SĐT sai định dạng: chuẩn hoá về E.164 (`+84…`), sai thì `InvalidRecipient`, không thử lại.
3. Hai nhân viên cân cùng phiếu (client gửi lại): chặn bằng `ClientRequestId` (P0-05) và `IdempotencyKey` của outbox.
4. Phiếu bị xoá/huỷ trước khi gửi: `Cancelled`.
5. Nhà cung cấp chậm/treo: timeout 10 giây, circuit breaker theo tenant+kênh (mở sau 5 lỗi liên tiếp/1 phút, thử lại sau 1 phút).
6. Offline (P2-01): phiếu tạo ở client lúc mất mạng sẽ gửi khi đồng bộ; nội dung ghi giờ cân thực (`WeighedAt`), không phải giờ đồng bộ. Thêm "Đã cân lúc …" vào mẫu để khỏi gây hiểu nhầm.
7. Ảnh upload sau khi tin đã gửi: tin bổ sung "ảnh cân" (outbox `Revision` +1, chỉ khi tenant bật), không gửi trùng cả phiếu.
8. Ảnh quá lớn/không phải JPEG/PNG: từ chối 400, phiếu vẫn gửi không ảnh.
9. Hết hạn link ảnh: trang trả 410 với chữ "Link đã hết hạn, hãy hỏi thương lái".
10. Một SĐT dùng chung cho nhiều nông dân (vợ chồng): hợp lệ; consent theo `FarmerId`, không theo SĐT.
11. Tenant hết quota/không tiền ở nhà cung cấp: `QuotaExceeded`, chuyển kênh khác, báo quản trị.
12. Đổi múi giờ/DST: lưu UTC, hiển thị Asia/Ho_Chi_Minh.

## 7. Bảo mật & pháp lý

- Chỉ gửi khi có consent hiệu lực (P1-09, Luật 91/2025 + NĐ 356/2025 hiệu lực 01/01/2026, `00-verified-facts.md`). Đây là điều kiện cứng, kiểm ở enqueue và ở job.
- Giảm thiểu dữ liệu trong tin: không gửi CCCD, số tài khoản, địa chỉ, công nợ tổng. Công nợ chỉ xem qua link có token (P1-02).
- SĐT: mã hoá khi lưu (`RecipientEncrypted`) và che khi hiển thị; log chỉ có `RecipientHash`. `LastError`/`ProviderMessage` lọc số điện thoại bằng regex trước khi lưu.
- Bí mật nhà cung cấp: mã hoá, không log, không trả ra API; xoay khoá có quy trình.
- Gửi dữ liệu cho nhà cung cấp ZNS/SMS là chuyển dữ liệu cho bên xử lý thứ ba: cần điều khoản trong DPA của Arily–tenant và hợp đồng với nhà cung cấp. Nếu nhà cung cấp đặt máy chủ ngoài Việt Nam: (cần kiểm chứng) yêu cầu lưu/chuyển dữ liệu (04 §4.1, §4.4 #10).
- Link ảnh: token ngẫu nhiên, hết hạn (mặc định 72 giờ), không đoán được; không nhúng PII vào URL.
- SMS brandname/quảng cáo: tin phiếu cân là tin giao dịch; ranh giới giữa tin giao dịch và quảng cáo theo quy định viễn thông: (cần kiểm chứng). Không dùng kênh này để gửi khuyến mãi.
- Quyền: chỉ người có `Notifications.Resend` mới gửi lại thủ công; chặn spam (tối đa 5 lần gửi lại/phiếu/ngày, rate limit theo tenant).
- Audit: bật ABP Auditing cho thao tác đổi cấu hình kênh và gửi lại.

## 8. Test cần viết

Đơn vị (`test/Arily.Domain.Tests/Notifications/`):
1. `OutboxEnqueuer` tạo đúng 1 dòng với `IdempotencyKey` đúng; gọi lại không tạo trùng (AC-06).
2. Không consent → không có outbox ngoài `PrintOnly` (AC-07).
3. `TemplateRenderer`: ZNS tiêu đề ≤ 65 ký tự, SMS ≤ 160 ký tự không dấu với tên dài; định dạng tiền/kg đúng dấu chấm/phẩy.
4. Backoff: chuỗi `NextAttemptAt` tăng, có trần, `RetryAfter` được ưu tiên.
5. Bảng chuyển trạng thái: mọi chuyển hợp lệ/không hợp lệ.

Tích hợp (`test/Arily.EntityFrameworkCore.Tests/`):
6. Worker với `FakeSender` trả Transient 2 lần rồi Success → `AttemptCount=3`, 3 dòng log (AC-02, AC-03).
7. Hết lượt kênh ZNS → tạo outbox SMS (AC-04); hết mọi kênh → `DeadLetter` (AC-05).
8. 2 worker song song không gửi trùng cùng 1 outbox (`SKIP LOCKED`).
9. Rút consent giữa lúc `Pending` → `Cancelled` (AC-08).
10. Tenant A không thấy outbox/log/ảnh của tenant B.
11. Upload ảnh: từ chối file giả mạo đuôi `.jpg`, file > 2 MB; blob nằm đúng container tenant.
12. Contract test cho từng `INotificationSender` bằng server giả (WireMock hoặc `HttpMessageHandler` giả), không gọi nhà cung cấp thật trong CI.

## 9. Ước lượng

**L** (khoảng 3–4 tuần dev): outbox + worker + log (M), 2 sender thật + tài khoản/duyệt mẫu ZNS (phụ thuộc bên ngoài, thường chiếm thời gian chờ), ảnh BlobStoring/MinIO (S–M), cấu hình tenant (S). Thời gian Zalo duyệt mẫu ZNS: (cần kiểm chứng), nên nộp sớm.

## 10. Phụ thuộc

- **P1-09** (consent) chặn việc gửi thật; có thể dựng trước với `FakeConsentChecker`.
- **P1-02** cung cấp cơ chế token/link (dùng chung).
- **P0-05** (`ClientRequestId`) cho chống tạo phiếu trùng.
- Quyết định kênh gửi và nhà cung cấp ZNS/SMS (roadmap mục 6) và đăng ký Zalo OA đã xác thực (`00-verified-facts.md`).
- Gói `Volo.Abp.BlobStoring(.Minio)`; MinIO triển khai ở môi trường chạy.
- P1-06 nếu phiếu hiển thị tạp chất/độ ẩm (mẫu v2).
- P1-08 chia sẻ `TemplateRenderer` phần số liệu để phiếu giấy và phiếu điện tử khớp nhau.
