# Danh sách câu hỏi cho luật sư / kế toán (P0-08, P3-09)

Soạn 30/12/2026. Mỗi câu có: hỏi gì, vì sao cần, và chỗ nào trong code phải sửa khi có câu trả lời.
Các con số đang dùng trong code là **giả định tạm**. Chúng lấy từ 04-compliance.md và chưa đối chiếu với văn bản gốc.

## A. Kế toán / thuế (gửi kế toán)

| # | Câu hỏi | Vì sao | Đang dùng trong code | Sửa ở đâu khi có kết quả |
|---|---|---|---|---|
| A1 | Mẫu bảng kê thu mua nông sản không hoá đơn hiện hành là mẫu nào? Sau Luật Thuế TNDN mới, 01/TNDN còn dùng không? | P2-02 xuất bảng kê theo 01/TNDN | **30/12: đổi sang 02/TNDN (TT 20/2026/TT-BTC, từ 12/3/2026)**; vẫn ghi "Bản nháp" | HTML bảng kê (P2-02) |
| A2 | Bảng kê có **bắt buộc** ghi CCCD người bán không? | Anh đã chốt định danh nông dân bằng SĐT, không thu CCCD | Để trống cột CCCD, người lập ghi tay | Nếu bắt buộc: thêm CCCD tuỳ chọn, mã hoá, có consent riêng (P1-11) |
| A3 | Ngưỡng doanh thu hộ kinh doanh 2026 (miễn thuế / bắt buộc HĐĐT từ máy tính tiền) là bao nhiêu? Doanh thu tính trước hay sau VAT? | Cảnh báo ngưỡng ở sổ hộ KD (P2-03) | **30/12: 1 tỷ/năm (NĐ 141/2026 sửa NĐ 68/2026)**, cảnh báo từ 80%, doanh thu **gồm** VAT | Cấu hình `App:HouseholdBusiness:RevenueThresholdVnd`; cách tính trong `BusinessLedgerAppService` |
| A4 | Mẫu sổ doanh thu/chi phí hộ KD theo thông tư nào? | Xuất CSV sổ (P2-03) | Cột tự đặt | `BusinessLedgerAppService` |
| A5 | Ngưỡng bắt buộc thanh toán không tiền mặt (GTGT 5 triệu, TNDN 20 triệu)? Mua nông sản trực tiếp từ người sản xuất có được miễn không? | Có nên nhắc thương lái chuyển khoản khi trả nông dân | **30/12: cảnh báo (không chặn) khi trả tiền mặt ≥ 5 triệu/lần hoặc tổng trong ngày (NĐ 320/2025 Điều 9)** | VietQR (P1-04): thêm cảnh báo khi trả tiền mặt vượt ngưỡng |

## B. Pháp lý (gửi luật sư)

