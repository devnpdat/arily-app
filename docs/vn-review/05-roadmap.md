# 05 – Lộ trình Arily giúp nông dân Việt

Ngày lập: 29/12/2026. Tổng hợp từ 00 (sự kiện đã kiểm chứng), 01 (audit code), 02 (thị trường), 03 (giá trị nông dân), 04 (tuân thủ). Không đọc lại code.

Quy ước: **[ĐÃ KC]** = có trong `00-verified-facts.md` (ưu tiên hơn mọi nhãn [CKC] ở 02/04). **[Code]** = thấy trong 01. **[Giả thuyết]** = chưa kiểm chứng, cần thực địa hoặc luật sư. Khi 00 và 04 khác nhau thì theo 00 (ví dụ NĐ 356/2025 thay NĐ 13/2023; EUDR theo Reg. 2025/2650).

---

## 1. Tóm tắt điều hành

- **Định vị:** "Sổ cái thu mua cầm tay cho thương lái và vựa": cân tại vườn, tạm ứng và công nợ minh bạch, phiếu in và phiếu gửi nông dân, chạy được khi mất mạng (02 §5.1). Không làm sàn giao dịch, không làm blockchain truy xuất. [Giả thuyết, cần phỏng vấn]
- **Đối thủ [ĐÃ KC]:** chưa thấy sản phẩm kết hợp cân + công nợ nông dân + thu mua. Có Sapo, MISA eShop (bán lẻ vật tư/nông sản) và vài app iOS chỉ cân + lịch sử. Khoảng trống còn đó, nhưng KiotViet/MISA có thể thêm module thu mua.
- **Beachhead (giả thuyết):** vựa và thương lái sầu riêng/trái cây ở ĐBSCL, thêm cà phê Tây Nguyên làm mũi thứ hai. Chọn một ngành hàng làm chính sau vòng phỏng vấn (mục 4).
- **Ba rủi ro lớn nhất:**
  1. **Lõi tiền chưa chạy.** Build `main` đang lỗi (5 lỗi CS0121, `RedisService.cs`), sổ công nợ không có chỗ nào ghi, 0 test nghiệp vụ, không idempotency (01 H1–H4). Số công nợ hiện luôn bằng 0.
  2. **Thương lái không muốn minh bạch.** Họ có lợi từ sự mập mờ (ép giá, trừ tạp chất tuỳ ý). Nếu không thấy lợi ích giữ nguồn hàng thì không dùng, nông dân cũng không có gì để xem (03 §2).
  3. **Pháp lý dữ liệu và thanh toán.** Luật 91/2025 + NĐ 356/2025 đã hiệu lực 01/01/2026 [ĐÃ KC]. Gửi SĐT, công nợ, vị trí nông dân ra Zalo/SMS khi chưa có consent là rủi ro trực tiếp. Arily không được giữ hay chi hộ tiền (04 §3.2).
- **Nguyên tắc:** minh bạch cho nông dân = lợi thế cho thương lái. Tính năng hướng nông dân là sản phẩm phụ của dữ liệu thương lái đã nhập, thương lái không phải nhập thêm. Minh bạch giúp giữ nguồn hàng đầu vụ, giảm cãi cân/nợ, và là điều kiện để bán cho DN/xuất khẩu.
- **Khách hàng trả tiền là thương lái.** Nông dân không trả tiền, không tạo tài khoản; vào bằng link một lần.

---

## 2. Khoảng cách hiện trạng code ↔ nhu cầu thị trường

