# 04 – Rà soát pháp lý / tuân thủ Việt Nam

Ngày rà soát: 2026-12-29. Người rà: SCOUT (Kiro). Không sửa code.

**Cách đọc.** Mục "Thấy trong code" có kèm `đường/dẫn:dòng`. Mục "Pháp lý" là hiểu biết của người rà, chưa tra nguồn gốc, nên số hiệu, ngày hiệu lực và ngưỡng đều coi là **(cần kiểm chứng)** trừ khi ghi khác. Trước khi đưa vào hợp đồng, tài liệu bán hàng hoặc quyết định thiết kế, cần luật sư hoặc kế toán thuế xác nhận. Đây không phải tư vấn pháp lý.

## 0. Hiện trạng dữ liệu trong code (thấy trong code)

| Entity | Trường liên quan tuân thủ | Bằng chứng |
|---|---|---|
| `Farmer` | FullName, NickName, PhoneNumber (bắt buộc), Province/District/Ward/Address, Latitude/Longitude, ReputationScore (điểm uy tín nội bộ) | `src/Arily.Domain/Crm/Farmer.cs:11-23` |
| `Farmer` | KHÔNG THẤY số CCCD, ngày cấp, nơi cấp, tài khoản ngân hàng | grep `cccd\|citizen\|nationalid\|bank` trong `src/*.cs` chỉ ra `PaymentMethod` và OpenIddict, không có field danh tính |
| `FarmerGarden` | AreaHectare, EstimatedYieldKg, Latitude/Longitude (điểm đơn). KHÔNG THẤY polygon, mã số vùng trồng, chứng nhận VietGAP/GlobalGAP | `src/Arily.Domain/Crm/FarmerGarden.cs:15-23` |
| `Customer` | FullName, PhoneNumber, Email, CustomerType (Vựa/Chợ/Siêu thị/DN), Address. KHÔNG THẤY mã số thuế, tên pháp nhân, người đại diện | `src/Arily.Domain/Crm/Customer.cs:11-21` |
| `PurchaseOrder` | FarmerId, GardenId?, ProductId, PurchaseDate, UnitPrice, GrossAmount, AdvanceAmount, LossAmount, NetPayableAmount | `src/Arily.Domain/Collection/PurchaseOrder.cs:12-36` |
| `WeighingTicket` | TicketNo, Gross/Tare/NetWeightKg, WeighedAt, PrintedAt. KHÔNG THẤY số hiệu cân, kỳ kiểm định, người cân | `src/Arily.Domain/Collection/WeighingTicket.cs:11-25` |
| `PurchaseAdvance` | `PaymentMethod` là `string` ("Cash, BankTransfer, EWallet"), không phải enum | `src/Arily.Domain/Collection/PurchaseAdvance.cs:15-16`; DB `HasMaxLength(50)` ở `src/Arily.EntityFrameworkCore/EntityFrameworkCore/ArilyDbContextModelBuilderExtensions.cs:192` |
| `SalesOrder` | OrderNo, CustomerId, Total/Discount/Net/Paid/DebtAmount. KHÔNG THẤY thuế suất, tiền thuế, trạng thái hóa đơn, phương thức thanh toán | `src/Arily.Domain/Sales/SalesOrder.cs:12-26` |
| `FarmerDebtLedger` | Sổ công nợ, mỗi dòng 1 phát sinh, có RunningBalance, ReferenceNo | `src/Arily.Domain/Finance/FarmerDebtLedger.cs:12-27` |
| `Lot` | LotCode, PurchaseOrderId, FarmerId, ProductId. KHÔNG THẤY mã vùng trồng, mã cơ sở đóng gói, ngày thu hoạch, thị trường đích | `src/Arily.Domain/Inventory/Lot.cs:11-26` |
| Toàn bộ | KHÔNG THẤY entity hóa đơn, consent, cân (Scale), nhà cung cấp HĐĐT. KHÔNG THẤY mã hóa trường (chỉ có `IsEncrypted` của ABP SettingManagement) | grep `invoice\|consent\|scale\|calibrat\|encrypt` |
| Cơ sở chung | Tất cả kế thừa `FullAuditedAggregateRoot` (có soft delete và audit người tạo/sửa/xóa) và `IMultiTenant` | các file trên |

