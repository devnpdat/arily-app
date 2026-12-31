# W-18 — Review backend nhóm A (feat/vn-market-phase0-1 so với main)

Người review: Kiro Opus (vai reviewer, chỉ đọc), 2 vòng. Vai reviewer không có quyền ghi file, nên trưởng nhóm chép báo cáo cuối vào file này (01/01/2027).

**VERDICT: PASS (có điều kiện).** Verdict chỉ đúng với phần đã đọc. Phần chưa đọc được liệt kê ở cuối file, cần review tiếp.

Phạm vi đã đọc:
- migration và index
- ClientRequestId
- tiền và làm tròn
- phân quyền
- endpoint ẩn danh
- rate limit
- khoá phân tán
- Redis cache
- log PII

## Findings

Không có finding HIGH hoặc MEDIUM. Có 9 finding LOW:

| # | Mức | file:dòng | Vấn đề | Sửa |
|---|---|---|---|---|
| 1 | LOW (có sẵn trên main) | `src/Arily.Application/Collection/WeighingTicketAppService.cs:134-137` | Gọi `.ToList()` đồng bộ trên IQueryable. | `await AsyncExecuter.ToListAsync(...)` |
| 2 | LOW (có sẵn trên main) | `src/Arily.HttpApi/Controllers/Crm/FarmerController.cs:47,55`, `CustomerController.cs:47,55` | Log ra `FullName` (PII). | Chỉ log id/code |
| 3 | LOW, cần xác minh | `src/Arily.HttpApi.Host/appsettings.json:6`, `ArilyHttpApiHostModule.cs:259-277` | `ForwardedHeaders` tắt mặc định, nên khi chạy sau ingress mọi người dùng chung một IP cho rate limit. Nếu bật mà để trống KnownProxies thì XFF bị giả được. | Bắt buộc khai `KnownNetworks`. Ngoài môi trường Development thì cho server dừng khởi động khi thiếu. Cần DevOps xác nhận cấu hình ingress. |
| 4 | LOW | `src/Arily.Application/Notifications/ZaloOAuthAppService.cs:91-94`, `NotificationController.cs:78-99` | Đọc rồi mới xoá OAuth state, không nguyên tử. Callback ẩn danh không có rate limit. | Dùng GETDEL hoặc khoá, thêm rate limit cho callback |
| 5 | LOW, cần xác minh | `src/Arily.EntityFrameworkCore/EntityFrameworkCore/ArilyDbContextModelBuilderExtensions.cs:93-95,114,207` | Filter của unique index `ClientRequestId` ở PriceBoardEntries, FarmerAccessLinks, ConsentRecords không có `IsDeleted=false`, khác các bảng còn lại. | Thêm filter và một migration mới (nếu entity có ISoftDelete) |
| 6 | LOW | `src/Arily.Domain/Finance/PurchaseStatementManager.cs:68-80` | Lấy số lớn nhất bằng cách sắp chuỗi `No` dạng D4. Qua 9999 bảng kê/năm thì `10000` xếp sau `9999`, sinh trùng số, tạo bảng kê lỗi mãi. | Sắp theo độ dài rồi mới theo giá trị, hoặc đổi thành lỗi nghiệp vụ rõ ràng |
| 7 | LOW | `DocumentNumberGenerator.cs:72`, `FarmerDebtLedgerManager.cs:75`, `PurchaseStatementManager.cs:58` | Nhả khoá Redis trong `uow.Disposed` bằng sync-over-async. | Bọc try/catch và ghi log |
| 8 | LOW (bug thật) | `src/Arily.Domain/Documents/DocumentNumberGenerator.cs:172` | `Random.Shared.Next(0, 36^4)`: `^` là XOR (= 32), nên hậu tố ngẫu nhiên chỉ có 32 giá trị. | `Next(0, 0x10000).ToString("X4")` hoặc base36 với 1_679_616 |
| 9 | LOW | Các app service `[RemoteService(IsEnabled=false)]` | Không có `[Authorize]` ở tầng app service. Quyền chỉ kiểm ở controller. | Thêm `[Authorize(<Permission>)]` để phòng nhiều lớp |

## Đã kiểm, không thấy lỗi

- `QualityDeductionCalculator` không chia cho 0: `ProductQualityRule.Update` chặn độ ẩm ≥ 100, DTO có `[Range(0, 99.99)]`.
- Migration ClientRequestId (20261229124811): unique có lọc NOT NULL và `IsDeleted=false`, có TenantId.
- Sổ công nợ:
  - khoá theo nông dân
  - dedupe `(FarmerId, LedgerType, ReferenceNo)`
  - làm tròn VND một lần (AwayFromZero)
  - có dòng đảo `REV-`
- CreditStatement verify:
  - mã 50-bit, so sánh thời gian cố định
  - sai mã hay không có mã đều trả cùng kết quả
  - có rate limit
- Sync push:
  - kiểm quyền theo từng loại
  - mỗi item một UoW
  - log không có PII
- Sync pull (tới dòng 400) có che số điện thoại.
- `/t/{token}`:
  - tra theo hash
  - mọi trường hợp đều trả null như nhau
  - có kiểm tenant còn hoạt động
  - chỉ hiện vùng trồng khi còn consent Traceability
- Consent cache:
  - key có TenantId
  - xoá cache hai lần
  - Redis lỗi thì đọc DB

## Test nên thêm

- Hai `PushAsync` song song cùng ClientRequestId: phải ra 1 bản ghi và 1 dòng sổ.
- `PurchaseStatementManager.NextNoAsync` khi đã có `BK-yyyy-9999`.
- `DocumentNumberGenerator` nhánh hậu tố ngẫu nhiên: kiểm độ dài và độ phân tán.
- Xoá mềm rồi tạo lại với cùng ClientRequestId (PriceBoard, AccessLink, Consent).
- XFF đến từ proxy không khai báo phải bị bỏ qua.
- Zalo callback hai lần cùng `state`: chỉ lần đầu thành công.

## Chưa đọc (cần review tiếp: W18-review-backend-2.md)

- `PiiProtector`, `PiiKeyRingFactory`, `PiiDataMigrator`, migration `AddPiiEncryption`
- `DataSubjectAppService`
- `FarmerPaymentIntentAppService`, `FarmerPaymentAppService`
- `DisputeManager`
- Sync pull từ dòng 400 trở đi
- Permission ở controller có khớp từng action không

## Câu hỏi từ review mobile (W18-review-mobile.md) cần backend trả lời

1. Sync push có kiểm owner/tenant của bản ghi không?
2. OpenIddict có xoay vòng refresh token (rotation) không?
3. Có dedupe phía server cho POST sales/loss/warehouse không?
