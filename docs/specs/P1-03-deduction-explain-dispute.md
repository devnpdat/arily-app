# P1-03 – Giải thích khấu trừ + nút "Tôi thấy sai" (khiếu nại)

Nguồn: `05-roadmap.md` P1-03; `03-farmer-value.md` F11, F12, §6 (KPI).
Nhãn: **[code]** thấy trong repo, **[suy luận]**, **(cần kiểm chứng)**.

## 1. Mục tiêu & persona

- **Mục tiêu:** mỗi khoản trừ trên phiếu/công nợ có lý do chọn từ danh mục, hiển thị bằng câu đời thường. Nông dân bấm "Tôi thấy sai" để tạo khiếu nại có hồ sơ; thương lái nhận thông báo, xử lý trong hạn (SLA), đóng với kết quả ghi lại.
- **Persona:** Chú Sáu (không tin hao hụt bị trừ, hay cãi miệng), thương lái (muốn xử lý có hồ sơ, giảm cãi), quản trị tenant (đặt SLA, xem thống kê).
- **Ngoài phạm vi:** trọng tài bên thứ ba, bồi thường tự động, hoàn tiền (khi thương lái chấp nhận thì tạo điều chỉnh qua sổ công nợ P0-03, không sửa tiền trong spec này).

## 2. Hiện trạng trong code

- `LossAdjustmentOrder.ReasonCode` là `string?` ("Dập, Hư, Không đạt chuẩn...") [code: `src/Arily.Domain/Finance/LossAdjustmentOrder.cs:27`], chưa là danh mục.
- `WeighingTicket` có Gross/Tare/Net; **KHÔNG THẤY** trường tạp chất/độ ẩm (xem P1-06) [code: `WeighingTicket.cs:14-21`].
- **KHÔNG THẤY** entity khiếu nại/tranh chấp (`03-farmer-value.md` §0).

## 3. User story & tiêu chí chấp nhận

| ID | Story | AC |
|---|---|---|
| US-01 | Hiểu mình bị trừ gì | **AC-01** Given phiếu có khấu trừ, When nông dân xem phiếu/link công nợ, Then mỗi dòng trừ hiện: loại (Bì / Tạp chất / Độ ẩm / Hao hụt), số kg hoặc %, số tiền, câu giải thích dạng "Trừ 2 kg bì bao" (mẫu ở §4.4). |
| | | **AC-02** Given khoản trừ không có mã lý do hợp lệ, When thương lái lưu, Then bị từ chối (bắt buộc chọn `DeductionReason`; "Khác" bắt buộc ghi chú ≥ 5 ký tự). |
| | | **AC-03** Given tổng các dòng trừ, When hiển thị, Then tổng kg/tiền trừ khớp phiếu (Gross − Σ trừ kg = Net; Σ tiền trừ khớp P1-06 §5). |
| US-02 | Phản đối một chạm | **AC-04** Given link hợp lệ (P1-02), When nông dân bấm "Tôi thấy sai" ở phiếu hoặc ở 1 dòng khấu trừ, Then tạo `Dispute` trạng thái `Open`, ghi `SubjectType/SubjectId`, trả mã tra cứu "KN-2027-000123". |
| | | **AC-05** Given nông dân đã có Dispute `Open/InReview` cùng đối tượng, When bấm lại, Then không tạo bản mới; hiện trạng thái hiện có. |
| | | **AC-06** Given gửi khiếu nại, When có lý do chọn nhanh (Cân sai / Giá sai / Trừ sai / Thiếu tiền / Khác) và ghi chú ≤ 500 ký tự (tuỳ chọn), Then lưu đủ; nông dân không cần đăng nhập. |
| US-03 | Thương lái được báo | **AC-07** Given Dispute mới, When tạo xong, Then gửi thông báo cho người có quyền `Disputes.Manage` của tenant (in-app + kênh cấu hình), kèm đường dẫn mở khiếu nại; có `DueAt` theo SLA. |
| US-04 | Xử lý có hồ sơ | **AC-08** Given Dispute `Open`, When thương lái nhận xử lý, Then chuyển `InReview`, ghi người xử lý. |
| | | **AC-09** Given thương lái chọn kết quả (`Accepted` có điều chỉnh / `PartiallyAccepted` / `Rejected`) và nhập giải trình ≥ 10 ký tự, When đóng, Then chuyển `Resolved`, ghi `ResolvedAt`, gửi tin kết quả cho nông dân (nếu có consent). |
| | | **AC-10** Given kết quả `Accepted/PartiallyAccepted` kèm số tiền điều chỉnh, When đóng, Then yêu cầu tạo bút toán điều chỉnh qua dịch vụ sổ công nợ (P0-03), lưu `AdjustmentLedgerId`; Dispute không tự sửa số tiền. |
| US-05 | Lịch sử bất biến | **AC-11** Given mọi thay đổi trạng thái/ghi chú, When lưu, Then thêm `DisputeEvent` (chỉ thêm), không sửa/xoá được. |
| US-06 | SLA | **AC-12** Given Dispute quá `DueAt` mà chưa `Resolved`, When job chạy, Then đánh dấu `Overdue`, nhắc người xử lý, hiện trong báo cáo. |
| US-07 | Nông dân đồng ý/không | **AC-13** Given Dispute `Resolved`, When nông dân bấm "Đã rõ" hoặc "Chưa đồng ý", Then ghi phản hồi; "Chưa đồng ý" cho mở lại 1 lần trong 7 ngày (`Reopened`). |
| US-08 | Phiếu "Đúng" | **AC-14** Given nông dân bấm "Đúng" trên phiếu, When ghi nhận, Then lưu `TicketAcknowledgement` (KPI "% phiếu bấm Đúng", 03 §6). |