| # | Câu hỏi | Vì sao | Đang dùng trong code | Sửa ở đâu khi có kết quả |
|---|---|---|---|---|
| B1 | Luật Bảo vệ dữ liệu cá nhân 2025: số hiệu, ngày hiệu lực, quan hệ với NĐ 13/2023? | Toàn bộ consent và che PII (P1-09) | **Luật 91/2025/QH15 + NĐ 356/2025 (thay NĐ 13/2023), phạt NĐ 330/2026** | `docs/specs/P1-09-consent-pii.md` |
| B2 | Arily (SaaS) là **bên xử lý** hay **bên kiểm soát** dữ liệu nông dân? Thương lái là bên kiểm soát? | Ai ký thoả thuận xử lý dữ liệu, ai chịu trách nhiệm thông báo sự cố | Giả định thương lái là bên kiểm soát | Điều khoản dịch vụ, mẫu consent |
| B3 | Vị trí vườn (toạ độ, polygon) và số dư nợ có phải **dữ liệu nhạy cảm** không? Có bắt buộc DPIA không? | P2-07, P3-03 lưu polygon; P1-02 hiện công nợ | Toạ độ không ghi log; công nợ chỉ xem qua link bí mật | P1-11 (mã hoá cột), hồ sơ DPIA |
| B4 | Đồng ý bằng **miệng / giấy** (thương lái ghi hộ, có mã bằng chứng) có hợp lệ không? | Nhiều bác không tự bấm được trên điện thoại | Cho phép, bắt buộc có mã bằng chứng | `ConsentRecord` (P1-09) |
| B5 | Thời hạn thông báo khi lộ dữ liệu (72 giờ?) và phải báo cho ai? | Quy trình sự cố | Chưa có | Runbook vận hành |
| B6 | Gửi Zalo ZNS (máy chủ ngoài VN?) và SMS có phải là **chuyển dữ liệu ra nước ngoài** không? Có cần hồ sơ đánh giá không? | P1-01, P1-03c, P3-04b gửi SĐT + nội dung giao dịch qua Zalo | Chỉ gửi khi có consent TicketNotification | Hồ sơ chuyển dữ liệu; nội dung template |
| B7 | "Xác nhận giá hẹn" qua link (P3-04) có giá trị như **hợp đồng điện tử** không? Cần OTP hay chữ ký số? | P3-09 quyết định có làm bản hợp đồng bao tiêu đầy đủ không | Chỉ là xác nhận, lưu thời điểm + IP đã hash; ghi rõ không thay hợp đồng | P3-04 |
| B8 | Nông dân tự xuất **sổ giao dịch có chữ ký** để đưa ngân hàng (P3-07) có thuộc hoạt động thông tin tín dụng không? Có cần giấy phép không? | Rủi ro bị coi là cung cấp thông tin tín dụng | Thiết kế: nông dân tự bấm xuất, có consent riêng, Arily **không chấm điểm và không gửi ngân hàng**. **30/12: chưa đủ cơ sở (NĐ 58/2021) → TẮT mặc định** | P3-07 |
| B9 | Mã VietQR + thương lái tự xác nhận "đã chuyển" có bị coi là **trung gian thanh toán / chi hộ** không? | P1-04 | Không giữ tiền, không chi hộ | P1-04 |

## C. Chuyên ngành (gửi luật sư hoặc tra Cục / Bộ)

| # | Câu hỏi | Đang dùng trong code | Sửa ở đâu |
|---|---|---|---|
| C1 | EUDR: hạn áp dụng cho doanh nghiệp vừa và nhỏ (30/06/2027?); mốc 31/12/2020; vườn **> hay ≥** 4 ha thì bắt buộc polygon; toạ độ tối thiểu mấy số lẻ | > 4 ha; 6 số lẻ; mốc 31/12/2020 | `EudrReadinessEvaluator`, `EudrGeoJsonBuilder` |
| C2 | Mã HS cà phê, cao su, ca cao cần ghi tới mấy số? | 4–10 ký tự | `Product.MaxHsCodeLength` |
| C3 | Chu kỳ kiểm định từng loại cân (cân bàn, cân treo, cân xe); văn bản đo lường còn hiệu lực | Chỉ cảnh báo khi hết hạn | `Scale` (P1-10) |
| C4 | Ngưỡng cadimi và vàng O, và quy trình GACC/Cục BVTV cho sầu riêng xuất Trung Quốc | Ngưỡng nhập tay theo phiếu kiểm nghiệm; cảnh báo cho mọi hàng xuất TQ | `LotLabTest` (P3-08) |
| C5 | Mã số vùng trồng / mã cơ sở đóng gói: định dạng chuẩn | Chuỗi tự do | P3-02 |
| C6 | Gửi tin giao dịch ban đêm: có quy định giờ gửi tin nhắn không? | Không gửi 21:00–06:00 giờ VN | `Notifications:QuietHours` |

## Kết quả tự tra 30/12/2026

Anh chưa có luật sư → em tự tra, chi tiết và nguồn ở [07-legal-research.md](07-legal-research.md). Chưa đối chiếu văn bản gốc: các mục chưa chắc giữ tắt hoặc chỉ cảnh báo.

## Khi có câu trả lời

1. Ghi kết quả vào cột "Đang dùng" ở trên, kèm số hiệu văn bản.
2. Sửa cấu hình hoặc code theo cột "Sửa ở đâu".
3. Đánh P0-08 ☑ trong PROGRESS.md. P3-09 ☑ khi xong B7 và B8.