Ghi chú: commit gần nhất thêm "Redis caching services" (`git log`). Chưa mở code cache. Nếu cache lưu DTO có SĐT hoặc địa chỉ nông dân thì cache nằm trong phạm vi bảo vệ dữ liệu cá nhân (suy luận, chưa kiểm tra).

---

## 1. Hóa đơn / chứng từ

### 1.1 Văn bản (cần kiểm chứng toàn bộ)
- NĐ 123/2020/NĐ-CP về hóa đơn, chứng từ. Bắt buộc dùng HĐĐT từ 01/07/2022.
- TT 78/2021/TT-BTC hướng dẫn NĐ 123/2020.
- NĐ 70/2025/NĐ-CP sửa đổi NĐ 123/2020. Hiệu lực khoảng 01/06/2025. Nội dung chính theo hiểu biết: HĐĐT khởi tạo từ máy tính tiền, quy định về hộ/cá nhân kinh doanh, bổ sung thông tin người mua (như mã định danh) trên hóa đơn.
- TT 32/2025/TT-BTC hướng dẫn thi hành sau NĐ 70/2025. Hiệu lực khoảng 01/06/2025.
- Bảng kê thu mua hàng hóa không có hóa đơn: mẫu **01/TNDN** (TT 78/2014/TT-BTC, sửa bởi TT 96/2015/TT-BTC). Luật Thuế TNDN mới (hiệu lực khoảng 01/10/2025) và văn bản hướng dẫn có thể đã thay đổi hồ sơ này. Chưa nắm chắc, phải tra lại.
- Luật Kế toán 2015: lưu trữ chứng từ kế toán thường 10 năm.

### 1.2 Bảng kê mua hàng nông sản: sản phẩm cần xuất gì
Theo hiểu biết, bảng kê dùng khi mua trực tiếp từ người sản xuất, nông dân không có hóa đơn. Nội dung thường gồm: ngày mua, họ tên + địa chỉ + **số CCCD** người bán, tên hàng, ĐVT, số lượng, đơn giá, thành tiền, chữ ký người mua, người bán, thủ trưởng đơn vị. (Chi tiết biểu mẫu cần kiểm chứng.)

Mâu thuẫn cần xử lý: bảng kê có thể đòi CCCD người bán, nhưng `Farmer` chưa có trường này (xem mục 0). Nếu thêm CCCD thì kéo theo nghĩa vụ ở mục 4 (nhạy cảm hơn SĐT, cần consent riêng, mã hóa). Đề xuất: CCCD là trường tùy chọn, thu khi tenant bật tính năng "xuất bảng kê", mã hóa lưu trữ, che khi hiển thị.

Gợi ý thiết kế: bảng kê gom theo kỳ (ngày/tuần/tháng) từ `PurchaseOrder` + `PurchaseOrderDetail` đã chốt, hoặc theo từng `PurchaseOrder`. Xuất PDF/Excel đúng mẫu, đánh số liên tục, khóa sau khi chốt (không sửa, chỉ hủy + lập lại, có audit).

### 1.3 Bán cho doanh nghiệp: cần hóa đơn
- Khi bán cho DN/siêu thị, bên mua thường cần HĐĐT để khấu trừ/hạch toán chi phí.
- Thuế GTGT: nông sản trồng trọt chưa qua chế biến thường thuộc diện không chịu thuế GTGT ở khâu thương mại theo Luật Thuế GTGT 2024 (hiệu lực khoảng 01/07/2025). Điều khoản cụ thể và điều kiện (chưa qua chế biến, hoặc chỉ sơ chế thông thường) cần kế toán xác nhận. Hóa đơn vẫn phải lập; dòng thuế ghi "không chịu thuế".
- Thanh toán từ ngưỡng 5 triệu đồng/hóa đơn phải không dùng tiền mặt mới được khấu trừ GTGT đầu vào (ngưỡng cần kiểm chứng).

### 1.4 Tích hợp nhà cung cấp HĐĐT
Nhà cung cấp phổ biến: VNPT Invoice, Viettel S-Invoice, MISA meInvoice, BKAV eHoadon, FPT eInvoice. Giá và API phải tra trực tiếp từ nhà cung cấp, chưa kiểm chứng ở đây.
Hướng đề xuất: một interface `IEInvoiceProvider` (Issue/Cancel/Adjust/Lookup) + adapter theo nhà cung cấp. Mỗi tenant tự cấu hình tài khoản và chứng thư số của mình, vì người bán là tenant, không phải Arily. Arily chỉ chuyển dữ liệu và lưu số hóa đơn, mã tra cứu, mã CQT, trạng thái.

