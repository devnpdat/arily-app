# P1-09 – Consent, che PII, mã hoá trường nhạy cảm, quyền dữ liệu cá nhân

Nguồn: `05-roadmap.md` P1-09; `04-compliance.md` §4.4 (14 yêu cầu); `00-verified-facts.md` (Luật 91/2025/QH15, NĐ 356/2025/NĐ-CP, hiệu lực 01/01/2026).
Nhãn: **[code]** thấy trong repo, **[suy luận]**, **(cần kiểm chứng)**.
Mức pháp lý: spec này là thiết kế kỹ thuật, không phải tư vấn pháp lý. Mọi điều khoản cụ thể của Luật/NĐ phải được luật sư đối chiếu trước khi chạy thật.

## 1. Mục tiêu & persona

- **Mục tiêu:** (a) ghi nhận đồng ý của nông dân theo từng mục đích và kênh, có phiên bản văn bản, thu hồi được; (b) không gửi Zalo/SMS khi chưa có consent; (c) che SĐT/CCCD ở UI/log; (d) mã hoá trường nhạy cảm khi lưu; (e) hỗ trợ quyền xem, xuất, xoá/ẩn danh.
- **Persona:** thương lái/nhân viên (thu consent tại điểm cân nhanh, không phiền), nông dân (hiểu mình đồng ý gì, rút dễ), quản trị tenant (xem ai đã consent, xử lý yêu cầu quyền), DPO/chủ Arily (chứng minh tuân thủ).
- **Vai trò pháp lý (cần kiểm chứng):** tenant (thương lái) thường là bên kiểm soát dữ liệu, Arily là bên xử lý; cần DPA giữa hai bên (04 §4.4).
- **Ngoài phạm vi:** văn bản chính sách quyền riêng tư (luật sư soạn), DPIA đầy đủ (chỉ liệt kê đầu việc), xử lý dữ liệu trẻ em.

## 2. Hiện trạng trong code

- `Farmer` không có CCCD/ngân hàng; có SĐT, địa chỉ, `ReputationScore` [code: `src/Arily.Domain/Crm/Farmer.cs`]. Tệp chưa đọc lại dòng cụ thể trong phiên này: dev xác nhận.
- **KHÔNG THẤY** entity consent, **KHÔNG THẤY** cơ chế mã hoá cột, **KHÔNG THẤY** che SĐT trong DTO.
- Đã có `Volo.Abp.Caching.StackExchangeRedis` và `BackgroundJobs.EntityFrameworkCore` [code: csproj, theo ghi chú ở P1-01/02].

## 3. User story & tiêu chí chấp nhận