## 4. Thiết kế dữ liệu

Quy ước: `IMultiTenant`, audit đầy đủ, Postgres; enum ở `src/Arily.Domain.Shared/Enums/`.

### 4.1 Enum

```csharp
public enum DeductionType   { Tare = 1, Impurity = 2, Moisture = 3, Loss = 4, Other = 9 }   // Tare = bì
public enum DisputeStatus   { Open = 0, InReview = 1, Resolved = 2, Reopened = 3, Withdrawn = 4 }
public enum DisputeOutcome  { None = 0, Accepted = 1, PartiallyAccepted = 2, Rejected = 3 }
public enum DisputeSubjectType { WeighingTicket = 1, DeductionLine = 2, DebtLedgerEntry = 3, PurchaseOrder = 4 }
public enum DisputeReasonQuick { WrongWeight = 1, WrongPrice = 2, WrongDeduction = 3, MissingMoney = 4, Other = 9 }
```

### 4.2 `DeductionReason` (danh mục theo tenant, bảng `AppDeductionReasons`)

`Id, TenantId, Code (varchar 30, unique theo tenant), Type (DeductionType), Name (varchar 100, vd "Bì bao"), ExplainTemplate (varchar 200), IsActive, SortOrder`. Seed mặc định mỗi tenant: `TARE_BAG`, `TARE_CRATE`, `IMPURITY_DIRT`, `MOISTURE_HIGH`, `LOSS_BRUISED` (dập), `LOSS_ROTTEN` (hư), `LOSS_BELOW_GRADE` (không đạt chuẩn), `OTHER`. Ba mã hao hụt lấy từ doc `ProductPlanning.md:112-116` (03 §3, F12). Không sửa mã đã dùng; chỉ tắt `IsActive`.

### 4.3 `WeighingDeductionLine` (bảng `AppWeighingDeductionLines`)

Đây là bảng dùng chung với P1-06 (tạp chất/độ ẩm sinh dòng tự động). Mỗi phiếu có nhiều dòng:

`Id, TenantId, WeighingTicketId, Type, ReasonId (Guid), ReasonCode (snapshot), QuantityKg (decimal(18,3)), Percent (decimal(7,4)?), Amount (decimal(18,0), tiền trừ nếu có), Note (varchar 200), Source (Manual/Auto-Impurity/Auto-Moisture), CreatedByUserId`.
Index `(TenantId, WeighingTicketId)`. Với hao hụt phát sinh sau (qua `LossAdjustmentOrder`), thêm `LossAdjustmentOrder.ReasonId` (Guid?) song song `ReasonCode` cũ để chuyển dần (migration không bắt buộc chạm dữ liệu cũ).

