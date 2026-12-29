# P1-04 – VietQR + biên nhận (bản nhẹ, không giữ/chi hộ tiền)

Nguồn: `05-roadmap.md` P1-04; `03-farmer-value.md` F3; `04-compliance.md` §3 (thanh toán không tiền mặt, ranh giới không giữ/chi hộ tiền).
Nhãn: **[code]** thấy trong repo, **[suy luận]**, **(cần kiểm chứng)**.
Tiêu chí roadmap: QR đúng TK tenant; xác nhận nhận tiền tạo `Payment`; biên nhận gửi nông dân; không có luồng tiền qua Arily.

## 1. Mục tiêu & persona

- **Mục tiêu:** khi thương lái trả tiền chuyển khoản, app sinh mã VietQR chứa TK ngân hàng của nông dân (hoặc của tenant, xem §4.4), số tiền, nội dung = mã phiếu/đơn. Thương lái chuyển bằng app ngân hàng của họ, rồi xác nhận thủ công trên Arily. Arily tạo `FarmerPayment` + bút toán sổ công nợ và biên nhận gửi nông dân.
- **Ranh giới:** Arily **không** nhận, giữ, chuyển tiền hộ, không gọi API ngân hàng để chi. Chỉ sinh chuỗi QR và ghi nhận. Đối soát là thủ công (bước tự động hoá để P2, cần cổng/ngân hàng cấp phép: ngoài phạm vi).
- **Persona:** thương lái (trả nhiều người mỗi ngày, ngại gõ số TK), nông dân (muốn biên nhận rõ), kế toán tenant (đối soát).
- **Ngoài phạm vi:** webhook ngân hàng, tự đối soát sao kê, QR nhận tiền từ nông dân (hoàn ứng), ví điện tử.

## 2. Hiện trạng trong code

- `FarmerPayment` đã có: `FarmerId`, `PurchaseOrderId?`, `Amount` (làm tròn VND, > 0), `PaymentMethod`, `PaidAt`, `BankReference` (≤100), `Note` (≤500), `ClientRequestId` [code: `src/Arily.Domain/Finance/FarmerPayment.cs:10-62`].
- Enum `PaymentMethod { Cash=1, BankTransfer=2, VietQr=3, EWallet=4, Other=99 }` đã có, gồm `VietQr` [code: `src/Arily.Domain.Shared/Enums/PaymentMethod.cs:4-11`]. Hai file này nằm trong working tree chưa commit (do nhân viên khác đang làm, `git status`: `?? FarmerPaymentAppService.cs`, `?? .../FarmerPayments/`): spec này **bổ sung**, không viết lại.
- DTO tạo: `CreateFarmerPaymentDto` đã có `ClientRequestId` [code: `.../FarmerPayments/CreateFarmerPaymentDto.cs:7-34`].
- `PurchaseAdvance.PaymentMethod` vẫn là `string` (HasMaxLength 50) [code: `PurchaseAdvance.cs:16`, `ArilyDbContextModelBuilderExtensions.cs:192`]: lệch với enum; cần thống nhất (P0-04) trước khi dùng QR cho tạm ứng.
- **KHÔNG THẤY:** TK ngân hàng của `Farmer` hoặc tenant; sinh QR; biên nhận; trạng thái "chờ xác nhận". `Farmer` không có bank [code: `Farmer.cs`, theo tóm tắt đã đọc].
- Chưa kiểm được `FarmerPaymentAppService` có logic gì ngoài tạo (file mới, chưa đọc): dev đọc trước khi code.

## 3. User story & tiêu chí chấp nhận