| # | Nhu cầu (nguồn) | Hiện trạng code (01) | Khoảng cách | Hạng mục |
|---|---|---|---|---|
| 1 | Build chạy được | Build FAILED, 5 lỗi CS0121 ở `Redis/RedisService.cs:41,61,86,145,153` | Chặn mọi việc khác | P0-01 |
| 2 | Công nợ nông dân đúng | Ledger chỉ có Get/List, không có chỗ tạo; tạm ứng, hao hụt không nối vào `PurchaseOrder` (H2) | Thiếu toàn bộ luồng ghi | P0-03, P0-04 |
| 3 | Chứng từ không trùng khi mất mạng | Không có `ClientRequestId`/unique index; gửi lại tạo bản ghi thứ hai (H3) | Thiếu idempotency | P0-05 |
| 4 | Tiền tính đúng đồng | Không có `Math.Round`, cột `numeric(18,2)` (M1) | Thiếu làm tròn VND | P0-06 |
| 5 | Cân đúng | Net = Gross − Tare, không kiểm tra, có thể âm (H5) | Thiếu validate | P0-07 |
| 6 | Trừ tạp chất, độ ẩm (lúa, cà phê) | Không có trường; `DefaultLossRate` chưa nối vào tiền | Thiếu | P1-06 |
| 7 | Tạ/tấn | Chỉ kg; `UnitOfMeasure` không dùng để quy đổi | Thiếu | P1-07 |
| 8 | Phiếu gửi nông dân, link công nợ, khiếu nại | KHÔNG THẤY kênh gửi tin, token link, entity khiếu nại, ảnh cân (03 §0) | Thiếu hoàn toàn | P1-01…P1-03 |
| 9 | Thanh toán có chứng từ, VietQR | `PaymentMethod` là `string`; không có entity Payment | Thiếu | P0-04, P1-04 |
| 10 | Giá minh bạch | Giá có ở đơn/phiên, chưa có bảng giá niêm yết | Thiếu | P1-05 |
| 11 | Consent, che PII, mã hoá | KHÔNG THẤY consent, mã hoá trường; SĐT bắt buộc | Thiếu (bắt buộc) | P1-09, P1-11 |
| 12 | Cân được kiểm định | `WeighingTicket` không lưu cân dùng | Thiếu (bắt buộc với tenant dùng cân mua bán) | P1-10 |
| 13 | Vòng đời đơn mua, khoá chứng từ | Chỉ Get/List/Create/Delete; xoá cứng nhiều bảng (M3, M4) | Thiếu | P1-12 |
| 14 | Offline-first | Không có sync, không có mobile (H3, mục 2) | Thiếu; cũng chưa có app để in Bluetooth | P1-08, P2-01 |
| 15 | Bảng kê thu mua không hoá đơn | Không có `PurchaseStatement`; `Farmer` không có CCCD | Thiếu | P2-02 |
| 16 | Sổ doanh thu hộ KD (bỏ thuế khoán 01/01/2026 [ĐÃ KC]) | Không có báo cáo | Thiếu, là điểm bán | P2-03 |
| 17 | HĐĐT khi bán cho DN | `SalesOrder` không có dòng hàng, thuế, trạng thái HĐ; `TotalAmount` do client gửi (H6) | Thiếu | P2-04, P2-05 |
| 18 | Kho nối mua hàng | `Lot` không tạo/cộng `InventoryLot` (M2) | Thiếu, cần cho truy xuất | P2-06 |
| 19 | Truy xuất tới hộ, vùng trồng, EUDR [ĐÃ KC] | `FarmerGarden` chỉ có toạ độ điểm; `Lot` không có `GardenId` | Thiếu | P2-07, P3-01…P3-03, P3-08 |
| 20 | Hợp đồng bao tiêu, tín dụng | Không có | Thiếu, rủi ro pháp lý cao | P3-04, P3-07 |

---

## 3. Lộ trình theo giai đoạn

Mốc ngày là kế hoạch, chưa tính năng lực đội. Giai đoạn 1 chỉ có khoảng 10 tuần cho 12 hạng mục, là chỗ dễ trượt nhất (xem mục 6).

### Giai đoạn 0 – Nền tiền và cân (2 tuần: 29/12/2026 → 15/01/2027)

**Mục tiêu:** `main` build xanh, tiền và cân tính đúng, công nợ nông dân tự ghi từ chứng từ, không tạo trùng khi gửi lại.