### 4.4 Mẫu giải thích (tiếng Việt đời thường)

| Loại | Mẫu |
|---|---|
| Bì | `Trừ {kg} kg bì ({reason}).` |
| Tạp chất | `Hàng có {pct}% tạp chất ({reason}), trừ {kg} kg.` |
| Độ ẩm | `Độ ẩm đo {m}%, chuẩn {std}%, trừ {kg} kg.` |
| Hao hụt | `Trừ {kg} kg vì {reason}, tiền trừ {amount}đ.` |

Số theo định dạng VN (`1.234,5 kg`, `250.000đ`). Câu sinh từ dữ liệu, không do nhân viên tự gõ (trừ "Khác").

### 4.5 `Dispute` (bảng `AppDisputes`)

| Trường | Kiểu | Ghi chú |
|---|---|---|
| Id | Guid | |
| TenantId | Guid? | |
| DisputeNo | varchar(30) | `KN-{yyyy}-{seq}`, unique `(TenantId, DisputeNo)` |
| FarmerId | Guid | |
| SubjectType / SubjectId | int / Guid | |
| PurchaseOrderId | Guid? | để lọc nhanh |
| QuickReason | int | `DisputeReasonQuick` |
| FarmerNote | varchar(500)? | PII tiềm ẩn: xử lý như dữ liệu cá nhân |
| Status | int | |
| Outcome | int | |
| ResolutionNote | varchar(1000)? | |
| AdjustmentLedgerId | Guid? | bút toán điều chỉnh (P0-03) |
| OpenedAt | timestamptz | |
| DueAt | timestamptz | `OpenedAt + SLA` (§5.2) |
| FirstResponseAt / ResolvedAt | timestamptz? | |
| AssignedUserId | Guid? | |
| IsOverdue | bool | job cập nhật |
| ReopenCount | smallint | tối đa 1 |
| SourceLinkId | Guid? | `FarmerAccessLink` đã dùng |
| ClientRequestId | Guid | unique `(TenantId, ClientRequestId)`, idempotent khi bấm 2 lần |
| FarmerFeedback | int? | Ack/NotAgree |

Index: `(TenantId, Status, DueAt)`, `(TenantId, FarmerId)`, `(TenantId, SubjectType, SubjectId)`.

### 4.6 `DisputeEvent` (chỉ thêm)

`Id, TenantId, DisputeId, EventType (Created/Assigned/StatusChanged/Note/Resolved/Reopened/Overdue/NotifiedTrader/NotifiedFarmer), ActorType (Farmer/User/System), ActorUserId?, FromStatus?, ToStatus?, Note (varchar 1000)?, CreationTime`.

### 4.7 `TicketAcknowledgement`

`Id, TenantId, WeighingTicketId, FarmerId, AcknowledgedAt, LinkId`. Unique `(TenantId, WeighingTicketId, FarmerId)`.

## 5. API

### 5.1 Permission mới

```
Arily.Disputes            (Default: xem)
Arily.Disputes.Manage     (nhận, xử lý, đóng)
Arily.Disputes.Settings   (SLA, danh mục lý do)
Arily.DeductionReasons    (Default / Create / Edit)
```

### 5.2 Endpoint thương lái

| Method + route | Quyền | Mô tả |
|---|---|---|
| `GET api/app/disputes?status=&overdue=&farmerId=&skip=&max=` | `Disputes` | Danh sách, SĐT che. |
| `GET api/app/disputes/{id}` | `Disputes` | Chi tiết + `Events` + dữ liệu phiếu liên quan. |
| `POST api/app/disputes/{id}/assign` | `Disputes.Manage` | `{ UserId }`. |
| `POST api/app/disputes/{id}/resolve` | `Disputes.Manage` | `ResolveDisputeInput { DisputeOutcome Outcome, string ResolutionNote, decimal? AdjustmentAmount, Guid ClientRequestId }`. |
| `POST api/app/disputes/{id}/note` | `Disputes.Manage` | Ghi chú nội bộ. |
| `GET/PUT api/app/dispute-settings` | `Disputes.Settings` | `SlaHours` (mặc định đề xuất 48 giờ làm việc, tenant chỉnh được; **con số là giả thuyết, cần thử với tenant**), `NotifyChannels`. |
| `GET/POST/PUT api/app/deduction-reasons` | `DeductionReasons.*` | Danh mục. |
| `GET api/app/disputes/stats?from=&to=` | `Disputes` | Số lượng, tỷ lệ trên tổng phiếu, thời gian giải quyết trung vị/P90 (KPI 03 §6). |