| ID | Story | AC |
|---|---|---|
| US-01 | Thu consent | **AC-01** Given nông dân mới/cũ, When nhân viên ghi consent cho mục đích `TicketNotification`/`DebtView`/`PaymentQr`/`Marketing`, Then tạo `ConsentRecord` với: mục đích, kênh, `PolicyVersion`, `CollectedVia` (Paper/InApp/Link/Verbal), `GrantedAt`, người thu; không được ghi gộp nhiều mục đích bằng 1 ô tick. |
| | | **AC-02** Given consent bằng lời hoặc giấy, When ghi, Then bắt buộc đính kèm bằng chứng (ảnh phiếu ký hoặc chọn "nông dân đồng ý trực tiếp" + ghi chú) vì bằng chứng tự khai của nhân viên yếu hơn (cần kiểm chứng giá trị chứng cứ). |
| US-02 | Chưa consent thì không gửi | **AC-03** Given không có consent hiệu lực cho (mục đích, kênh), When hệ thống định gửi Zalo/SMS hoặc cấp link, Then bị chặn, ghi log lý do. Kiểm tra qua một cổng duy nhất `IConsentChecker`. |
| US-03 | Rút consent | **AC-04** Given nông dân rút (qua nhân viên hoặc link), When lưu `WithdrawnAt`, Then outbox `Pending` bị huỷ (P1-01 AC-08), link công nợ bị thu hồi (P1-02), không gửi từ lúc đó; rút dễ như cho (mỗi 1–2 bước). |
| | | **AC-05** Given đã rút, When cần gửi lại, Then phải có consent mới (bản ghi mới, không sửa bản cũ). |
| US-04 | Phiên bản văn bản | **AC-06** Given `PolicyVersion` mới có thay đổi mục đích/kênh, When phát hành, Then consent bản cũ vẫn hiệu lực cho đúng mục đích cũ; mục đích mới cần consent mới. |
| US-05 | Che PII | **AC-07** Given người dùng không có quyền `ViewFullPhone`, When xem danh sách/chi tiết/log/export, Then SĐT hiện `090****123`, CCCD hiện `*****1234` (4 số cuối nếu cần). |
| | | **AC-08** Given người có `ViewFullPhone`, When xem đầy đủ, Then ghi `PiiAccessLog` (ai, nông dân nào, trường nào, lý do chọn từ danh sách). |
| US-06 | Mã hoá | **AC-09** Given lưu CCCD/số tài khoản/SĐT nhạy cảm, When ghi DB, Then cột chứa bản mã (AES-256-GCM), có cột blind index HMAC để tìm SĐT chính xác; không lưu bản rõ. Dump DB không đọc được SĐT/CCCD. |
| US-07 | Quyền của chủ thể | **AC-10** Given yêu cầu xem/xuất dữ liệu của nông dân, When quản trị tenant thực hiện, Then xuất được gói (JSON/PDF) trong ≤ 72 giờ làm việc (mục tiêu nội bộ, thời hạn pháp định cần kiểm chứng), ghi `DataSubjectRequest`. |
| | | **AC-11** Given yêu cầu xoá, When xử lý, Then thực hiện **ẩn danh hoá** (xoá/ghi đè tên, SĐT, địa chỉ, CCCD, ghi chú tự do; giữ mã nội bộ, số liệu cân/tiền cho chứng từ kế toán), không xoá cứng sổ cái; từ chối phần xoá mà luật bắt buộc lưu và báo rõ lý do. |
| US-08 | Báo cáo | **AC-12** Given quản trị, When mở báo cáo, Then thấy % nông dân có consent theo mục đích/kênh, consent sắp cần làm mới (nếu tenant đặt hạn), yêu cầu quyền đang mở và quá hạn. |
| US-09 | Sự cố | **AC-13** Given nghi ngờ lộ dữ liệu, When quản trị mở sự cố, Then có mẫu ghi nhận (thời điểm phát hiện, phạm vi, biện pháp), cờ nhắc nghĩa vụ báo cáo cơ quan chức năng trong thời hạn luật định (thời hạn cụ thể: cần kiểm chứng). |

## 4. Thiết kế dữ liệu

Quy ước: `IMultiTenant`, audit, Postgres, enum ở `src/Arily.Domain.Shared/Enums/`.

### 4.1 Enum

```csharp
public enum ConsentPurpose { TicketNotification = 1, DebtView = 2, PaymentQr = 3, Marketing = 4, PriceAlert = 5, DisputeUpdates = 6 }
public enum ConsentChannel { Any = 0, ZaloZns = 1, SmsBrandname = 2, WebLink = 3, InApp = 4 }
public enum ConsentCollectedVia { Paper = 1, InApp = 2, Link = 3, Verbal = 4, Import = 5 }
public enum DataSubjectRequestType { Access = 1, Export = 2, Rectify = 3, Erase = 4, Restrict = 5, WithdrawConsent = 6 }
public enum DataSubjectRequestStatus { Received = 0, InProgress = 1, Completed = 2, Rejected = 3 }
```

### 4.2 `ConsentRecord` (bảng `AppConsentRecords`, chỉ thêm, ít cập nhật)