---

## 2. Thuế hộ kinh doanh (cơ hội bán tính năng)

### 2.1 Văn bản (cần kiểm chứng)
- Bỏ thuế khoán hộ/cá nhân kinh doanh từ 01/01/2026, chuyển sang kê khai theo doanh thu thực tế. Cơ sở theo hiểu biết: Nghị quyết 198/2025/QH15 (kinh tế tư nhân) và các văn bản sửa Luật/Nghị định/Thông tư thuế 2025. Số hiệu văn bản hướng dẫn cụ thể: KHÔNG CHẮC.
- Ngưỡng doanh thu miễn thuế và ngưỡng bắt buộc HĐĐT từ máy tính tiền (khoảng 1 tỷ đồng/năm theo NĐ 70/2025) đều cần kiểm chứng.
- Chế độ sổ kế toán hộ kinh doanh: thông tư mới của Bộ Tài chính (số hiệu không chắc).

### 2.2 Tác động tới thương lái hộ kinh doanh
Phần lớn khách mục tiêu của Arily (thương lái, vựa nhỏ) là hộ kinh doanh. Từ 2026 họ cần ghi nhận doanh thu theo từng giao dịch, và nếu vượt ngưỡng thì dùng HĐĐT khởi tạo từ máy tính tiền. Đây là điểm bán hàng chính.

Cơ hội tính năng (nên có):
- Sổ doanh thu/chi phí tự động từ `SalesOrder` và `PurchaseOrder` theo mẫu sổ hộ kinh doanh.
- Báo cáo doanh thu theo kỳ để kê khai (quý/năm), cảnh báo khi gần ngưỡng.
- Xuất HĐĐT tích hợp (mục 1.4), đóng gói như gói "Hộ kinh doanh tuân thủ 2026".
- Xuất bảng kê thu mua (mục 1.2).

Lưu ý: Arily không nộp thuế hộ và không thay kế toán. Chỉ cung cấp dữ liệu và báo cáo.

---

## 3. Thanh toán không tiền mặt

### 3.1 Văn bản (cần kiểm chứng)
- NĐ 52/2024/NĐ-CP về thanh toán không dùng tiền mặt (hiệu lực khoảng 01/07/2024).
- Luật Các tổ chức tín dụng 2024. Quy định về trung gian thanh toán, ví điện tử: tổ chức làm ví/trung gian thanh toán phải có giấy phép NHNN.
- Quy tắc thuế: chi từ ngưỡng 20 triệu đồng/lần cần chứng từ không dùng tiền mặt để được tính chi phí TNDN (ngưỡng cần kiểm chứng). Có thể có ngoại lệ khi mua nông sản trực tiếp từ người sản xuất, không chắc, phải tra.
- VietQR do NAPAS (và ngân hàng) công bố chuẩn. Chi tiết kỹ thuật cần lấy từ tài liệu NAPAS.

### 3.2 Ranh giới Arily
Arily KHÔNG giữ tiền, không là ví, không thu hộ/chi hộ qua tài khoản của Arily. Giữ ranh giới này để không rơi vào diện cấp phép trung gian thanh toán (đánh giá của người rà, cần luật sư xác nhận).
- Chấp nhận: sinh mã VietQR đích là tài khoản của tenant, ghi nhận đối soát (webhook từ cổng/ngân hàng), lưu bằng chứng giao dịch.
- Thận trọng: "chi hộ" nông dân hàng loạt qua API ngân hàng. Nếu tiền đi qua tài khoản do Arily đứng tên thì có rủi ro. Nếu dùng tài khoản của tenant với API ngân hàng/đối tác có phép, rủi ro thấp hơn nhưng vẫn phải xác nhận.
- Arily cũng nên tránh ký hợp đồng dạng nhận tiền từ tenant rồi chuyển tiếp cho nông dân.

