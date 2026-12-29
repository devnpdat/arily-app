# 01 – Audit hiện trạng code Arily so với kế hoạch

Ngày audit: 2026-12-29. Nhánh `main`, commit `8d621b8`. Chỉ đọc code, không sửa.
Quy ước: **[Code]** = thấy trực tiếp trong file; **[Suy luận]** = suy ra từ việc không thấy.

## 1. Tổng quan

- Lịch sử git: 15 commit, từ `93fcf48` (ABP 9.2, net9, PostgreSQL, API-only) đến `8d621b8` (Redis cache). Có 2 migration: `20260323082423_Initial` và `20260323101934_AddMvpBusinessTables` (`src/Arily.EntityFrameworkCore/Migrations/`).
- Domain có 19 entity: Catalog 4, CRM 3, Collection 5 (gồm `PurchaseOrderDetail`), Inventory 3, Finance 2, Sales 2 (`src/Arily.Domain/*`). 18 entity có `IMultiTenant`, riêng `PurchaseOrderDetail` là entity con nên không có.
- Application có 20 AppService. HttpApi có controller riêng cho từng module (`src/Arily.HttpApi/Controllers/*`). AppService đặt `[RemoteService(IsEnabled = false)]`, controller thủ công gọi vào AppService.
- `docs/planning/00-progress-summary.md` còn ghi "AppService chưa làm" cho Finance (dòng 67) và checklist `CollectionSessionAppService` chưa tick (dòng 185). Tài liệu lỗi thời: code đã có các AppService này.

## 2. Bảng module kế hoạch và hiện trạng

Danh sách module lấy từ `docs/planning/08-full-system-modules-breakdown.md` mục 2.1–2.15. MVP gồm authentication, CRM, collection, debt, inventory, sales (`07-mvp-build-plan-90-days.md:208`).