| Trường | Kiểu | Ghi chú |
|---|---|---|
| Id | Guid | |
| TenantId | Guid? | |
| FarmerId | Guid | |
| Purpose / Channel | int / int | |
| PolicyVersionId | Guid | → `PrivacyPolicyVersion` |
| CollectedVia | int | |
| GrantedAt | timestamptz | giờ nông dân đồng ý (có thể trước giờ nhập, dùng `RecordedAt`) |
| RecordedAt / RecordedByUserId | timestamptz / Guid | |
| EvidenceBlobName | varchar(200)? | ảnh phiếu ký (BlobStoring, như P1-01 §3.6) |
| EvidenceNote | varchar(300)? | |
| WithdrawnAt / WithdrawnVia / WithdrawnByUserId | timestamptz? / int? / Guid? | |
| ExpiresAt | timestamptz? | tuỳ chọn, tenant đặt |

Hiệu lực: `WithdrawnAt IS NULL AND (ExpiresAt IS NULL OR ExpiresAt > now)`. Index: `(TenantId, FarmerId, Purpose, Channel)`, partial `WHERE WithdrawnAt IS NULL`. Quy tắc: tối đa 1 bản hiệu lực cho mỗi (nông dân, mục đích, kênh); ghi mới khi đã có thì trả bản cũ (idempotent).
Gợi ý của 04 §4.4 gọi entity này là `PersonalDataConsent`; spec dùng tên `ConsentRecord`, đồng nhất theo giao việc.

### 4.3 `PrivacyPolicyVersion`

`Id, TenantId?, VersionNo (int), Title, ContentHash (SHA-256 của nội dung), ContentBlobName hoặc ContentText (text), PublishedAt, PurposesJson (mục đích kèm văn bản hiển thị), IsCurrent`. Dùng `TenantId` null cho bản chuẩn của Arily, tenant có thể có bản riêng. Văn bản gốc do luật sư soạn.

### 4.4 `PiiAccessLog` (chỉ thêm)

`Id, TenantId, UserId, FarmerId, Field (Phone/Cccd/BankAccount/Address), Reason (varchar 100), AccessedAt, ClientIpHash`. Giữ ≥ 12 tháng (cần kiểm chứng).

### 4.5 `DataSubjectRequest`

`Id, TenantId, FarmerId, Type, Status, ReceivedAt, DueAt, CompletedAt?, HandledByUserId?, ResultNote (varchar 500)?, ExportBlobName?`. `DueAt` mặc định `ReceivedAt + 72h` làm việc (nội bộ; thời hạn pháp định cần kiểm chứng).

### 4.6 `Farmer` bổ sung

Thêm vào `Farmer` (migration, người đang sửa Domain cần được báo trước): `PhoneEncrypted (text)`, `PhoneHash (varchar 64)`, `PhoneLast4 (varchar 4)`, `IdNumberEncrypted (text)?`, `IdNumberHash (varchar 64)?`, `IsAnonymized (bool)`, `AnonymizedAt (timestamptz?)`. Giai đoạn chuyển tiếp: giữ cột `PhoneNumber` hiện có, ghi song song, sau đó backfill rồi bỏ (hai bước migration, có sao lưu trước). **KHÔNG THẤY** tên cột chính xác của SĐT trong phạm vi đã đọc lại; dev kiểm `Farmer.cs`.

### 4.7 Mã hoá và blind index (§3.5 mà P1-01/P1-02 tham chiếu)

Mục này là "§3.5" theo tham chiếu của P1-01/P1-02: các spec đó trỏ về đây là "Mã hoá".