| ID | Story | AC |
|---|---|---|
| US-01 | Lưu TK nhận tiền | **AC-01** Given nông dân đồng ý (consent `PaymentQr`, P1-09), When nhập TK (mã ngân hàng, số TK, tên chủ TK), Then lưu mã hoá, hiển thị che `****5678`; kiểm tra mã ngân hàng thuộc danh mục. |
| US-02 | Sinh QR | **AC-02** Given đơn/phiếu còn nợ và nông dân có TK, When thương lái bấm "Trả bằng QR" nhập số tiền ≤ còn nợ, Then app hiện QR chứa đúng số TK nông dân, số tiền, nội dung = mã `PaymentRef` ngắn (§4.3). |
| | | **AC-03** Given số tiền ≤ 0, > còn nợ (trừ khi cho phép trả trước, cấu hình), hoặc không có TK, When sinh QR, Then từ chối với lỗi rõ. |
| | | **AC-04** Given cùng `ClientRequestId`, When sinh QR lần 2, Then trả cùng lệnh thanh toán, không tạo mới. |
| US-03 | Xác nhận đã chuyển | **AC-05** Given lệnh `Pending`, When thương lái bấm "Đã chuyển" (kèm mã giao dịch ngân hàng tuỳ chọn, ảnh biên lai chuyển tiền tuỳ chọn), Then `Confirmed` và tạo `FarmerPayment` (`PaymentMethod=VietQr`) + bút toán công nợ loại Payment trong cùng UoW; chỉ 1 lần. |
| | | **AC-06** Given lệnh đã `Confirmed`, When bấm lại hoặc gửi lại, Then không tạo `FarmerPayment` thứ hai (idempotent). |
| US-04 | Huỷ / hết hạn | **AC-07** Given lệnh `Pending` quá hạn (mặc định gợi ý 24 giờ, cần thử với tenant) hoặc thương lái bấm huỷ, Then `Expired/Cancelled`, không sinh tiền. |
| US-05 | Biên nhận | **AC-08** Given `Confirmed`, When tạo xong, Then sinh biên nhận `PaymentReceipt` số `BN-{yyyy}-{seq}`: ngày, người trả, người nhận, số tiền, hình thức, nội dung, dư nợ sau thanh toán; hiện/in/gửi qua P1-01 (có consent). |
| | | **AC-09** Given nông dân mở link (P1-02), When xem, Then thấy danh sách biên nhận và dư nợ mới. |
| US-06 | Đối soát | **AC-10** Given kế toán, When lọc "Chưa đối soát", Then đánh dấu từng khoản đã khớp sao kê (`ReconciledAt`, người làm); báo cáo chênh lệch số khoản chưa đối soát quá N ngày. |
| US-07 | Đối chiếu ngưỡng | **AC-11** Given tổng trả tiền mặt trong 1 giao dịch/phiếu vượt ngưỡng cấu hình (tham chiếu 04 §3: ngưỡng 20 triệu, cần kiểm chứng), When chọn `Cash`, Then cảnh báo "nên chuyển khoản" và ghi cờ; không chặn cứng (chủ dự án chốt). |
| US-08 | Chọn đúng người | **AC-12** Given tên chủ TK khác tên nông dân, When lưu TK, Then cảnh báo xác nhận (tránh trả nhầm); ghi `AccountHolderName`. |

## 4. Thiết kế dữ liệu

Quy ước: `IMultiTenant`, audit, Postgres, tiền `decimal(18,0)`, enum ở `Arily.Domain.Shared/Enums`.

### 4.1 Enum

```csharp
// PaymentMethod đã có (giữ nguyên giá trị). Đề xuất đổi PurchaseAdvance.PaymentMethod từ string sang enum này (P0-04).
public enum PaymentIntentStatus { Pending = 0, Confirmed = 1, Cancelled = 2, Expired = 3 }
```

### 4.2 `FarmerBankAccount` (bảng `AppFarmerBankAccounts`)

| Trường | Kiểu | Ghi chú |
|---|---|---|
| Id, TenantId, FarmerId | | |
| BankBin | varchar(6) | mã BIN theo danh mục ngân hàng (nguồn danh mục: NAPAS/NHNN, **cần kiểm chứng**) |
| AccountNumberEncrypted | text | AES-GCM, P1-09 §4.7 |
| AccountNumberLast4 | varchar(4) | |
| AccountHolderName | varchar(100) | in hoa không dấu theo yêu cầu QR (cần kiểm chứng) |
| IsDefault | bool | chỉ 1 mặc định/nông dân |
| IsActive | bool | |
Index `(TenantId, FarmerId)`, partial unique `(TenantId, FarmerId) WHERE IsDefault`.

### 4.3 `FarmerPaymentIntent` (bảng `AppFarmerPaymentIntents`) – lệnh trả bằng QR