| ID | Hạng mục | Tiêu chí xong (đo được) |
|---|---|---|
| P0-01 | Sửa build `main` (CS0121 ở `RedisService.cs`) | `dotnet build` ra 0 lỗi trên `main`; chạy lại và ghi kết quả test |
| P0-02 | Bộ test nền (xUnit): tiền, cân, vòng đời trạng thái, cô lập tenant | Có test cho từng hạng mục P0-03…P0-07 và 1 test tenant A không đọc được dữ liệu tenant B; chạy xanh |
| P0-03 | Sổ công nợ tự ghi từ phiếu cân, tạm ứng, thanh toán, hao hụt; cập nhật `AdvanceAmount/LossAmount/NetPayableAmount` | Ca mẫu: cân 1.000 kg × giá, ứng 2 lần, trả nốt → `RunningBalance` khớp tính tay; ghi trong cùng một unit of work; test pass |
| P0-04 | Bản ghi thanh toán (`Payment`) + enum `PaymentMethod` thay `string` | Tạm ứng và trả nốt đều tạo `Payment`; không còn `PaymentMethod` kiểu string |
| P0-05 | Idempotency key (`ClientRequestId`) cho phiếu cân, tạm ứng, thanh toán + unique index `(TenantId, ClientRequestId)` | Gửi cùng request 2 lần → 1 bản ghi, lần 2 trả kết quả cũ; test pass |
| P0-06 | Làm tròn VND (về đồng, quy tắc chọn rõ) ở mọi chỗ nhân giá × số lượng | Không còn số lẻ xu trong tiền; test với giá/kg lẻ |
| P0-07 | Chặn Net âm: Tare ≤ Gross ở AppService | Gửi Tare > Gross bị từ chối với thông báo rõ; test pass |
| P0-08 | Luật sư/kế toán xác nhận các mục [CKC] ưu tiên trong 04 §8 (bảng kê 01/TNDN, ngưỡng thanh toán, ranh giới VietQR, DPIA, Điều 41 NĐ 356) | Có văn bản/ghi chú trả lời từng mục; mục chưa rõ ghi lại là rủi ro mở |

- **KPI thương lái:** số công nợ nông dân trên hệ thống khớp sổ tay ở ít nhất 1 tenant chạy thử (giả thuyết: 5 nông dân, sai lệch 0 đồng).
- **KPI nông dân:** chưa đo trực tiếp. Chỉ số gián tiếp: 0 phiếu trùng, 0 phiếu Net âm.
- **Phụ thuộc:** P0-01 chặn P0-02…P0-07. P0-03 cần P0-04. P0-05 cần thống nhất với client sau này (P2-01).

### Giai đoạn 1 – MVP thương lái + nông dân (18/01/2027 → 31/03/2027)

**Mục tiêu:** thương lái cân, ghi nợ, in/gửi phiếu; nông dân xem được phiếu và công nợ của mình qua link, có chỗ phản đối. Dữ liệu cá nhân có consent.