- **Thuật toán:** AES-256-GCM, nonce 12 byte ngẫu nhiên mỗi lần mã hoá, lưu `v1:{keyId}:{nonce}:{ciphertext}:{tag}` (Base64Url). `keyId` cho phép xoay khoá.
- **Lựa chọn triển khai (so sánh):**
  1. ABP `IStringEncryptionService`: có sẵn, nhưng mặc định dùng AES-CBC với passphrase/salt cấu hình (**cần kiểm chứng** thuật toán/tham số ở ABP 9.2.0), không có AEAD, không có `keyId`. Chấp nhận cho bí mật cấu hình (ZNS credentials, P1-01), không khuyến nghị cho PII khối lượng lớn.
  2. **EF Core `ValueConverter` + dịch vụ `IFieldEncryptor` tự viết dùng `System.Security.Cryptography.AesGcm` (khuyến nghị cho PII):** trong suốt với code ứng dụng, có `keyId`, AEAD chống sửa. Nhược: không `WHERE`/`ORDER BY` trên cột mã hoá, dùng blind index thay thế.
  3. Mã hoá cột ở DB (pgcrypto/TDE): nhẹ nhưng khoá nằm gần dữ liệu, không giảm rủi ro lộ qua ứng dụng. Chỉ bổ sung, không thay thế.
- **Blind index:** `HMAC-SHA256(normalizedPhoneE164, indexKey)` cột `PhoneHash`; khoá index tách khỏi khoá mã hoá. Chỉ tìm khớp chính xác. Không tìm theo tiền tố; tìm theo 4 số cuối dùng `PhoneLast4` kèm lọc khác.
- **Quản lý khoá:** khoá không nằm trong code/`appsettings` commit; lấy từ biến môi trường hoặc kho bí mật (Vault/KMS, nhà cung cấp chưa chốt); xoay khoá: thêm `keyId` mới, job re-encrypt nền theo lô; giữ khoá cũ để giải mã đến khi xong.
- **Hiệu năng:** giải mã khi hiển thị danh sách ≤ 100 dòng chấp nhận được (AES-GCM nhanh); không giải mã hàng loạt khi export lớn mà không có quyền và log.

### 4.8 Che dữ liệu (`PiiMasker`)

| Trường | Quy tắc | Ví dụ |
|---|---|---|
| SĐT VN | giữ 3 số đầu + 3 số cuối | `090****123` |
| SĐT quốc tế | giữ mã vùng + 3 số cuối | `+85****123` |
| CCCD | chỉ 4 số cuối | `********1234` |
| Tài khoản | 4 số cuối | `****5678` |
| Tên (cho link P1-02) | "Bác {Họ} {Tên đệm viết tắt}." | `Bác Nguyễn V.` |

Che áp dụng ở tầng mapping DTO mặc định (opt-out bằng quyền), kể cả log, export CSV/Excel, báo cáo. Log ứng dụng (Serilog): destructuring policy che SĐT/CCCD bằng regex làm lưới an toàn thứ hai.

## 5. API

### 5.1 Permission mới

```
Arily.Consents                 (Default: xem)
Arily.Consents.Record          (ghi consent)
Arily.Consents.Withdraw        (ghi rút consent)
Arily.PrivacyPolicies          (Default / Manage)
Arily.DataSubjectRequests      (Default / Handle)
Arily.Pii.ViewFullPhone        (xem SĐT đầy đủ)
Arily.Pii.ViewIdNumber         (xem CCCD)
Arily.Pii.Export               (xuất có PII)
```

`ArilyFarmerAccessLinks.ViewFullPhone` ở P1-02 đổi thành dùng `Arily.Pii.ViewFullPhone` để một nguồn quyền (cập nhật khi viết code).

### 5.2 Endpoint