### 5.3 Endpoint nông dân (ẩn danh, qua token P1-02)

| Route | Mô tả |
|---|---|
| `POST /f/{token}/disputes` | Body `{ SubjectType, SubjectId, QuickReason, Note?, ClientRequestId }`. Kiểm `SubjectId` thuộc về nông dân của token. |
| `GET /f/{token}/disputes/{no}` | Trạng thái, lịch sử đã lọc (không hiện ghi chú nội bộ). |
| `POST /f/{token}/disputes/{no}/feedback` | `{ Agree: bool }`. |
| `POST /f/{token}/tickets/{ticketNo}/ack` | Bấm "Đúng". |

Giới hạn: 5 khiếu nại mới/nông dân/ngày, rate limit chung của P1-02, ghi chú lọc HTML.

### 5.4 Thông báo

Dùng `INotificationSender`/outbox của P1-01: (a) tới thương lái khi `Created`, nhắc khi gần `DueAt` (còn 25% thời gian) và `Overdue`; (b) tới nông dân khi `Resolved` (cần consent `DisputeUpdates` hoặc dùng cùng consent `TicketNotification`, chốt ở P1-09). Template `DISPUTE_RESOLVED_V1` cần Zalo duyệt nếu dùng ZNS (`00-verified-facts.md`).

## 6. Luồng & trạng thái

```
(farmer) Open --assign/mở xử lý--> InReview --resolve--> Resolved
Open --quá DueAt--> (IsOverdue=true, vẫn Open)
Resolved --farmer "Chưa đồng ý" (≤7 ngày, ReopenCount<1)--> Reopened --> InReview ...
Open|InReview --farmer rút--> Withdrawn
```

- Chỉ `Resolved` mới có `Outcome ≠ None`. Không cho chuyển ngược trừ `Reopened`.
- `DueAt`: tính theo giờ làm việc hay giờ thường **chưa chốt** (đề xuất giờ thường để đơn giản; chủ dự án chốt).
- Khi đóng với `Accepted/Partial`: gọi `FarmerDebtLedgerManager` (P0-03) tạo bút toán điều chỉnh trong cùng UoW, rồi cập nhật Dispute. **KHÔNG THẤY** API điều chỉnh công khai trong `FarmerDebtLedgerManager.cs` ở phạm vi đã đọc; nhân viên khác đang sửa file này, dev cần thống nhất giao diện trước (xem mục 11).
- Khi phiếu có Dispute `Open`, đơn mua hoặc phiếu **không bị khoá** (tránh cản kinh doanh) nhưng hiển thị cờ; việc chốt đơn (P1-12) cảnh báo khi còn khiếu nại mở (cần chốt với chủ dự án có nên chặn).

## 7. Case biên

1. Nông dân khiếu nại phiếu của tenant khác (ghép id): kiểm `SubjectId` thuộc tenant + nông dân của token, trả 404.
2. Bấm 2 lần/mạng chập chờn: `ClientRequestId` + AC-05.
3. Khiếu nại về phiếu đã `Resolved`/điều chỉnh: cho tạo mới nếu khác `SubjectId`; cùng đối tượng thì dùng Reopen.
4. Thương lái không còn người có `Disputes.Manage` (nghỉ việc): gửi tới chủ tenant (role admin).
5. Nông dân spam: giới hạn 5/ngày, tenant có thể khoá link.
6. Ghi chú chứa SĐT/CCCD: coi như dữ liệu cá nhân, không đưa vào log/thông báo ZNS, che trong danh sách.
7. Ẩn danh hoá nông dân (P1-09): giữ `Dispute` (chứng từ), ghi đè `FarmerNote`, giữ mã.
8. Khoản trừ đã tính tay trước khi có danh mục (dữ liệu cũ): hiển thị "Khoản trừ (chưa phân loại)"; không bắt buộc backfill.
9. `LossAdjustmentOrder` do người khác duyệt (`ApprovedBy`): khiếu nại hiển thị người duyệt cho thương lái, ẩn khỏi nông dân.
10. Hai thương lái xử lý cùng lúc: dùng `ConcurrencyStamp` của ABP; người sau nhận lỗi tải lại.
11. Đóng quá hạn: vẫn cho đóng, `IsOverdue` giữ nguyên để báo cáo.