| ID | Hạng mục | Tiêu chí xong (đo được) |
|---|---|---|
| P1-01 | Phiếu cân điện tử gửi Zalo/SMS ngay khi cân (số phiếu, hàng, gross/tare/net, giá, thành tiền, giờ, ảnh cân) + hàng đợi gửi lại + log gửi | Phiếu gửi trong ≤ 1 phút sau khi cân (giả thuyết); có log thành công/thất bại; tin không gửi được tự chuyển phương án dự phòng |
| P1-02 | Link công nợ nông dân tự xem (token một lần gắn SĐT, không mật khẩu, trang nhẹ) | Mở được trên điện thoại cũ 3G; chỉ thấy dữ liệu của chính họ; token hết hạn; test bảo mật token |
| P1-03 | Giải thích khấu trừ + nút "Tôi thấy sai" (entity khiếu nại, lịch sử) | Mỗi dòng khấu trừ có lý do dạng danh mục; khiếu nại tạo ticket cho thương lái và có trạng thái đóng |
| P1-04 | VietQR + biên nhận (bản nhẹ: sinh QR đích tài khoản tenant, đối soát thủ công; không giữ/chi hộ tiền) | QR đúng tài khoản tenant; xác nhận đã nhận tiền tạo `Payment`; biên nhận gửi nông dân; không có luồng tiền qua tài khoản Arily |
| P1-05 | Bảng giá niêm yết của chính thương lái theo ngày/phiên, gửi nhóm Zalo | Đăng giá 1 lần, gửi được cho danh sách nông dân đã consent; lịch sử giá lưu theo ngày |
| P1-06 | Trừ tạp chất/độ ẩm vào công thức tiền (trường mới trên phiếu cân/chi tiết đơn) | Công thức ghi rõ, phiếu hiển thị từng khoản trừ; test với ca lúa/cà phê |
| P1-07 | Đơn vị tạ/tấn: quy đổi sang kg bằng `UnitOfMeasure`, lưu kg chuẩn | Nhập tạ/tấn ra đúng kg; test quy đổi |
| P1-08 | In phiếu cân Bluetooth (58/80 mm) | In được phiếu có số hiệu cân và giờ cân trên ≥ 2 mẫu máy in thử. **Cần chốt nền tảng client trước (mục 6, câu 5): hiện KHÔNG có app mobile [Code]** |
| P1-09 | Consent dữ liệu cá nhân (`PersonalDataConsent`: mục đích, phiên bản, kênh, bằng chứng, rút lại) + che SĐT/CCCD trong DTO | Không gửi Zalo/SMS cho nông dân chưa có consent; nông dân rút consent thì dừng gửi; xem đầy đủ SĐT cần quyền riêng |
| P1-10 | Entity `Scale` + `WeighingTicket.ScaleId` và snapshot số hiệu/kiểm định/hạn | Phiếu in số hiệu cân và hạn kiểm định; cảnh báo khi quá hạn |
| P1-11 | Mã hoá trường nhạy cảm (khoá ngoài appsettings, blind index khi cần tìm) + TTL và kiểm tra Redis cache không giữ PII dài hạn | Trường mã hoá không đọc được trực tiếp trong DB; cache DTO có PII có TTL; log không có PII thô |
| P1-12 | Vòng đời đơn mua (Confirm/Complete/Cancel), chặn xoá chứng từ đã chốt, đóng phiên kiểm tra đơn dở | Không xoá được phiếu/tạm ứng của đơn đã chốt; test chuyển trạng thái |

- **KPI nông dân:** % phiếu gửi thành công; % nông dân mở link công nợ ≥ 1 lần/tháng; % phiếu bấm "Đúng"; thời gian giải quyết khiếu nại (định nghĩa ở 03 §6). Mục tiêu số: đặt sau 1–2 tháng đo thử với vài tenant, chưa có baseline.
- **KPI thương lái:** số cuộc gọi hỏi số dư (tự báo cáo), số tranh chấp cân/công nợ, % nông dân quay lại mùa sau, số phiếu/tuần mỗi tenant (giữ chân).
- **Phụ thuộc:** P0 xong. P1-01/02/04/05 cần P1-09 (consent) và kênh gửi (quyết định ZNS/SMS, mục 6). P1-02 cần P0-03. P1-03 cần P1-06. P1-08 cần quyết định client.

### Giai đoạn 2 – Offline và tuân thủ thuế (01/04/2027 → 30/06/2027)

**Mục tiêu:** dùng được ngoài vườn mất mạng; thương lái hộ KD có hồ sơ thuế sau khi bỏ thuế khoán [ĐÃ KC]; bán cho DN có hoá đơn.