| Method + route | Quyền | Mô tả |
|---|---|---|
| `GET api/app/farmers/{id}/consents` | `Consents` | Danh sách + trạng thái hiệu lực. |
| `POST api/app/farmers/{id}/consents` | `Consents.Record` | `RecordConsentInput { Purpose, Channel, PolicyVersionId, CollectedVia, GrantedAt, EvidenceNote, Guid ClientRequestId }` + upload bằng chứng riêng. |
| `POST api/app/consents/{id}/withdraw` | `Consents.Withdraw` | `{ Via, Reason? }`. |
| `GET api/app/consents/summary` | `Consents` | Báo cáo AC-12. |
| `GET/POST api/app/privacy-policy-versions` | `PrivacyPolicies` | Quản lý phiên bản. |
| `GET api/app/farmers/{id}/phone-full` | `Pii.ViewFullPhone` | Query `reason=`; ghi `PiiAccessLog`. |
| `POST api/app/data-subject-requests` | `DataSubjectRequests.Handle` | Tạo, theo dõi. |
| `POST api/app/data-subject-requests/{id}/execute` | `.Handle` | Xuất hoặc ẩn danh hoá, bắt buộc xác nhận 2 bước. |
| `GET /f/{token}/consent/withdraw` | ẩn danh | Nông dân rút consent từ link (dùng cơ chế P1-02). |

### 5.3 Dịch vụ miền

```csharp
public interface IConsentChecker {
  Task<bool> HasValidAsync(Guid farmerId, ConsentPurpose purpose, ConsentChannel channel, CancellationToken ct = default);
  Task<ConsentDecision> DecideAsync(Guid farmerId, ConsentPurpose purpose, ConsentChannel channel, CancellationToken ct = default); // Allowed/Denied + lý do
}
public interface IFieldEncryptor { string Encrypt(string plain, string purpose); string Decrypt(string cipher, string purpose); string Hash(string normalized, string indexPurpose); }
public interface IFarmerAnonymizer { Task AnonymizeAsync(Guid farmerId, Guid requestId, CancellationToken ct = default); }
```

`IConsentChecker` đọc cache Redis TTL ≤ 60 giây (key không chứa PII thô); sự kiện rút consent xoá cache ngay (đồng bộ với P1-02 AC-06).

## 6. Luồng & trạng thái

- Consent: `(chưa có) → Granted → Withdrawn` (không quay lại; consent mới = bản ghi mới). `Expired` suy ra từ `ExpiresAt`.
- Yêu cầu quyền: `Received → InProgress → Completed | Rejected`.
- Ẩn danh hoá (`Erase`): trong 1 UoW: (1) kiểm điều kiện (không có đơn mở/công nợ còn nợ chưa xử lý, nếu có cảnh báo, cho phép hoặc từ chối theo quy tắc tenant); (2) rút mọi consent; (3) thu hồi link, huỷ outbox; (4) ghi đè `Name/Phone*/Address/IdNumber*/Note` bằng giá trị chuẩn ("Đã ẩn danh #xxxx"); (5) xoá ảnh bằng chứng consent & ảnh cân nếu không còn nghĩa vụ lưu (cần kiểm chứng); (6) đặt `IsAnonymized`; (7) ghi `DataSubjectRequest` kết quả. Không xoá `FarmerDebtLedger`, `WeighingTicket`, `PurchaseOrder`: giữ cho kế toán (khoảng 10 năm, 04 §4.4, cần kiểm chứng).
- Backup: dữ liệu đã ẩn danh vẫn còn trong backup đến khi backup luân chuyển; ghi rõ trong chính sách, có quy trình xoá lại khi khôi phục từ backup.

### 6.1 Ngoại lệ anonymize

`DataSubjectAppService.AnonymizeAsync` ghi đè Farmer, FarmerGarden (kể cả bản đã xoá mềm), EvidenceNote của consent, tài khoản ngân hàng, snapshot tài khoản trên payment intent, link, outbox, nhật ký canh tác và tên/địa chỉ người bán trên `PurchaseStatementLine` (kể cả bảng kê đã khoá). Số lượng, giá và tiền được giữ nguyên.