| Trường | Kiểu | Ghi chú |
|---|---|---|
| Id, TenantId | | |
| FarmerId, PurchaseOrderId? | Guid | |
| BankAccountId | Guid | snapshot BIN + last4 + tên vào `AccountSnapshotJson` |
| Amount | decimal(18,0) | |
| PaymentRef | varchar(25) | mã ngắn dùng làm nội dung CK (§4.5), unique `(TenantId, PaymentRef)` |
| Status | int | |
| QrPayload | text | chuỗi EMVCo đã sinh (không chứa dữ liệu mật) |
| ExpiresAt | timestamptz | |
| ConfirmedAt, ConfirmedByUserId | | |
| FarmerPaymentId | Guid? | khoá ngoại sau khi xác nhận; unique |
| BankReference | varchar(100)? | |
| ReceiptEvidenceBlobName | varchar(200)? | |
| ClientRequestId | varchar(64) | unique `(TenantId, ClientRequestId)` |

### 4.4 QR của tenant hay của nông dân?

Hai cách dùng QR, cần chủ dự án chốt (roadmap: "QR đúng TK tenant"):
- **A (chiều trả tiền cho nông dân, theo mục tiêu 03 F3):** QR chứa TK nông dân; thương lái quét bằng app ngân hàng của họ để chuyển. Cần `FarmerBankAccount`.
- **B (chiều thu tiền, theo cách đọc roadmap):** QR chứa TK của tenant; dùng khi nông dân/đối tác phải trả tenant (hoàn ứng, thu tiền bán). Cần `TenantBankAccount` (cùng cấu trúc §4.2, `FarmerId` thay bằng tenant).
Spec thiết kế A là mặc định, B dùng lại cùng bộ sinh QR; ghi rõ 2 chiều trong mô tả phát hành để tránh hiểu nhầm. **Cần chủ dự án xác nhận chiều A hay B hay cả hai.**

### 4.5 `PaymentReceipt` và `PaymentRef`

- `PaymentReceipt`: `Id, TenantId, ReceiptNo (unique theo tenant, sequence an toàn đồng thời), FarmerPaymentId (unique), FarmerId, Amount, Method, PaidAt, BalanceAfter, IssuedByUserId, PrintedAt?, SentAt?, Revision`. Biên nhận bất biến; sai thì tạo biên nhận điều chỉnh.
- `PaymentRef`: chuỗi A–Z0–9 không dấu ≤ 25 ký tự, dạng `AR{seq base36}`; nội dung CK không chứa PII; ghi nhớ giới hạn độ dài trường nội dung của ngân hàng khác nhau (cần kiểm chứng).

### 4.6 `FarmerPayment` bổ sung

Thêm `ReconciledAt` (timestamptz?), `ReconciledByUserId`, `SourceIntentId` (Guid?). Không đổi các trường đang có. `BankReference` đã có.

### 4.7 Sinh QR (EMVCo/VietQR)

- Chuỗi theo chuẩn EMVCo QR Code của NAPAS: các trường TLV (ID, độ dài, giá trị), gồm: Payload Format (00), Point of Initiation (01 = 12 động), Merchant Account Info (38: GUID `A000000727`, BIN, số TK, dịch vụ `QRIBFTTA` chuyển nhanh tới tài khoản), Currency (53 = `704`), Amount (54), Country (58 = `VN`), Additional Data (62: Purpose of Transaction, tag 08 = `PaymentRef`), CRC16 (63, CCITT-FALSE).
- **Đây là hiểu biết từ thông lệ, chi tiết tag/giá trị phải đối chiếu tài liệu chính thức của NAPAS (cần kiểm chứng) trước khi code.** Khuyến nghị tự viết `VietQrBuilder` thuần (không gọi dịch vụ ngoài) để không phụ thuộc bên thứ ba và không đưa PII ra ngoài; có test vector và quét thử bằng ≥3 app ngân hàng thật.
- Hiển thị QR: render phía client (SVG/canvas) từ `QrPayload`; ảnh không lưu server.

## 5. API

### 5.1 Permission

```
Arily.FarmerBankAccounts        (Default / Manage)
Arily.PaymentIntents            (Default / Create / Confirm / Cancel)
Arily.PaymentReceipts           (Default / Print / Send)
Arily.FarmerPayments.Reconcile
```
Quyền xem số TK đầy đủ: `Arily.Pii.ViewBankAccount` (bổ sung vào danh mục P1-09 §5.1), có `PiiAccessLog`.