| ID | Hạng mục | Tiêu chí xong (đo được) |
|---|---|---|
| P2-01 | Offline sync mobile: batch push, delta pull, tombstone, xử lý xung đột, trạng thái sync | Cân và ghi tạm ứng được khi tắt mạng; bật lại, dữ liệu lên đủ, không trùng (dựa P0-05); test mất mạng giữa chừng |
| P2-02 | Bảng kê mua hàng nông sản không hoá đơn (01/TNDN) theo kỳ, xuất PDF/Excel, khoá sau khi chốt; CCCD tuỳ chọn, mã hoá | Xuất đúng mẫu đã được kế toán xác nhận (P0-08); đánh số liên tục; sửa phải huỷ + lập lại có audit |
| P2-03 | Sổ doanh thu/chi phí cho hộ KD từ `SalesOrder`/`PurchaseOrder`, báo cáo theo kỳ, cảnh báo gần ngưỡng | Báo cáo khớp tổng đơn trong kỳ; ngưỡng cấu hình được (ngưỡng ~500 triệu/năm từ 01/07/2026 cần đối chiếu văn bản gốc [ĐÃ KC, chưa chắc]) |
| P2-04 | Tích hợp HĐĐT khi bán cho DN: `IEInvoiceProvider` + 1 nhà cung cấp đầu tiên, cấu hình theo tenant | Phát hành, tra cứu, huỷ 1 hoá đơn thử qua môi trường thử của nhà cung cấp; lưu số HĐ, mã tra cứu, mã CQT, trạng thái |
| P2-05 | `SalesOrderDetail`, server tự tính tổng, thuế, phương thức thanh toán; `Customer` thêm MST, tên pháp nhân | `TotalAmount` không nhận từ client; test tổng, giảm giá không vượt tổng |
| P2-06 | Nối thu mua → kho/lô: tạo `Lot` sinh/cộng `InventoryLot`, chặn tồn âm, `Lot.GardenId` | Mua 1.000 kg → tồn lô 1.000 kg; bán trừ tồn; không âm |
| P2-07 | Thu toạ độ/polygon vườn sơ bộ (kéo sớm từ P3 cho khách xuất cà phê/cao su; chỉ làm nếu phỏng vấn xác nhận có khách) | Lưu được polygon cho vườn; xuất danh sách vườn thiếu toạ độ |
| P2-08 | Quyền chủ thể dữ liệu: export theo `FarmerId`, ẩn danh hoá thật (giữ sổ nợ) | Yêu cầu xoá → PII bị ghi đè, sổ nợ còn; có test |

- **KPI nông dân:** % phiếu tạo khi offline được đồng bộ không mất; % thanh toán có chứng từ không tiền mặt; thời gian nhận tiền trung vị (cần `Payment` từ P0-04).
- **KPI thương lái:** số bảng kê/sổ doanh thu xuất mỗi tháng; thời gian lập hồ sơ thuế (tự báo cáo); số HĐĐT phát hành.
- **Phụ thuộc:** P2-01 cần quyết định client + P0-05. P2-02 cần P0-08 + P1-09 + P1-11. P2-04 cần P2-05. P2-03 cần P1-12. P2-06 cần P1-12.

### Giai đoạn 3 – Truy xuất, EUDR, hợp đồng (01/07/2027 → 31/12/2027)

**Mục tiêu:** chứng minh nguồn gốc tới hộ cho khách xuất khẩu; chỉ làm hợp đồng và dữ liệu tín dụng sau tư vấn pháp lý.

**Lưu ý EUDR [ĐÃ KC]:** DN lớn áp dụng 30/12/2026, DN nhỏ và thể nhân 30/06/2027; có rà soát đơn giản hoá hạn 30/04/2026 chưa rõ có đổi mốc. Giai đoạn 3 bắt đầu sau mốc 30/06/2027, nên khách xuất khẩu cà phê/cao su cần polygon sớm hơn. Vì vậy có P2-07.