Các cột văn bản tự do sau **không** được tự động xoá vì ghi chú nghiệp vụ cần cho đối soát (W-18 #4d). Vận hành phải rà tay sau mỗi lần ẩn danh và sửa nội dung nếu có tên, SĐT, địa chỉ hoặc số CCCD của người được ẩn danh:

- `PurchaseOrder.Note`, `PurchaseOrderDetail.Note`, `WeighingTicket.Note`, `PurchaseAdvance.Note`
- `FarmerPayment.Note`, `FarmerPayment.BankReference`, `FarmerDebtLedger.Note`
- `Lot.Note`, `LossAdjustmentOrder.Note`
- `PriceCommitment.Note`, `HarvestForecast.Note`
- Ghi chú khiếu nại (`Dispute.FarmerNote`, `Dispute.ResolutionNote`, `DisputeEvent.Note`)

Lịch sử entity (AbpEntityPropertyChanges) ghi trước ngày áp `[DisableAuditing]` cho cột PII mã hoá vẫn có thể chứa bản rõ; cần dọn riêng.

## 7. Case biên

1. Nông dân không có SĐT: không cần consent kênh số; chỉ `PrintOnly`.
2. Hai nông dân dùng chung SĐT: consent theo `FarmerId` (P1-01 §6.10). `PhoneHash` không unique.
3. SĐT đổi: consent kênh số gắn với SĐT lúc ghi; đổi SĐT → hỏi lại/xác nhận (đề xuất, chủ dự án chốt). Link cũ P1-02 bị từ chối theo `OtpPhoneHash`.
4. Consent bằng lời bị nông dân phủ nhận: bằng chứng yếu; ưu tiên Link/InApp có giờ và bản ghi; không dùng Verbal cho `Marketing`.
5. Consent nhập hàng loạt từ giấy (Import): cần ảnh quét phiếu ký, đánh dấu `CollectedVia=Import`, nhân viên chịu trách nhiệm; kiểm ngẫu nhiên.
6. Người dưới 18 hoặc mất năng lực hành vi: ngoài phạm vi, nếu gặp thì cần người đại diện (cần kiểm chứng).
7. Rút consent trong lúc có tin đang `Sending`: chấp nhận tin đã đi, chặn các tin sau.
8. Yêu cầu xoá nhưng còn nợ: không ẩn danh hoá công nợ; chỉ ẩn danh phần không bắt buộc, thông báo lý do.
9. Backfill dữ liệu SĐT cũ mã hoá: chạy theo lô trong job, có thể dừng/tiếp tục, idempotent (bỏ qua dòng có `PhoneEncrypted`).
10. Mất khoá mã hoá: không giải mã được; cần quy trình sao lưu khoá riêng (offline), thử khôi phục định kỳ.
11. Nhập hàng loạt Excel (P1-10) chứa SĐT: mã hoá ngay khi ghi, không lưu file gốc quá thời hạn.
12. Che trong tìm kiếm: người dùng gõ SĐT đầy đủ vẫn tìm được qua `PhoneHash`, kết quả hiển thị che.

## 8. Bảo mật & pháp lý

- Căn cứ: Luật Bảo vệ dữ liệu cá nhân 91/2025/QH15 và NĐ 356/2025/NĐ-CP, hiệu lực 01/01/2026 (`00-verified-facts.md`). Chi tiết điều khoản cụ thể (định nghĩa dữ liệu nhạy cảm, nội dung bắt buộc của consent, thời hạn phản hồi quyền, báo cáo sự cố, đánh giá tác động, chuyển dữ liệu ra nước ngoài, điều khoản chuyển tiếp/ân hạn): **(cần kiểm chứng)** với văn bản gốc. Ghi chú nguồn cũ: ân hạn Điều 41 chỉ có 1 nguồn; **không dựa vào ân hạn** khi lên kế hoạch.
- Nguyên tắc thiết kế: tối thiểu hoá dữ liệu (chỉ thu SĐT nếu cần gửi); mục đích rõ, tách riêng; tự nguyện (không bắt consent `Marketing` làm điều kiện dùng dịch vụ); dễ rút; ghi chứng cứ.
- Dữ liệu vị trí, ảnh khuôn mặt, tài khoản ngân hàng có thể thuộc nhóm nhạy cảm/giám sát chặt (04 §4.3, cần kiểm chứng). Không thu vị trí nếu chưa cần (liên quan P1-01 EXIF).
- Nhật ký: ABP Auditing bật cho `Farmer`, `ConsentRecord`; không ghi giá trị PII vào audit log (cấu hình ignore property).
- Đánh giá tác động (DPIA) và hồ sơ xử lý: ngoài code, ghi vào danh sách đầu việc pháp lý (04 §4.4); chưa đủ thông tin để mô tả ở đây.
- Chuyển dữ liệu ra nước ngoài: MinIO/Postgres/Redis phải ở hạ tầng đã chọn; nhà cung cấp ZNS/SMS/OTP: (cần kiểm chứng) vị trí máy chủ.
- Tách vai trò: người có `Consents.Record` không nhất thiết có `Pii.Export`; xuất file có PII cần `Pii.Export` và ghi log.

## 9. Test cần viết

Đơn vị:
1. `ConsentRecord`: hiệu lực (Withdrawn, Expires), không sửa bản đã rút, chỉ 1 bản hiệu lực/(nông dân, mục đích, kênh).
2. `PiiMasker`: SĐT VN/quốc tế, CCCD, tên 1 từ/có dấu, null/rỗng.
3. `FieldEncryptor`: mã hoá/giải mã khứ hồi, nonce khác nhau mỗi lần, sửa 1 byte bản mã → giải mã lỗi (AEAD), xoay `keyId`.
4. `Hash`: cùng SĐT chuẩn hoá `0901234567` và `+84901234567` cho cùng blind index.

Tích hợp:
5. `IConsentChecker` chặn gửi khi thiếu consent và cho phép khi có; rút consent có hiệu lực ngay dù có cache (AC-03, AC-04).
6. Rút consent → outbox `Pending` thành `Cancelled`, link bị thu hồi (liên kết P1-01/P1-02).
7. Dump bảng `Farmers` không chứa SĐT/CCCD rõ (kiểm trực tiếp cột DB) (AC-09).
8. Che SĐT ở mọi DTO danh sách/chi tiết/export khi thiếu quyền; có quyền thì ghi `PiiAccessLog` (AC-07, AC-08).
9. Ẩn danh hoá: trường PII bị ghi đè, sổ công nợ/phiếu cân nguyên vẹn, link bị thu hồi, consent bị rút (AC-11).
10. Tenant A không đọc/ghi được consent, log, yêu cầu của tenant B.
11. Migration backfill idempotent, chạy 2 lần cho cùng kết quả.
12. Log ứng dụng không chứa SĐT (test regex trên đầu ra log của một luồng gửi tin).

## 10. Ước lượng

**L** (khoảng 3–4 tuần): consent + checker + UI ghi/rút (M), che PII xuyên DTO/log (M), mã hoá trường + blind index + backfill + xoay khoá (M–L, rủi ro cao ở migration), quyền chủ thể + ẩn danh hoá (M), kiểm thử (M). Không tính soạn văn bản pháp lý và DPIA.

## 11. Phụ thuộc

- **Làm trước hoặc song song P1-01 và P1-02** (hai spec này gọi `IConsentChecker`; có thể dùng `FakeConsentChecker` tạm).
- P1-11 (bảo mật chung, quản lý khoá/bí mật, TTL cache).
- P0-03/P0-04: sổ cái và thanh toán giữ nguyên khi ẩn danh hoá.
- Người đang sửa `Farmer`/Domain: phải báo trước vì thêm cột và migration hai bước.
- Quyết định chủ dự án/luật sư: văn bản chính sách, thời hạn lưu, kho khoá (Vault/KMS), có dùng consent hết hạn không.
- Ghi chú liên spec: P1-01 §3.5/§3.4 dùng `IStringEncryptionService` cho bí mật nhà cung cấp (được); PII nông dân dùng `IFieldEncryptor` ở mục 4.7.