### 3.3 Điểm code
`PurchaseAdvance.PaymentMethod` hiện là `string` tự do (`src/Arily.Domain/Collection/PurchaseAdvance.cs:16`). Nên chuyển enum `PaymentMethod` dùng chung cho tạm ứng, thanh toán mua, thu tiền bán. `SalesOrder` chưa có phương thức thanh toán (xem mục 0), cần thêm cùng bảng thanh toán để chứng minh không dùng tiền mặt khi cần.

---

## 4. Dữ liệu cá nhân

### 4.1 Văn bản (cần kiểm chứng)
- NĐ 13/2023/NĐ-CP về bảo vệ dữ liệu cá nhân (hiệu lực 01/07/2023).
- Luật Bảo vệ dữ liệu cá nhân 2025 (số hiệu khoảng 91/2025/QH15), hiệu lực 01/01/2026 theo thông tin người dùng giao. Mối quan hệ với NĐ 13/2023 (thay thế hay cùng tồn tại) và nghị định hướng dẫn kèm theo: KHÔNG CHẮC.
- Luật Dữ liệu 2024 (khoảng 60/2024/QH15, hiệu lực khoảng 01/07/2025).
- Luật An ninh mạng 2018 + NĐ 53/2022: yêu cầu lưu trữ dữ liệu tại Việt Nam trong một số trường hợp. Có thể đã có luật mới thay thế. Cần kiểm chứng.

### 4.2 Vai trò
Suy luận: tenant (thương lái) là bên kiểm soát dữ liệu của nông dân. Arily là bên xử lý thay tenant, và là bên kiểm soát dữ liệu tài khoản người dùng của chính tenant. Cần hợp đồng xử lý dữ liệu (DPA) trong điều khoản dịch vụ, và nghĩa vụ hỗ trợ tenant đáp ứng quyền của chủ thể.

### 4.3 Phân loại dữ liệu trong sản phẩm (suy luận, cần kiểm chứng)
- Cơ bản: họ tên, SĐT, địa chỉ, số CCCD (nếu thêm).
- Có thể nhạy cảm theo định nghĩa luật: dữ liệu vị trí (Latitude/Longitude của `Farmer`, `FarmerGarden`), thông tin tài chính/tài khoản ngân hàng (nếu thêm). Công nợ + điểm uy tín (`ReputationScore`) là dữ liệu đánh giá cá nhân, nên coi như nhạy cảm khi thiết kế.

### 4.4 Yêu cầu cụ thể cho code

| # | Yêu cầu | Thiết kế gợi ý |
|---|---|---|
| 1 | Đồng ý có ghi nhận | Entity `PersonalDataConsent` (SubjectType/SubjectId, Purpose, Version văn bản, GrantedAt, Channel [giấy/OTP/ký tên], EvidenceFileId, WithdrawnAt). Nông dân thường không dùng app nên cần tenant xác nhận đã thu consent, kèm tải ảnh/biên bản. |
| 2 | Mục đích xử lý | Danh mục Purpose cố định (thu mua, công nợ, bảng kê thuế, truy xuất). Không dùng dữ liệu cho mục đích khác (ví dụ chấm điểm tín dụng liên-tenant). |
| 3 | Tối thiểu hóa | CCCD, ngày cấp, nơi cấp là tùy chọn, bật theo tính năng. SĐT hiện bắt buộc (`Farmer.cs:14`), cân nhắc cho phép trống. |
| 4 | Mã hóa trường nhạy cảm | Value converter EF Core (AES-GCM, khóa trong KMS/Key Vault, không để trong appsettings) cho CCCD, số tài khoản. Cột tìm kiếm dùng blind index (HMAC), không mã hóa tất định thuần. |
| 5 | Che dữ liệu | DTO mặc định che CCCD/SĐT (`090****123`), quyền riêng mới được xem đầy đủ. |
| 6 | Audit truy cập | Bật ABP Auditing cho truy cập và export dữ liệu cá nhân (đọc, không chỉ ghi). Log không chứa CCCD/SĐT thô. |
| 7 | Export | API xuất toàn bộ dữ liệu của một chủ thể (JSON/CSV) để đáp ứng quyền truy cập/sao chép. |
| 8 | Xóa / ẩn danh | `FullAuditedAggregateRoot` chỉ soft delete (`IsDeleted`), dữ liệu vẫn nằm trong DB. Cần quy trình **ẩn danh hóa** thật (ghi đè FullName/SĐT/Address/Lat/Long/CCCD) nhưng giữ `FarmerDebtLedger`, `PurchaseOrder` vì còn nghĩa vụ lưu chứng từ kế toán (khoảng 10 năm, mục 1.1). Văn bản chính sách phải nói rõ ngoại lệ này. |
| 9 | Thời hạn lưu | Cấu hình retention theo tenant và theo loại dữ liệu; job dọn dẹp định kỳ. |
| 10 | Lưu trữ trong nước | Hosting DB, backup, Redis, file storage đặt tại Việt Nam. Kiểm tra Redis cache (commit `8d621b8`) không chứa PII dài hạn, có TTL. |
| 11 | Cách ly đa tenant | Dữ liệu một tenant không lộ sang tenant khác (đã có `IMultiTenant`); bổ sung test kiểm tra rò rỉ. Cẩn thận `ReputationScore` và công nợ nếu sau này làm tính năng dùng chung. |
| 12 | Sự cố | Quy trình thông báo vi phạm dữ liệu cho cơ quan chức năng (thời hạn theo luật, cần kiểm chứng: NĐ 13 nêu 72 giờ). |
| 13 | Hồ sơ đánh giá tác động (DPIA) | NĐ 13/2023 yêu cầu lập hồ sơ đánh giá tác động xử lý dữ liệu cá nhân và gửi Bộ Công an (cần kiểm chứng ai phải làm: tenant hay Arily hay cả hai). |
| 14 | Người dưới 16 tuổi, dữ liệu trẻ em | Nông dân đa số là người lớn. KHÔNG CHẮC cần xử lý. Chưa đưa vào thiết kế. |