| ID | Hạng mục | Tiêu chí xong (đo được) |
|---|---|---|
| P3-01 | Truy xuất QR tới hộ/vườn, trang công khai không lộ SĐT/CCCD/địa chỉ chính xác | Quét QR của lô thấy vườn, ngày thu hoạch; kiểm tra không có PII |
| P3-02 | Mã số vùng trồng + chứng nhận (VietGAP/GlobalGAP: loại, số, hạn) trên `FarmerGarden`; mã cơ sở đóng gói, ngày thu hoạch, thị trường đích trên `Lot` | Lọc nguồn hàng theo chứng nhận; cảnh báo hết hạn |
| P3-03 | Polygon vườn hoàn chỉnh + báo cáo thẩm định EUDR (cà phê, cao su) | Xuất báo cáo cho 1 lô thử gồm polygon, ngày, nguồn; đối chiếu yêu cầu hiện hành đã tra lại tại thời điểm làm |
| P3-04 | Hợp đồng bao tiêu: bản nhẹ "xác nhận giá hẹn" hai bên bằng OTP/Zalo; bản đầy đủ (cọc, chữ ký điện tử) chỉ sau P3-09 | Bản nhẹ: cả hai bên xác nhận, lưu thời điểm; bản đầy đủ chỉ làm khi luật sư cho phép |
| P3-05 | Nhật ký canh tác ảnh + giọng nói (F5) | Nông dân ghi 1 sự kiện bằng giọng nói; xuất hồ sơ vùng trồng |
| P3-06 | Lịch thu hoạch/dự báo sản lượng (F8) | Nông dân báo ngày chín; thương lái xem lịch theo vùng |
| P3-07 | Xuất "bản sao sổ giao dịch có chữ ký" để nông dân tự chia sẻ cho ngân hàng. Không tự chấm điểm gửi ngân hàng | Chỉ làm sau P3-09; nông dân tự bấm xuất; có consent riêng |
| P3-08 | Kết quả kiểm Cd/vàng O gắn `Lot` (sầu riêng xuất TQ) | Lô có file/kết quả thử nghiệm; cảnh báo lô thiếu kết quả (ngưỡng và quy trình tra từ nguồn chính thức) |
| P3-09 | Tư vấn pháp lý: hợp đồng điện tử, dữ liệu tín dụng, chuyển dữ liệu ra nước ngoài | Có văn bản tư vấn; quyết định làm/không P3-04 bản đầy đủ và P3-07 |

- **KPI nông dân:** % hộ có vườn đủ toạ độ/polygon; % lô có hồ sơ vùng trồng; chênh lệch giá nhận so với giá tham chiếu (cần nguồn giá hợp pháp, chưa có).
- **KPI thương lái:** số lô bán được cho DN/xuất khẩu cần hồ sơ truy xuất; thời gian chuẩn bị hồ sơ lô (tự báo cáo); số hợp đồng bao tiêu bản nhẹ được xác nhận.
- **Phụ thuộc:** P3-01…P3-03 cần P2-06, P2-07, P1-11. P3-04 đầy đủ và P3-07 cần P3-09. P3-08 cần P2-06. P3-05/06 chỉ làm khi đủ nông dân dùng link (P1-02).

---

## 4. Kế hoạch kiểm chứng thực địa

**Mục tiêu:** xác nhận (hoặc bác) các giả thuyết: nỗi đau số 1, mức sẵn lòng trả, thương lái chịu minh bạch, nông dân nhận được Zalo/SMS. Tiến hành song song P0, hoàn thành trước 15/02/2027 để chỉnh P1 muộn và chốt P2.

**Mẫu:**

| Vùng | Thương lái/vựa | Nông dân |
|---|---|---|
| ĐBSCL (sầu riêng, lúa; vd Tiền Giang, Bến Tre, An Giang) | 6–8 | 10 (5 sầu riêng, 5 lúa) |
| Tây Nguyên (cà phê; vd Đắk Lắk) | 4–7 | 10 (nên có ≥ 3 hộ dân tộc thiểu số, qua cán bộ khuyến nông/người phiên dịch) |
| Tổng | 10–15 | 20 |

**Bộ câu hỏi ngắn – thương lái (≈ 20 phút):**
1. Mùa vừa rồi anh/chị mua bao nhiêu hộ, mua từ ai, ghi sổ bằng gì?
2. Chuyện nào tốn thời gian/tiền nhất: cãi cân, nợ, tạm ứng, hay giá lên xuống?
3. Mỗi mùa có bao nhiêu lần tranh cãi cân hoặc nợ với nông dân? Xử lý thế nào?
4. Đang ứng tiền/vật tư cho bao nhiêu hộ? Có ghi chứng từ không?
5. Nếu mỗi lần cân, nông dân nhận phiếu qua Zalo ngay, anh/chị thấy lợi hay hại? Vì sao?
6. Anh/chị có chịu cho nông dân tự xem công nợ không? Điều gì làm anh/chị ngại?
7. Điện thoại nào, có máy in/cân Bluetooth chưa, mạng ở vườn ra sao?
8. Có khai thuế/hoá đơn chưa; có bán cho DN cần hoá đơn hoặc bảng kê không?
9. Sẵn lòng trả bao nhiêu mỗi tháng/mỗi vụ cho công cụ giải quyết nỗi đau số 1? (hỏi mức, không gợi giá)
10. Cho thử 1 tuần miễn phí với 5 nông dân quen, anh/chị có đồng ý không?