### 5.2 Endpoint

| Method + route | Quyền | Mô tả |
|---|---|---|
| `GET/POST/PUT api/app/farmers/{id}/bank-accounts` | `FarmerBankAccounts` | TK nhận tiền; trả bản che. |
| `POST api/app/farmer-payment-intents` | `PaymentIntents.Create` | `{ FarmerId, PurchaseOrderId?, Amount, BankAccountId?, ClientRequestId }` → `{ Id, PaymentRef, QrPayload, ExpiresAt, Status }`. |
| `POST api/app/farmer-payment-intents/{id}/confirm` | `.Confirm` | `{ BankReference?, PaidAt, ClientRequestId }` → tạo `FarmerPayment` + biên nhận. |
| `POST api/app/farmer-payment-intents/{id}/cancel` | `.Cancel` | |
| `GET api/app/payment-receipts/{id}` / `.../{id}/print` / `POST .../{id}/send` | `PaymentReceipts` | Dữ liệu, bản in 58/80mm (ESC/POS tuỳ P1-08), gửi (P1-01 outbox). |
| `POST api/app/farmer-payments/{id}/reconcile` | `.Reconcile` | |
| (đã có) `IFarmerPaymentAppService` | hiện có | Tạo tay (Cash/BankTransfer/Other) giữ nguyên. |

Route ẩn danh: `GET /f/{token}/receipts` (P1-02), chỉ đọc.

### 5.3 Dịch vụ miền

```csharp
public interface IVietQrBuilder { string Build(VietQrInput input); }                // thuần, test vector
public interface IPaymentIntentManager {
  Task<FarmerPaymentIntent> CreateAsync(...); Task<FarmerPayment> ConfirmAsync(Guid id, ...);
}
```
`ConfirmAsync` gọi `FarmerDebtLedgerManager` (P0-03) ghi bút toán `Payment` trong cùng UoW; **chữ ký phải thống nhất với người đang sửa file đó** [code: `src/Arily.Domain/Finance/FarmerDebtLedgerManager.cs`, chưa đọc kỹ trong phiên này].

## 6. Luồng & trạng thái

```
Create(QR) -> Pending --Confirm--> Confirmed -> FarmerPayment + Ledger(Payment) + Receipt -> gửi biên nhận
Pending --Cancel--> Cancelled ; Pending --quá ExpiresAt (job)--> Expired
```
- `Confirm` khoá dòng intent (`SELECT ... FOR UPDATE` hoặc `ConcurrencyStamp`) để chống bấm đôi.
- Không có luồng tiền qua Arily: `Confirmed` chỉ phản ánh lời khai của thương lái. Biên nhận ghi rõ "Xác nhận bởi thương lái, chưa đối soát ngân hàng" cho đến khi `ReconciledAt`.
- Số tiền khác QR: thương lái có thể chuyển khác số; ở `Confirm` cho nhập số tiền thực (mặc định = số QR), chênh lệch ghi ghi chú, tiền ghi sổ là số thực.

## 7. Case biên

1. Nông dân chưa có TK / từ chối cung cấp: trả `Cash`/`BankTransfer` thường, QR ẩn.
2. TK đổi giữa lúc có intent `Pending`: intent dùng snapshot; cảnh báo khi xác nhận.
3. Chuyển nhầm TK: Arily không đảo tiền; tạo `FarmerPayment` điều chỉnh/ghi chú, xử lý ngoài hệ thống.
4. Thương lái bấm "Đã chuyển" nhưng thực tế chưa chuyển: rủi ro gian lận nội bộ; giảm bằng quyền riêng, `ReceiptEvidence`, đối soát, báo cáo chưa đối soát.
5. Nhiều khoản chuyển cho 1 đơn (trả từng phần): mỗi intent là 1 khoản; tổng không vượt còn nợ.
6. Offline (P2-01): QR sinh được offline (hàm thuần), xác nhận đồng bộ sau bằng `ClientRequestId`.
7. Quá hạn mà tiền đã chuyển: cho "mở lại và xác nhận" có quyền, ghi sự kiện.
8. Tên có dấu/dài: chuẩn hoá in hoa không dấu, cắt theo độ dài tối đa của trường QR (cần kiểm chứng).
9. Làm tròn: `VndMoney.Round`; QR không chứa phần thập phân.
10. Ẩn danh hoá (P1-09): giữ `FarmerPayment`/`PaymentReceipt` (chứng từ), xoá TK, `AccountHolderName`.
11. Hai thương lái cùng bấm xác nhận: bản ghi duy nhất nhờ khoá và unique `FarmerPaymentId`.