---

## 5. Truy xuất nguồn gốc và xuất khẩu

### 5.1 Văn bản (cần kiểm chứng toàn bộ)
- Luật Trồng trọt 2018 (31/2018/QH14, hiệu lực 01/01/2020) và nghị định hướng dẫn về mã số vùng trồng, cơ sở đóng gói. Cơ quan phụ trách: Cục Bảo vệ thực vật (nay có thể là Cục Trồng trọt và Bảo vệ thực vật sau sáp nhập Bộ 2025, KHÔNG CHẮC).
- Nghị định thư xuất khẩu chính ngạch sang Trung Quốc: sầu riêng (ký 2022), chuối (ký 2022), và các mặt hàng khác. Yêu cầu chung: mã số vùng trồng (PUC) và mã số cơ sở đóng gói (PHC) đăng ký với GACC (Hải quan Trung Quốc).
- Kiểm cadimi (Cd) và vàng O (Basic Yellow 2) với sầu riêng xuất sang Trung Quốc: áp dụng từ khoảng 2025. Mức giới hạn, quy trình lấy mẫu, phòng thử nghiệm được chỉ định: KHÔNG CHẮC, tra Cục BVTV/GACC.
- VietGAP (TCVN 11892), GlobalGAP: tiêu chuẩn tự nguyện, thường là yêu cầu của người mua.
- **EUDR** (Quy định EU 2023/1115): chống phá rừng, áp dụng cà phê, cacao, cao su, gỗ, dầu cọ, đậu tương, gia súc và sản phẩm liên quan. Theo hiểu biết, ngày áp dụng đã bị hoãn nhiều lần: gần nhất khoảng 30/12/2026 cho doanh nghiệp lớn/vừa và 30/06/2027 cho doanh nghiệp nhỏ/siêu nhỏ. Hôm nay là 2026-12-29, nên **phải kiểm chứng ngay** có lần hoãn/đơn giản hóa nào nữa không và điều kiện cụ thể (cutoff 31/12/2020, thông tin định vị lô đất, tuyên bố thẩm định hợp lệ).
- Truy xuất nguồn gốc quốc gia: Quyết định 100/QĐ-TTg (2019) về đề án; cổng truy xuất nguồn gốc sản phẩm hàng hóa quốc gia (đơn vị vận hành: Bộ KH&CN + GS1 VN, KHÔNG CHẮC). Yêu cầu tích hợp API công khai: chưa biết, tra.
- TCVN 12850 (truy xuất nguồn gốc, chuỗi cung ứng nông sản thực phẩm, theo hiểu biết). Mã số tiêu chuẩn và nội dung phải kiểm chứng.