**Bộ câu hỏi ngắn – nông dân (≈ 15 phút, nên có người quen dẫn):**
1. Mùa vừa rồi bán cho ai, mấy lần? Có bị cân thiếu/trừ không rõ không?
2. Nhận tiền chậm hay thiếu lần nào chưa? Có giấy gì chứng minh?
3. Có ứng tiền/phân thuốc của thương lái không? Có biết mình đang nợ bao nhiêu?
4. Điện thoại gì, Zalo hằng ngày không, nhận SMS hay Zalo tốt hơn, nghe hay đọc tốt hơn?
5. Cho xem mẫu phiếu cân trên điện thoại: hiểu không, tin hơn phiếu giấy không?
6. Có tài khoản ngân hàng, quen quét QR chưa?
7. Có đồng ý nhận phiếu và xem công nợ qua Zalo/SMS không; ngại điều gì về số điện thoại?
8. Có ai hỏi hồ sơ vườn (mã vùng trồng, VietGAP, toạ độ) chưa?

**Tiêu chí go/no-go (đề xuất, ngưỡng là giả thuyết, chốt lại cùng chủ dự án):**

| Điều kiện | Go | No-go / điều chỉnh |
|---|---|---|
| Nỗi đau nhận ra | ≥ 8/15 thương lái nêu cãi cân/nợ/ứng vốn là vấn đề top 3 | < 5/15 → đổi định vị hoặc ngành hàng |
| Chịu minh bạch | ≥ 6/15 đồng ý gửi phiếu và cho nông dân xem công nợ, hoặc đồng ý chạy thử | < 4/15 → bỏ trọng tâm F1/F2, quay về sổ cái nội bộ |
| Đồng ý thử | ≥ 5 thương lái cam kết chạy thử 1 mùa/1 tháng | < 3 → dừng mở rộng P1 |
| Kênh tới nông dân | ≥ 14/20 nhận được Zalo hoặc SMS và hiểu phiếu mẫu | < 10/20 → ưu tiên phiếu in + SMS, giảm đầu tư Zalo |
| Sẵn lòng trả | Mức nêu được trùng khoảng giả thuyết ở mục 5 hoặc cao hơn ở ≥ 5/15 | Thấp hơn rõ → xem lại giá/gói |
| Beachhead | Một vùng/ngành hàng có ≥ 60% số thương lái đồng ý thử | Không vùng nào đạt → mở rộng mẫu trước khi code P1 |
| Hồ sơ vườn | ≥ 3 thương lái có khách DN/xuất khẩu hỏi hồ sơ vườn | 0 → hoãn P2-07, P3-01…P3-03 |

---

## 5. Mô hình giá và kênh phân phối (GIẢ THUYẾT, lấy từ 02 §5.3–5.4)

Chưa có dữ liệu sẵn lòng trả. Giá dưới đây chỉ để thiết kế gói, chốt sau mục 4.

| Gói | Giá đề xuất (đ/tháng, giả thuyết) | Nội dung |
|---|---|---|
| Miễn phí | 0 | 1 người dùng, giới hạn giao dịch/tháng, phiếu in |
| Thương lái | ~99.000–199.000 | Phiên thu mua, công nợ, đồng bộ, in phiếu, 1–3 thiết bị |
| Vựa | ~399.000–799.000 | Nhiều người cân/kho, báo cáo lãi/lỗ theo lô, xuất Excel |
| Doanh nghiệp | Thoả thuận (từ ~1–3 triệu) | Nhiều chi nhánh, API, hồ sơ truy xuất |