| Module kế hoạch | Trạng thái | Bằng chứng | Ghi chú |
|---|---|---|---|
| Identity & Access | Một phần | `src/Arily.HttpApi/Controllers/Identity/*`, `Account/AccountController.cs`, `src/Arily.Application.Contracts/Permissions/ArilyPermissions.cs` | Dùng module Identity của ABP và OpenIddict. Có hệ permission riêng cho từng nghiệp vụ. |
| Tenant Management | Một phần | `src/Arily.Domain.Shared/MultiTenancy/MultiTenancyConsts.cs:9` (`IsEnabled = true`) | Chỉ bật multi-tenancy của ABP. KHÔNG THẤY màn quản lý tenant, gói dịch vụ, onboarding riêng. |
| Catalog (Sản phẩm, Nhóm, Phẩm cấp, ĐVT) | Xong (CRUD) | `src/Arily.Domain/Catalog/*`, `src/Arily.Application/Catalog/*`, `Controllers/Catalog/*` | Có cache Redis (`Caching/MasterDataCache*.cs`). ĐVT là entity, nhưng không dùng để quy đổi (xem mục 3). |
| CRM Nông dân / Vườn | Xong (CRUD) | `Domain/Crm/Farmer.cs`, `FarmerGarden.cs`, `Application/Crm/FarmerAppService.cs`, `FarmerGardenAppService.cs` | Có toạ độ (`double?`), diện tích, sản lượng ước tính. |
| CRM Khách hàng | Xong (CRUD) | `Domain/Crm/Customer.cs`, `Application/Crm/CustomerAppService.cs` | |
| Thu mua / Phiên thu mua | Một phần | `Domain/Collection/CollectionSession.cs`, `Application/Collection/CollectionSessionAppService.cs:60-139` | Có Draft→Open→Closed. Đóng phiên không kiểm tra đơn còn dở. |
| Thu mua / Đơn mua và Phiếu cân | Một phần, mỏng | `Application/Collection/PurchaseOrderAppService.cs:56-93`, `WeighingTicketAppService.cs:47-71` | Chỉ có Get, List, Create, Delete. Không có Update, Confirm, Complete. Phiếu cân không cập nhật lại đơn mua (xem rủi ro R1). |
| Tạm ứng nông dân | Một phần | `Application/Collection/PurchaseAdvanceAppService.cs:48-72` | Chỉ ghi bản ghi. Không cộng vào `PurchaseOrder.AdvanceAmount`, không ghi sổ công nợ. |
| Quality Control (kiểm định chất lượng) | Chưa | KHÔNG THẤY entity hay service nào về QC | Chỉ có `ProductGrade` và `Product.DefaultLossRate`. |
| Kho / Lô | Một phần | `Domain/Inventory/{Warehouse,Lot,InventoryLot}.cs`, `Application/Inventory/LotAppService.cs:51-77` | Tạo `Lot` không tạo hay cộng `InventoryLot`. Không có nhập, xuất, chuyển kho, kiểm kê. |
| Bán hàng | Một phần | `Domain/Sales/SalesOrder.cs`, `Application/Sales/SalesOrderAppService.cs:57-167` | Có vòng đời Draft→Confirmed→Delivered→Completed/Cancelled. KHÔNG THẤY dòng chi tiết đơn hàng (SalesOrderDetail). Không trừ kho, không ghi công nợ. |
| Công nợ / Tài chính | Một phần (chỉ đọc) | `Domain/Finance/FarmerDebtLedger.cs`, `Domain/Sales/CustomerDebtLedger.cs`, `Application/Finance/FarmerDebtLedgerAppService.cs`, `Sales/CustomerDebtLedgerAppService.cs` | Chỉ có Get và List. Grep `new …DebtLedger(` trong `src/Arily.Application` không có kết quả. Không có chỗ nào tạo sổ cái. |
| Điều chỉnh hao hụt | Một phần | `Domain/Finance/LossAdjustmentOrder.cs`, `Application/Finance/LossAdjustmentOrderAppService.cs:52-76` | Tạo và xoá. Không có duyệt, không trừ vào công nợ hay đơn mua. |
| Thanh toán, thu chi, đối soát | Chưa | KHÔNG THẤY entity Payment, Cash hay Receipt | |
| Vận chuyển (Logistics) | Chưa | KHÔNG THẤY | |
| Nhân công (Workforce) | Chưa | KHÔNG THẤY | |
| Thông báo | Chưa | KHÔNG THẤY | |
| File và Media | Chưa | KHÔNG THẤY | |
| Báo cáo và Analytics | Chưa | KHÔNG THẤY AppService hay controller báo cáo | |
| Offline Sync | Chưa | Grep `idempot\|ClientRequestId\|offline\|RowVersion\|DeviceId\|LocalId` trong `src` chỉ khớp `src/Arily.DbMigrator/ArilyDemoDataSeedContributor.cs` (dữ liệu seed) | Xem mục 3.8. |
| Mobile app | Chưa | KHÔNG THẤY thư mục mobile. Repo chỉ có `src/` (.NET) và `test/` | API-only, đúng với commit khởi tạo. |
| System và Audit | Xong phần nền | `Application/AuditLog/AuditLogAppService.cs`, `src/Arily.HttpApi.Host/{Auditing,Elasticsearch}/` | Có audit log, Elasticsearch, APM. |
| Cache và Redis | Có (ngoài kế hoạch MVP) | `Application/Redis/RedisService.cs`, `Application/Caching/*` | Commit `8d621b8`. File này đang làm build lỗi (mục 5). |

## 3. Đánh giá chất lượng kỹ thuật

### 3.1 Tiền và số lượng
- **[Code]** Mọi tiền và khối lượng dùng `decimal`, không có `double` hay `float` cho tiền (`Domain/Collection/PurchaseOrder.cs:21-36`, `Domain/Sales/SalesOrder.cs:17-23`, `Domain/Finance/*Ledger.cs`). `double?` chỉ dùng cho toạ độ `Latitude`/`Longitude` (`Domain/Crm/Farmer.cs:19-20`).
- **[Code]** Cột DB: migration `20260323101934_AddMvpBusinessTables.cs` dùng `numeric(18,2)` (18 cột, tiền), `numeric(18,3)` (11 cột, khối lượng), `numeric(8,4)` (tỉ lệ hao hụt), `numeric(10,4)` (1 cột).
- **[Code]** Làm tròn VND: grep `Math.Round|MidpointRounding` trong `src` ra rỗng. Đơn giá nhân số lượng ra `numeric(18,2)` mà không làm tròn về đồng. Ví dụ `GrossAmount = ExpectedQuantityKg * UnitPrice` (`Application/Collection/PurchaseOrderAppService.cs:76`). Cột DB sẽ giữ 2 số lẻ, còn VND thực tế không có xu.