### 5.2 Khoảng trống trong code (thấy trong code)
- `FarmerGarden` chỉ có tọa độ điểm, không có mã số vùng trồng, polygon, chứng nhận (`FarmerGarden.cs:15-23`).
- `Lot` không có mã vùng trồng, mã cơ sở đóng gói, ngày thu hoạch, thị trường đích (`Lot.cs:11-26`).
- Có liên kết `PurchaseOrder.GardenId?` (`PurchaseOrder.cs:15`) nhưng nullable, nên không đảm bảo truy ngược về vườn. `Lot` chỉ có `FarmerId`, không có `GardenId`.

### 5.3 Gợi ý
- Thêm vào `FarmerGarden`: `GrowingAreaCode` (mã số vùng trồng), `GeoJsonBoundary` hoặc polygon (EUDR cần định vị lô đất, polygon với lô đất lớn, điểm với lô nhỏ, ngưỡng cần kiểm chứng), `CertificationType/No/ExpiryDate` (VietGAP, GlobalGAP), `PlantingDate`, `LastHarvestDate`.
- Thêm vào `Lot`: `GardenId`, `HarvestDate`, `PackingFacilityCode`, `DestinationMarket`, `CadmiumTestRef`/`LabReportFileId`.
- Báo cáo truy xuất: từ lô → vườn → nông dân, xuất mã QR/PDF. Phải chú ý quyền riêng tư: không in SĐT/CCCD nông dân lên trang truy xuất công khai.
- Khóa lô khi vườn hết hạn chứng nhận hoặc mã vùng bị thu hồi (cảnh báo, không cưỡng chế cứng, trừ khi tenant bật).

---

## 6. Cân đo

### 6.1 Văn bản (cần kiểm chứng)
- Luật Đo lường 2011 (04/2011/QH12, hiệu lực 01/07/2012).
- NĐ 86/2012/NĐ-CP hướng dẫn Luật Đo lường, và các thông tư của Bộ KH&CN về phương tiện đo nhóm 2 (số hiệu không chắc, ví dụ TT 23/2013/TT-BKHCN).
- Cân dùng trong mua bán, thanh toán thuộc phương tiện đo nhóm 2: phải **kiểm định** trước khi đưa vào sử dụng, định kỳ, và sau sửa chữa. Chu kỳ phổ biến khoảng 12 tháng cho nhiều loại cân (cần kiểm chứng theo từng loại). Kết quả: tem/giấy chứng nhận kiểm định.
- Xử phạt vi phạm đo lường: nghị định xử phạt trong lĩnh vực tiêu chuẩn đo lường chất lượng (khoảng NĐ 119/2017, sửa đổi sau, KHÔNG CHẮC).

### 6.2 Khoảng trống (thấy trong code)
`WeighingTicket` không lưu cân nào đã dùng, không có kỳ kiểm định (`WeighingTicket.cs:11-25`). Nếu có tranh chấp với nông dân hoặc thanh tra đo lường, phiếu cân không chứng minh được cân hợp lệ.

### 6.3 Gợi ý
- Entity mới `Scale` (tenant, Code, Name, Model, SerialNo, MaxCapacityKg, Division/độ chia, AccuracyClass, CertificateNo, VerifiedAt, ValidUntil, VerifierOrg, CertificateFileId, Status).
- `WeighingTicket.ScaleId` (bắt buộc với phiếu mới) + snapshot `ScaleCode`, `ScaleCertificateNo`, `ScaleValidUntil` tại thời điểm cân để phiếu cũ không đổi khi cân được kiểm định lại.
- Khi `WeighedAt > ValidUntil`: cảnh báo trên UI, tùy tenant cho phép chặn. In số hiệu cân và hạn kiểm định lên phiếu cân.
- Nhắc kiểm định sắp hết hạn (30/15/7 ngày).
- Ghi ai cân (`CreatorId` đã có từ audit), có thể thêm chữ ký/xác nhận của nông dân.

---

## 7. Bảng tổng hợp

Mức ưu tiên: **Bắt buộc** (luật bắt buộc, có thể xử phạt hoặc mất khả năng sử dụng dữ liệu), **Nên có** (giảm rủi ro hoặc là điều kiện thực tế của khách), **Cơ hội** (tính năng bán được). Phân loại là đánh giá của người rà, chưa qua pháp chế. Dữ liệu "Bắt buộc" với tenant có thể chưa là nghĩa vụ trực tiếp của Arily.