## 8. Bảo mật & pháp lý

- Dữ liệu khiếu nại là dữ liệu cá nhân của nông dân: nằm trong phạm vi consent/retention của P1-09. Thời gian lưu hồ sơ khiếu nại: theo thời hạn lưu chứng từ kế toán (khoảng 10 năm theo 04 §1.1, **(cần kiểm chứng)**).
- Quyền: chỉ `Disputes.Manage` mới xử lý; thương lái không xoá `Dispute`/`DisputeEvent` (không có endpoint xoá; soft delete chỉ qua quy trình ẩn danh hoá).
- Nông dân không thấy ghi chú nội bộ, tên nhân viên xử lý (chỉ hiện chức danh/tên hiển thị do tenant đặt).
- Không dùng dữ liệu khiếu nại để chấm điểm nông dân (03 §6 lưu ý: không chấm điểm cá nhân; `Farmer.ReputationScore` không được cập nhật từ Dispute).
- Chống xác nhận giả: nông dân bấm "Đúng" chỉ hợp lệ qua link hợp lệ; giá trị chứng cứ pháp lý của việc "bấm Đúng" cần luật sư (cần kiểm chứng), do đó UI dùng chữ "Tôi đã xem phiếu" thay vì "Tôi đồng ý chi trả".
- Audit: ghi ABP audit cho thao tác resolve/assign.

## 9. Test cần viết

Đơn vị:
1. Bảng chuyển trạng thái `Dispute` (hợp lệ/không hợp lệ, `ReopenCount` tối đa 1, hạn 7 ngày).
2. Tính `DueAt` và `IsOverdue` theo SLA, múi giờ VN.
3. Sinh câu giải thích cho từng loại, định dạng số VN, `Other` thiếu ghi chú bị từ chối (AC-02).
4. `DisputeNo` tăng dần, unique theo tenant.

Tích hợp:
5. Nông dân tạo khiếu nại 2 lần cùng `ClientRequestId` → 1 bản ghi (AC-05).
6. Khiếu nại với `SubjectId` của nông dân khác/tenant khác → 404; tenant A không thấy Dispute tenant B.
7. `Resolve Accepted` tạo đúng 1 bút toán điều chỉnh, `RunningBalance` đúng (AC-10); `Rejected` không tạo.
8. Job SLA đánh dấu `Overdue` đúng lúc, không đánh dấu lặp (idempotent).
9. `DisputeEvent` đủ cho mọi bước; không có endpoint sửa/xoá.
10. Thông báo: tạo outbox đúng người nhận, không gửi khi thiếu consent (kết hợp P1-01/P1-09).
11. Thống kê: trung vị/P90 thời gian giải quyết với dữ liệu mẫu cố định.
12. Rate limit 5 khiếu nại/ngày.

## 10. Ước lượng

**M** (khoảng 2 tuần): entity + vòng đời + SLA job (M), danh mục lý do + dòng khấu trừ (S, chia với P1-06), phía trang nông dân (S), thống kê (S).

## 11. Phụ thuộc

- **P1-06** (dòng khấu trừ tạp chất/độ ẩm và nguồn số liệu giải thích); `WeighingDeductionLine` nên làm chung một lần ở P1-06.
- **P1-02** (link/token, trang nông dân), **P1-01** (thông báo), **P1-09** (consent, che PII).
- **P0-03**: cần phương thức điều chỉnh sổ công nợ có kiểm soát từ `FarmerDebtLedgerManager`; phải thống nhất chữ ký hàm với người đang sửa file này trước khi code.
- Quyết định chủ dự án: SLA mặc định, giờ làm việc hay giờ thường, có chặn chốt đơn khi còn khiếu nại mở.