### 3.2 Đơn vị cân và các khoản trừ
- **[Code]** Hệ thống chỉ có kg: tên trường `QuantityKg`, `GrossWeightKg`, `TareWeightKg`, `NetWeightKg`. Không có quy đổi tạ/tấn. Entity `UnitOfMeasure` có nhưng không được dùng để quy đổi.
- **[Code]** Trừ bì có: `NetWeightKg = grossWeightKg - tareWeightKg` (`Domain/Collection/WeighingTicket.cs:36`). Không có kiểm tra `Tare <= Gross` ở AppService (`WeighingTicketAppService.cs:56-64`). Net có thể âm. DTO chỉ giới hạn mỗi trường trong khoảng `[0, 100000]` (`CreateWeighingTicketDto.cs:15,18`).
- **[Code]** Trừ tạp chất và độ ẩm: KHÔNG THẤY trường nào trong `WeighingTicket`, `PurchaseOrderDetail`, hay `Lot`. Chỉ có `Product.DefaultLossRate` (`Domain/Catalog/Product.cs:17`) và `LossAdjustmentOrder`, chưa nối vào công thức tính tiền.

### 3.3 Multi-tenant
- **[Code]** 18 entity nghiệp vụ implement `IMultiTenant`, ABP tự áp bộ lọc dữ liệu theo tenant. Tất cả AppService gán `CurrentTenant.Id` khi tạo (ví dụ `WeighingTicketAppService.cs:58`).
- **[Code]** Chỉ mục duy nhất có kèm `TenantId` (ví dụ `ArilyDbContextModelBuilderExtensions.cs:39,48,57,68`). Đây là cách đặt đúng.
- **[Suy luận]** Chưa kiểm tra mã trùng (OrderNo, TicketNo, LotCode) có unique index theo tenant hay không ở mọi bảng. Mới đọc 4 dòng đầu của file cấu hình (283 dòng).
- **[Code]** Test cô lập tenant: KHÔNG THẤY.

### 3.4 Phân quyền
- **[Code]** Mỗi controller có `[Authorize(ArilyPermissions.X.Default)]` ở cấp lớp, và quyền `Create`/`Delete` riêng ở từng action (ví dụ `Controllers/Collection/PurchaseOrderController.cs:14,43,52`).
- **[Code]** AppService không có `[Authorize]` vì đã tắt remote service. Bảo vệ chỉ nằm ở controller. Gọi AppService từ code khác (job, event handler sau này) sẽ không qua kiểm tra quyền.
- **[Code]** `AccountAppService` dùng `[Authorize]` và `[Authorize(Roles = "admin")]` (`Account/AccountAppService.cs:10,57`). `AuditLogAppService` dùng `Roles = "admin"` cứng (`AuditLog/AuditLogAppService.cs:12`) thay vì permission.

### 3.5 Validate
- **[Code]** DTO có 116 attribute `Required/Range/StringLength/MaxLength` (ví dụ `CreatePurchaseAdvanceDto.cs:15` `Range(0.01, 1e9)`).
- **[Code]** Thiếu kiểm tra nghiệp vụ liên trường: Tare ≤ Gross (mục 3.2); `CreateUpdateSalesOrderDto` nhận `TotalAmount` từ client thay vì tính từ dòng hàng (`SalesOrderAppService.cs:67-69`); `DiscountAmount` không bị chặn lớn hơn `TotalAmount`.
- **[Code]** `PurchaseAdvance` và `WeighingTicket` có kiểm tra đơn mua tồn tại. `PurchaseAdvance` không kiểm tra đơn đã huỷ và không kiểm tra `FarmerId` khớp đơn (`PurchaseAdvanceAppService.cs:48-72`).

### 3.6 Test
- **[Code]** Thư mục `test/` có 5 project (Application.Tests, Domain.Tests, EntityFrameworkCore.Tests, TestBase, HttpApi.Client.ConsoleTestApp). Test duy nhất là mẫu của template ABP: `test/Arily.Application.Tests/Samples/SampleAppServiceTests.cs` (kiểm tra user `admin` tồn tại).
- **Kết luận:** 0 test cho nghiệp vụ Arily (tiền, cân, vòng đời trạng thái, tenant).
- Chưa chạy test (không có DB, và build đang lỗi).