| # | Yêu cầu | Văn bản (cần kiểm chứng) | Mức ưu tiên | Tác động code cụ thể |
|---|---|---|---|---|
| 1 | Lập HĐĐT khi bán cho DN | NĐ 123/2020, NĐ 70/2025, TT 78/2021, TT 32/2025 | Bắt buộc (với tenant có nghĩa vụ xuất HĐ) | Entity `EInvoice` (Provider, Series, No, LookupCode, TaxAuthorityCode, Status, XML/PDF ref) gắn `SalesOrder`; `SalesOrder` thêm TaxRate/TaxAmount/PaymentMethod; `Customer` thêm TaxCode, LegalName, TaxAddress, BuyerEmail |
| 2 | Tích hợp nhà cung cấp HĐĐT | Nhà cung cấp VNPT/Viettel/MISA/BKAV | Cơ hội | `IEInvoiceProvider` + adapter; cấu hình theo tenant (khóa/chứng thư số lưu mã hóa) |
| 3 | Bảng kê thu mua nông sản không hóa đơn | Mẫu 01/TNDN (TT 78/2014, TT 96/2015) và văn bản mới | Bắt buộc (nếu tenant chi phí cần hợp lệ) | Entity `PurchaseStatement` + Lines từ `PurchaseOrder`; xuất PDF/Excel đúng mẫu; khóa sau khi chốt; `Farmer` thêm IdNumber (mã hóa), IdIssuedDate, IdIssuedPlace (tùy chọn) |
| 4 | Lưu trữ chứng từ | Luật Kế toán 2015 (khoảng 10 năm) | Bắt buộc | Chính sách retention: không hard delete `PurchaseOrder`, `FarmerDebtLedger`, `SalesOrder`, `EInvoice` trong thời hạn; ngoại lệ ẩn danh PII |
| 5 | Kê khai hộ kinh doanh theo doanh thu, sổ sách | Bỏ thuế khoán từ 01/01/2026; thông tư sổ hộ KD | Cơ hội | Module báo cáo "Sổ doanh thu/chi phí hộ KD", cảnh báo ngưỡng doanh thu; đọc từ `SalesOrder`/`PurchaseOrder` |
| 6 | HĐĐT từ máy tính tiền (hộ KD vượt ngưỡng) | NĐ 70/2025, TT 32/2025 | Cơ hội | Chế độ bán lẻ/POS phát hành HĐ từ từng giao dịch; dùng cùng `IEInvoiceProvider` |
| 7 | Thanh toán không tiền mặt khi đủ ngưỡng | NĐ 52/2024; quy định thuế (5 triệu GTGT, 20 triệu TNDN) | Nên có | Enum `PaymentMethod` thay `string` (`PurchaseAdvance.cs:16`); bảng thanh toán (Amount, Method, BankRef, PaidAt, EvidenceFileId); cảnh báo khi tiền mặt vượt ngưỡng |
| 8 | Không giữ tiền / không làm trung gian thanh toán | Luật Các TCTD 2024, NĐ 52/2024 | Bắt buộc (ranh giới sản phẩm) | VietQR đích tài khoản tenant; webhook đối soát; không có luồng tiền qua tài khoản Arily; rà lại hợp đồng với đối tác thanh toán |
| 9 | VietQR / đối soát ngân hàng | Chuẩn VietQR của NAPAS | Cơ hội | Sinh QR theo `SalesOrder`/`PurchaseOrder`; trường `BankTransactionRef` để đối soát tự động |
| 10 | Consent và mục đích xử lý dữ liệu cá nhân | NĐ 13/2023; Luật BVDLCN 2025 (hiệu lực 01/01/2026) | Bắt buộc | Entity `PersonalDataConsent`; chặn thu CCCD khi chưa có consent; điều khoản DPA tenant-Arily |
| 11 | Bảo mật CCCD/SĐT/vị trí | NĐ 13/2023; Luật BVDLCN 2025 | Bắt buộc | Mã hóa trường (EF value converter + KMS), blind index tìm kiếm, DTO che dữ liệu, log không chứa PII, TTL cho cache Redis |
| 12 | Audit truy cập/export dữ liệu cá nhân | NĐ 13/2023 | Nên có | ABP Auditing bật cho đọc/export; báo cáo ai đã xem/xuất dữ liệu nông dân |
| 13 | Quyền truy cập/sao chép/xóa | NĐ 13/2023; Luật BVDLCN 2025 | Bắt buộc | API export theo `FarmerId`; quy trình ẩn danh hóa (ghi đè PII, giữ sổ nợ); soft delete hiện tại (`FullAuditedAggregateRoot`) không đủ |
| 14 | Lưu trữ trong nước, chuyển dữ liệu ra nước ngoài | Luật An ninh mạng + NĐ 53/2022; NĐ 13/2023 | Bắt buộc (nếu thuộc diện) | Hosting/backup/Redis/storage tại VN; không dùng dịch vụ nước ngoài lưu PII khi chưa có hồ sơ chuyển dữ liệu |
| 15 | Hồ sơ đánh giá tác động xử lý dữ liệu | NĐ 13/2023 | Bắt buộc (cần xác định chủ thể) | Không tác động code; tài liệu/quy trình pháp chế |
| 16 | Mã số vùng trồng, cơ sở đóng gói | Luật Trồng trọt 2018; Nghị định thư TQ | Nên có (Bắt buộc với tenant xuất khẩu) | `FarmerGarden.GrowingAreaCode`, certification fields; `Lot.PackingFacilityCode`, `HarvestDate`, `DestinationMarket`, `GardenId` |
| 17 | Kiểm Cd/vàng O sầu riêng | Yêu cầu GACC/Cục BVTV (khoảng 2025) | Nên có (xuất TQ) | `Lot` gắn kết quả thử nghiệm (`LabReport`: Lot, Analyte, Value, Result, FileId, TestedAt); chặn xuất lô thiếu kết quả (tùy tenant) |
| 18 | VietGAP / GlobalGAP | TCVN 11892, GlobalGAP | Nên có | Chứng nhận gắn `FarmerGarden` (loại, số, hạn); lọc nguồn hàng theo chứng nhận |
| 19 | EUDR | Quy định EU 2023/1115 (lịch hoãn cần kiểm chứng ngay) | Cơ hội (Bắt buộc với tenant xuất EU cà phê/cacao/cao su) | `FarmerGarden` polygon + `PlantingDate/LandUseSince`; `Lot` truy ngược về vườn; xuất báo cáo thẩm định (due diligence) |
| 20 | Truy xuất quốc gia / TCVN 12850 | QĐ 100/QĐ-TTg; TCVN 12850 | Cơ hội | Mã truy xuất theo `Lot` (QR), xuất dữ liệu chuẩn; tích hợp cổng quốc gia (chưa rõ API) |
| 21 | Cân kiểm định, ghi số hiệu cân/kỳ kiểm định | Luật Đo lường 2011; NĐ 86/2012; thông tư đo lường | Bắt buộc (tenant dùng cân mua bán) | Entity `Scale`; `WeighingTicket.ScaleId` + snapshot ScaleCode/CertificateNo/ValidUntil; cảnh báo/chặn khi quá hạn; in lên phiếu cân |

---

## 8. Việc cần kiểm chứng trước (ưu tiên)
1. EUDR: lịch áp dụng hiện hành (30/12/2026 có hiệu lực không, có đơn giản hóa thêm không).
2. Luật BVDLCN 2025: số hiệu, quan hệ với NĐ 13/2023, nghĩa vụ DPIA, thời hạn thông báo sự cố, định nghĩa dữ liệu nhạy cảm (vị trí, tài chính).
3. Bảng kê thu mua: mẫu hiện hành sau Luật Thuế TNDN mới, có bắt buộc ghi CCCD không.
4. Thuế hộ kinh doanh 2026: ngưỡng miễn thuế, ngưỡng bắt buộc HĐĐT từ máy tính tiền, mẫu sổ sách.
5. Thanh toán: ngưỡng tiền mặt (GTGT 5 triệu, TNDN 20 triệu), ngoại lệ mua nông sản từ người sản xuất; ranh giới "chi hộ" so với trung gian thanh toán.
6. Cân: chu kỳ kiểm định theo từng loại cân, văn bản đo lường còn hiệu lực.
7. Cd/vàng O: ngưỡng và quy trình hiện hành do Cục BVTV/GACC công bố.