## 8. Bảo mật & pháp lý

- **Không giữ/chi hộ tiền** (04 §3.2): không tài khoản tập trung, không API chi. Nếu sau này tích hợp cổng thanh toán/đối soát tự động thì thuộc nhóm dịch vụ trung gian thanh toán cần giấy phép NHNN (cần kiểm chứng) và phải có spec riêng.
- Thanh toán không dùng tiền mặt: ngưỡng 20 triệu (04 §3; NĐ 52/2024, cần kiểm chứng). Spec chỉ cung cấp công cụ (QR, biên nhận, cảnh báo); trách nhiệm tuân thủ thuộc tenant.
- Số TK là dữ liệu nhạy cảm (P1-09): mã hoá, che, log truy cập, không ghi vào log/audit, không vào nội dung ZNS/SMS.
- QR chứa số TK nên chỉ hiển thị cho người có quyền, không lưu ảnh QR; link công khai (P1-02) không hiển thị QR/TK.
- Biên nhận là chứng từ nội bộ, không thay hoá đơn/chứng từ thuế (cần kiểm chứng với kế toán; tham chiếu bảng kê 01/TNDN ở P2-02).
- Chống gian lận: audit mọi `Confirm/Cancel`, tách quyền sinh QR và xác nhận (có thể khác người).

## 9. Test cần viết

Đơn vị:
1. `VietQrBuilder`: test vector (payload kỳ vọng tạo từ mẫu hợp lệ của NAPAS), CRC16 đúng, độ dài TLV đúng, tiếng Việt có dấu bị chuẩn hoá, giới hạn độ dài.
2. `PaymentRef` unique, ký tự hợp lệ, không chứa PII.
3. Bảng trạng thái intent (hợp lệ/không), hết hạn.
4. Số tiền: ≤0, > còn nợ, làm tròn.

Tích hợp:
5. Create → Confirm tạo đúng 1 `FarmerPayment`, 1 bút toán `Payment`, 1 biên nhận, `RunningBalance` đúng (AC-05).
6. Confirm 2 lần/đồng thời → 1 bản ghi (AC-06).
7. Cùng `ClientRequestId` tạo intent 2 lần → 1 bản ghi (AC-04).
8. Job hết hạn đúng lúc, idempotent (AC-07).
9. Tenant A không đọc TK/intent/biên nhận tenant B.
10. TK mã hoá trong DB, DTO che, xem đầy đủ có `PiiAccessLog` (AC-01).
11. Gửi biên nhận bị chặn khi thiếu consent (P1-01/P1-09).
12. Đối soát: đánh dấu và báo cáo chưa đối soát (AC-10).
13. Thủ công: quét QR bằng ≥3 app ngân hàng, số tiền/TK/nội dung hiện đúng (không tự động hoá được).

## 10. Ước lượng

**L** (khoảng 3 tuần): `VietQrBuilder` + test + quét thật (M, rủi ro đặc tả), TK + mã hoá (M, phụ thuộc P1-09), intent + xác nhận + ledger (M), biên nhận + in/gửi (M), đối soát (S).

## 11. Phụ thuộc

- **P0-04** (thanh toán/tạm ứng: thống nhất `PaymentMethod` enum thay `string`), **P0-03** (sổ công nợ: `ConfirmAsync`), **P0-05** (idempotency).
- **P1-09** (mã hoá TK, consent `PaymentQr`, quyền xem), **P1-01** (gửi biên nhận), **P1-02** (xem biên nhận), **P1-08** (in), **P2-02** (chứng từ thuế).
- Nhân viên đang sửa `FarmerPayment`/`FarmerPaymentAppService`/`FarmerDebtLedgerManager`: phải thống nhất trước.
- Quyết định chủ dự án: chiều A/B (§4.4), có chặn tiền mặt vượt ngưỡng không, hạn QR, tài liệu NAPAS chính thức.