### 3.7 Toàn vẹn nghiệp vụ và đồng thời
- **[Code]** Sổ công nợ lưu `RunningBalance` (`Domain/Finance/FarmerDebtLedger.cs:23`). KHÔNG THẤY code tính `RunningBalance`. KHÔNG THẤY khoá lạc quan: `FullAuditedAggregateRoot` của ABP có sẵn `ConcurrencyStamp`, nhưng không thấy DTO hay logic dùng để kiểm tra xung đột.
- **[Code]** Không có `CreateAsync` nào bọc nhiều bước trong một nghiệp vụ (tạo phiếu cân, cập nhật đơn mua, ghi sổ nợ). ABP có unit of work mặc định cho mỗi lần gọi, nhưng các bước chưa được viết.

### 3.8 Offline-first và idempotency
- **[Code]** Không có thiết kế sync. Mục 2.14 của kế hoạch (`08-…md:132-137`) chỉ có 4 gạch đầu dòng: đồng bộ mobile, conflict resolution, sync status, retry queue.
- **[Code]** `Create*Dto` và entity không có `ClientId`/`ClientRequestId`/`DeviceId`/`LocalId`/`SyncedAt`. Id sinh ở server bằng `GuidGenerator.Create()` (ví dụ `WeighingTicketAppService.cs:57`).
- **[Code]** Không có unique index theo `(TenantId, mã chứng từ)` đã xác nhận cho đơn mua, phiếu cân (chưa đọc hết file cấu hình, xem 3.3). Nếu app mobile gửi lại một phiếu cân sau khi mất mạng, server tạo bản ghi thứ hai và cộng đôi.
- **[Code]** Không có API đồng bộ theo lô (batch push) hay lấy thay đổi (delta pull), không có tombstone. Entity dùng soft delete của ABP (`FullAudited`), tạo điều kiện cho tombstone nhưng chưa có endpoint.

## 4. Rủi ro và nợ kỹ thuật

### HIGH
- **H1. Build đang lỗi trên `main`.** 5 lỗi CS0121 tại `src/Arily.Application/Redis/RedisService.cs:41,61,86,145,153`. Xem mục 5.
- **H2. Không có luồng tiền nào được nối.** Phiếu cân, tạm ứng, hao hụt, đơn bán đều không cập nhật `PurchaseOrder.NetPayableAmount/AdvanceAmount/LossAmount`, không ghi sổ nông dân và khách hàng. Bằng chứng: `WeighingTicketAppService.cs:47-71`, `PurchaseAdvanceAppService.cs:48-72`, `LossAdjustmentOrderAppService.cs:52-76`, `SalesOrderAppService.cs:80-167`, và grep không thấy chỗ nào tạo ledger. Số liệu công nợ hiện luôn bằng 0.
- **H3. Không có idempotency và thiết kế sync** trong khi sản phẩm định vị offline-first. Phiếu cân và tạm ứng gửi lại sẽ tạo trùng (`WeighingTicketAppService.cs:47`, `PurchaseAdvanceAppService.cs:48`).
- **H4. Không có test nghiệp vụ.** Chỉ có `test/Arily.Application.Tests/Samples/SampleAppServiceTests.cs`.
- **H5. Net weight có thể âm, trừ tạp chất và độ ẩm chưa có.** `Domain/Collection/WeighingTicket.cs:36`, `CreateWeighingTicketDto.cs:15,18`. Sai số khối lượng đi thẳng vào tiền trả nông dân.
- **H6. Tiền do client gửi.** `SalesOrder.TotalAmount` lấy từ DTO (`SalesOrderAppService.cs:67`), không tính từ dòng hàng (không có SalesOrderDetail).