- Gói "theo vụ" nên thử vì nhiều thương lái chỉ hoạt động theo mùa. Thanh toán qua VietQR/chuyển khoản.
- Gói "Hộ KD tuân thủ" (bảng kê, sổ doanh thu, HĐĐT) là điểm bán sau P2, vì bỏ thuế khoán từ 01/01/2026 [ĐÃ KC]. Có tính phí riêng hay nằm trong gói Vựa: chưa quyết.
- Chi phí biên chưa có bảng: SMS/ZNS, lưu ảnh, VietQR, HĐĐT. Cần tra giá trước khi chốt giá bán.
- **Kênh [giả thuyết]:** (1) hội nhóm thương lái và HTX, demo cả nhóm; (2) đại lý phân thuốc/cấp 1 giới thiệu; (3) nhóm Zalo/Facebook theo ngành hàng + video 1–2 phút; (4) nhân sự hiện trường cài máy, ghép máy in; (5) DN xuất khẩu yêu cầu vựa vệ tinh dùng hệ thống. Zalo Mini App là kênh phân phối, không phải đối thủ.

---

## 6. Quyết định cần chủ dự án chốt

| # | Quyết định | Đề xuất | Cần trước |
|---|---|---|---|
| 1 | Có thu CCCD của nông dân không? | Tuỳ chọn, chỉ khi tenant bật "xuất bảng kê", mã hoá, che khi hiển thị, có consent riêng (04 §1.2, §4.4) | P2-02 (xác nhận sớm ở P0-08) |
| 2 | Kênh gửi trước: Zalo ZNS hay SMS? | Chưa tra giá và điều kiện. Đề xuất SMS làm dự phòng mặc định, ZNS nếu giá và đăng ký mẫu chấp nhận được | P1-01 (đầu 01/2027) |
| 3 | Bật minh bạch theo tenant: mặc định hay tuỳ chọn? | Tuỳ chọn, bật mặc định cho tenant mới (03 §7); không ép tenant cũ | P1-01 |
| 4 | VietQR ở mức nhẹ (sinh QR + đối soát thủ công) trong 6 tháng đầu? | Có; chưa làm chi hộ | P1-04 |
| 5 | Nền tảng client (mobile native, Flutter/RN, PWA)? Hiện không có app [Code] | Cần chốt sớm vì chặn in Bluetooth (P1-08), offline (P2-01), ảnh cân | Đầu P1 |
| 6 | Beachhead: sầu riêng ĐBSCL hay cà phê Tây Nguyên làm chính? | Quyết sau phỏng vấn (mục 4) | Giữa 02/2027 |
| 7 | SĐT bắt buộc hay cho trống? | Cho trống; nông dân không có SĐT nhận phiếu in (03 §4.8, 04 §4.4) | P1-09 |
| 8 | Nguồn giá tham chiếu hợp pháp cho bảng giá liên-tenant? | Chưa làm liên-tenant; chỉ giá niêm yết của chính tenant | Sau P1 |
| 9 | Có kéo polygon vườn (P2-07) lên trước hạn EUDR 30/06/2027 không? | Có, nếu phỏng vấn thấy khách xuất cà phê/cao su | Cuối 03/2027 |
| 10 | Điều 41 NĐ 356/2025 (ân hạn 5 năm cho DN nhỏ): có dựa vào không? | Không dựa. Chỉ 1 nguồn, và hộ KD, DN siêu nhỏ có thể không thuộc diện [ĐÃ KC] | P0-08 |
| 11 | Hosting, backup, Redis, file tại Việt Nam? | Có (04 §4.4 #10) | Trước khi có khách thật |
| 12 | Ai làm hồ sơ đánh giá tác động dữ liệu: tenant, Arily hay cả hai? | Luật sư trả lời | P0-08 |
| 13 | Phạm vi đội và người làm cho từng giai đoạn; có chấp nhận P1 10 tuần? | Chưa biết năng lực; nếu thiếu, cắt P1-05, P1-07 sang P2 trước | Đầu 01/2027 |