### MEDIUM
- **M1. Không làm tròn VND.** `PurchaseOrderAppService.cs:76`, `SalesOrderAppService.cs:69`. Cột `numeric(18,2)` cho phép số lẻ xu.
- **M2. Kho tách rời mua hàng.** `LotAppService.cs:51-77` tạo `Lot` nhưng không tạo hay cập nhật `InventoryLot`. `InventoryLot.AvailableQuantityKg` là thuộc tính tính toán (`Domain/Inventory/InventoryLot.cs:23`), không chặn tồn âm.
- **M3. Vòng đời đơn mua thiếu.** `PurchaseOrderAppService.cs` không có Update, Confirm, Complete, Cancel dù enum `PurchaseOrderStatus` có `Cancelled` (`WeighingTicketAppService.cs:53`). Đóng phiên (`CollectionSessionAppService.cs:127-139`) không kiểm tra đơn dở.
- **M4. Xoá cứng nghiệp vụ.** `WeighingTicketAppService.cs:73-76`, `PurchaseAdvanceAppService.cs:70-72`, `LotAppService.cs:74-77`, `LossAdjustmentOrderAppService.cs:73-76` cho xoá không kiểm tra trạng thái. Chỉ `PurchaseOrder` chặn xoá khi khác Draft (`PurchaseOrderAppService.cs:88`).
- **M5. Phân quyền chỉ ở controller,** AppService không có `[Authorize]` (xem 3.4). `AuditLogAppService.cs:12` dùng role cứng.
- **M6. Danh sách phân trang dùng `.Count()` và `.ToList()` đồng bộ** trên `IQueryable` (ví dụ `PurchaseOrderAppService.cs:42-48`, `LotAppService.cs:40-49`). Chặn thread khi tải cao. Nên dùng `AsyncExecuter`.
- **M7. Kế hoạch lỗi thời.** `docs/planning/00-progress-summary.md:67,185` không khớp code.
- **M8. Chỉ mục và ràng buộc chưa kiểm tra đủ** (xem 3.3).

### LOW
- **L1.** Không có thuộc tính `RowVersion` hay kiểm tra `ConcurrencyStamp` (mục 3.7).
- **L2.** `Farmer.Latitude/Longitude` dùng `double?` (đúng cho toạ độ, ghi để biết).
- **L3.** `docs/` đang là thư mục chưa theo dõi (`git status`: `?? docs/`). Kế hoạch chưa nằm trong git.
- **L4.** Chỉ có 2 migration, cả hai ngày 2026-03-23. Entity về sau (nếu thêm) cần migration mới.
- **L5.** Mapper profile tách theo từng nhóm (`ArilyFinanceSalesMapperProfile.cs`, `ArilyInventoryCollectionMapperProfile.cs`) thay vì từng module. Không ảnh hưởng chức năng.

## 5. Kết quả `dotnet build -v q`

Lệnh chạy ở thư mục gốc repo (có `Arily.sln`). Không chạy DB. Kết quả: **Build FAILED, 0 warning, 5 error**, thời gian 12,36 giây.

Cả 5 lỗi cùng mã **CS0121** (lời gọi `JsonSerializer.Deserialize<T>` mơ hồ giữa overload `ReadOnlySpan<byte>` và `string`), cùng một file, project `Arily.Application`:

| Dòng | File |
|---|---|
| 41 | `src/Arily.Application/Redis/RedisService.cs` |
| 61 | `src/Arily.Application/Redis/RedisService.cs` |
| 86 | `src/Arily.Application/Redis/RedisService.cs` |
| 145 | `src/Arily.Application/Redis/RedisService.cs` |
| 153 | `src/Arily.Application/Redis/RedisService.cs` |

**[Code]** Dòng 41: `JsonSerializer.Deserialize<T>(value!, JsonOptions)` với `value` là `RedisValue`. Kiểu này chuyển ngầm được sang cả `string` lẫn `byte[]`, nên trình biên dịch không chọn được overload.
**[Suy luận]** Cách sửa thường dùng là ép kiểu rõ, ví dụ `(string)value!` ở năm chỗ trên. Chưa sửa vì vai trò chỉ audit.
**[Suy luận]** Vì `Arily.Application` lỗi, các project phụ thuộc (HttpApi, Host, test) chưa được biên dịch và chưa biết có lỗi khác. Lỗi do commit `8d621b8` ("Redis caching services").

## 6. Giới hạn của audit

- Chỉ đọc các AppService trong module Collection, Finance, Sales, Inventory, và các entity chính. Không đọc hết 283 dòng `ArilyDbContextModelBuilderExtensions.cs`, `FarmerAppService`, `CustomerAppService`, các controller còn lại.
- Chưa chạy test và chưa chạy DbMigrator.
- Phần kết luận "KHÔNG THẤY" dựa trên danh sách file và grep trong `src/` và `test/`.
