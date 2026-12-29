# 03 – Thiết kế giá trị cho nông dân

Vai: SCOUT, chỉ thiết kế, không sửa code. Quy ước nhãn: **[code]** = thấy trong repo (kèm `đường/dẫn:dòng`), **[doc]** = thấy trong tài liệu planning, **[suy luận]** = em suy ra, **[cần kiểm chứng]** = số liệu/luật chưa tra nguồn. Persona và số liệu thu nhập bên dưới là giả thuyết để phỏng vấn kiểm chứng, chưa có nghiên cứu thực địa.

---

## 0. Dữ liệu nông dân/phiên cân hiện có trong code

| Entity | Trường đáng chú ý | Bằng chứng |
|---|---|---|
| `Farmer` | FullName, NickName, PhoneNumber (bắt buộc), Tỉnh/Huyện/Xã, Lat/Long, `ReputationScore` 0–100, Status | `src/Arily.Domain/Crm/Farmer.cs:12-26` |
| `FarmerGarden` | ProductCategoryId, AreaHectare, EstimatedYieldKg, Lat/Long | `src/Arily.Domain/Crm/FarmerGarden.cs:12-22` |
| `CollectionSession` | Tên phiên, ngày, vùng (tỉnh/huyện), BuyerUserId, Status | `src/Arily.Domain/Collection/CollectionSession.cs:12-22` |
| `PurchaseOrder` | FarmerId, GardenId, UnitPrice, GrossAmount, AdvanceAmount, LossAmount, NetPayableAmount, Status | `src/Arily.Domain/Collection/PurchaseOrder.cs:14-38` |
| `PurchaseOrderDetail` | GradeName, QuantityKg, UnitPrice, Amount | `src/Arily.Domain/Collection/PurchaseOrderDetail.cs:10-20` |
| `WeighingTicket` | TicketNo, Gross/Tare/Net kg, WeighedAt, PrintedAt | `src/Arily.Domain/Collection/WeighingTicket.cs:12-24` |
| `PurchaseAdvance` | Amount, `PaymentMethod` (string tự do), AdvancedAt | `src/Arily.Domain/Collection/PurchaseAdvance.cs:13-18` |

**KHÔNG THẤY trong code** (grep `zalo|vietqr|sms|otp|photo|image` ngoài migration/ReputationScore: không có entity nào): ảnh cân/ảnh hàng, trường tạp chất/độ ẩm/độ chín, bản ghi thanh toán trả nông dân (chỉ có tạm ứng, không có "đã trả nốt"), ZaloId/kênh liên lạc ưa thích, ngôn ngữ ưa thích, consent dữ liệu cá nhân, sổ nhật ký canh tác, mã vùng trồng, hợp đồng/đặt cọc, giá thị trường (chỉ có trong doc `ProductPlanning.md:272-283`), `FarmerDebtLedger` (compliance doc nhắc tới tại `docs/vn-review/04-compliance.md:121` nhưng chưa thấy entity).

Doc planning đã hứa: chụp ảnh cân (`ProductPlanning.md:54-56`), in phiếu cân Bluetooth (`:58-62`), công nợ = tiền hàng − tạm ứng − hao hụt (`:79-81`), truy xuất lô tới vườn (`:122-125`), offline-first (`:64-67`), voice input (`03-ui-ux-trader-app.md:142`). Giao diện hiện chỉ nhắm thương lái/nhân viên cân/kế toán (`03-ui-ux-trader-app.md:21-52`), chưa có bề mặt nào cho nông dân.

---

## 1. Chân dung nông dân (giả thuyết, cần phỏng vấn 5–8 hộ mỗi nhóm trước khi chốt)

### P1. Chú Sáu, chủ vườn sầu riêng Cai Lậy, Tiền Giang, 1,5 ha
- Thu nhập [cần kiểm chứng]: biến động mạnh theo mùa và giá; một vụ có thể vài trăm triệu nhưng vốn đầu tư (phân, thuốc, nhân công) lớn, hay vay ứng trước.
- Thiết bị: Android tầm trung hoặc iPhone cũ, 4G, Zalo dùng hằng ngày, Facebook. Con cái hay giúp thao tác.
- Biết chữ/số: đọc viết tốt, nhưng ngại nhập liệu; quen gọi điện/nhắn Zalo thoại.
- Đối tượng mua: 2–3 thương lái quen, vài đợt cắt trong vụ, thương lái tự cắt tại vườn.
- Nỗi đau: bị ép giá/chê hàng "dạt" sau khi cắt; cân không biết có đúng; tiền trả chậm hoặc trả thiếu; không có chứng từ để chứng minh khi tranh chấp; muốn vào vùng trồng xuất khẩu nhưng không biết làm hồ sơ.

### P2. Anh Tư, nông dân lúa An Giang, 2–3 ha (thuê thêm đất)
- Thu nhập [cần kiểm chứng]: biên lợi nhuận mỏng, phụ thuộc giá lúa và thương lái ứng vật tư.
- Thiết bị: Android giá rẻ, 4G chập chờn ngoài đồng, Zalo, YouTube.
- Biết chữ/số: tốt; sổ ghi tay công nợ với đại lý vật tư.
- Nỗi đau: mua chịu vật tư/ứng tiền của thương lái rồi trừ cuối vụ, không rõ lãi quy đổi; trừ tạp chất/độ ẩm tuỳ ý; không biết giá ngày hôm đó ở nơi khác; bị bẻ kèo khi giá lên/xuống sau khi đã hẹn.

### P3. Chị H'Nhi, hộ cà phê Cư M'gar, Đắk Lắk, người Ê Đê, ~1 ha
- Thu nhập [cần kiểm chứng]: thấp hơn mặt bằng chung, thu nhập tập trung 1 vụ/năm.
- Thiết bị: điện thoại phím hoặc Android rất cũ dùng chung gia đình; sóng yếu; nhận tin SMS/cuộc gọi tốt hơn app.
- Biết chữ/số: tiếng Việt là ngôn ngữ thứ hai, đọc chữ nhỏ khó, đọc số tiền lớn dễ nhầm; tin giọng nói và người quen hơn văn bản.
- Nỗi đau: khó kiểm tra phép tính, dễ bị trừ trọng lượng/tạp chất không giải thích được; bán non (ứng trước, trả bằng hàng) giá thấp; rào cản ngôn ngữ khi tranh chấp.

### P4. Anh Long, thành viên HTX rau Đà Lạt, Lâm Đồng, 0,5 ha nhà kính
- Thu nhập [cần kiểm chứng]: ổn định hơn nhờ bán nhiều đợt/tuần, nhưng giá rau dao động ngày.
- Thiết bị: smartphone tốt, Zalo/Facebook/TikTok; có thể dùng Zalo Mini App.
- Biết chữ/số: tốt, nhận được việc ghi nhật ký nếu đơn giản.
- Nỗi đau: HTX cần hồ sơ VietGAP/mã vùng trồng nhưng ghi sổ giấy; thương lái trả chậm; muốn chứng minh nguồn gốc để bán cho siêu thị/DN.

**Điểm chung [suy luận]:** Zalo là kênh chung; SĐT là định danh duy nhất đáng tin; không ai muốn tạo tài khoản; đa số tin "thấy tận mắt" hơn "thấy trong app"; điều họ cần nhất là bằng chứng cầm được tay (số cân, số tiền, ngày trả).

---

## 2. Nguyên lý win-win: vì sao thương lái chịu dùng

Lập luận [suy luận], cần kiểm chứng bằng thử nghiệm với thương lái thật:

1. **Giữ nguồn hàng.** Nông dân bán cho người họ tin. Thương lái minh bạch (phiếu cân, công nợ) thành "người đáng tin" nên mùa sau được gọi trước, nhất là khi tranh hàng đầu vụ. Chi phí tranh cãi và mất mối lớn hơn chi phí minh bạch.
2. **Giảm tranh chấp và thời gian giải thích.** Mỗi vụ tranh cãi cân/công nợ mất thời gian và uy tín. Chứng từ số có sẵn kết thúc tranh cãi trong một tin nhắn.
3. **Uy tín thành tài sản.** Thương lái có lịch sử trả đúng hạn, cân đúng có thể vay vốn lưu động dễ hơn và được DN/xuất khẩu chọn làm đầu mối.
4. **Truy xuất để bán giá cao hơn.** DN/xuất khẩu trả giá tốt hơn cho lô có nguồn gốc, hồ sơ vùng trồng (xem `04-compliance.md` mục 5). Thương lái muốn bán cho họ buộc phải có dữ liệu hộ nông dân, nên chính thương lái cần tính năng này; nông dân được lợi kèm.
5. **Giảm rủi ro nội bộ.** Nhân viên cân bớt gian lận khi có ảnh và phiếu gửi thẳng cho nông dân (thương lái chủ cũng được bảo vệ khỏi nhân viên làm bậy).
6. **Chi phí nhập liệu gần như bằng 0.** Tính năng hướng nông dân là sản phẩm phụ của dữ liệu thương lái đã nhập (cân, giá, tạm ứng) nên không tạo thêm việc.

**Rủi ro cần nói thẳng:** thương lái có lợi ích từ sự mập mờ (ép giá, trừ tạp chất tuỳ ý). Không nên ép bật minh bạch; hãy bắt đầu bằng thương lái đã muốn giữ uy tín hoặc bán cho DN. Dữ liệu giá/nông dân của tenant này không được lộ cho tenant khác (`04-compliance.md:124`).

---

## 3. Danh sách tính năng hướng nông dân

Độ khó: S = vài ngày–2 tuần, M = 2–6 tuần, L = trên 6 tuần hoặc cần đối tác/pháp lý.

| # | Tính năng | Giá trị nông dân | Giá trị thương lái | Độ khó | Phụ thuộc dữ liệu có sẵn / còn thiếu |
|---|---|---|---|---|---|
| F1 | **Phiếu cân điện tử gửi Zalo/SMS ngay khi cân**: số phiếu, loại hàng, cân bì/bì/thực, đơn giá, thành tiền, thời gian, ảnh cân | Có bằng chứng ngay tại chỗ, hết lo cân gian | Giảm tranh chấp, nhân viên cân khó gian lận | M | Có: `WeighingTicket` (Gross/Tare/Net, TicketNo), `PurchaseOrderDetail`, `Farmer.PhoneNumber` (`Farmer.cs:14`). Thiếu: ảnh cân, trường tạp chất, kênh gửi Zalo/SMS (ZNS/SMS brand name, cần đăng ký, chi phí/tin), mẫu tin |
| F2 | **Trang công nợ/ứng vốn nông dân tự xem** qua link ký tên một lần (từ Zalo/SMS), không cài app, không mật khẩu | Biết rõ mình còn nhận bao nhiêu, đã ứng bao nhiêu, khấu trừ gì | Giảm cuộc gọi hỏi số dư, tăng niềm tin | M | Có: `PurchaseOrder` Gross/Advance/Loss/NetPayable (`PurchaseOrder.cs:27-36`), `PurchaseAdvance`. Thiếu: sổ cái công nợ riêng (compliance doc nhắc `FarmerDebtLedger`, chưa có), bản ghi lần trả nốt, token link, bảo mật PII |
| F3 | **Thanh toán VietQR kèm biên nhận** (tenant chuyển khoản cho nông dân, app ghi nhận đối soát và gửi biên nhận) | Có chứng từ trả tiền, nhận tiền nhanh hơn tiền mặt | Có chứng từ không dùng tiền mặt, đối soát | L | Có: `PurchaseAdvance.PaymentMethod` (string, `PurchaseAdvance.cs:16`). Thiếu: enum phương thức, bản ghi thanh toán, tài khoản ngân hàng nông dân (dữ liệu nhạy cảm, cần mã hóa), webhook. **Pháp lý:** Arily không được giữ tiền/chi hộ qua tài khoản của Arily (`04-compliance.md:84-88`) |
| F4 | **Bảng giá tham khảo theo vùng/ngày** (giá thương lái niêm yết cho hôm nay + giá tham chiếu công khai) | Biết giá khi thương lượng, giảm thông tin bất đối xứng | Thương lái niêm yết giá rõ tạo uy tín; ít bị trả giá vì tin đồn | M | Có: `PurchaseOrder.UnitPrice`, `PurchaseOrderDetail.UnitPrice`, vùng ở `CollectionSession.RegionProvinceCode`. Thiếu: module giá thị trường (chỉ có doc `ProductPlanning.md:272-283`), nguồn giá tham chiếu hợp pháp. Giá do từng tenant tự đặt, hiển thị giá của chính tenant sang nông dân của họ thì dễ; gộp giá liên-tenant là việc khác, cần chống thao túng và cân nhắc dữ liệu cạnh tranh |
| F5 | **Nhật ký canh tác đơn giản** (ảnh + giọng nói, ngày phun/bón/thu hoạch) → xuất hồ sơ mã số vùng trồng/VietGAP | Làm hồ sơ không cần ghi sổ tay, mở đường bán DN/xuất khẩu | Có hồ sơ vùng trồng để bán giá cao | L | Có: `FarmerGarden` (diện tích, lat/long, sản lượng ước tính). Thiếu: toàn bộ log canh tác, lưu ảnh/âm thanh, speech-to-text tiếng Việt, mẫu hồ sơ theo quy định (`04-compliance.md` mục 5, cần kiểm chứng) |
| F6 | **Truy xuất QR tới hộ/vườn** (người mua scan thấy vườn, ngày thu hoạch) | Có thể được trả giá cao hơn; thấy tên mình trên sản phẩm | Bán cho DN/siêu thị/xuất khẩu với giá tốt hơn | L | Có: `PurchaseOrder.GardenId`, `FarmerGarden`. Thiếu: entity lô hàng/kho (chưa thấy), trang truy xuất công khai, kiểm soát PII (ẩn SĐT/địa chỉ chính xác, `04-compliance.md:106-108`), pháp lý truy xuất |
| F7 | **Đặt cọc/hợp đồng bao tiêu điện tử, chống bẻ kèo hai chiều** (giá, sản lượng, thời gian, cọc; hai bên xác nhận bằng OTP/Zalo) | Giá và ngày cắt được giữ, thương lái khó bẻ kèo | Nông dân cũng không bán lén cho người khác, giữ được nguồn | L | Thiếu hoàn toàn: entity hợp đồng/cọc, chữ ký điện tử. `PurchaseOrder.ExpectedQuantityKg` chỉ là dữ liệu đơn. Pháp lý chữ ký điện tử/hợp đồng cần luật sư. Với S thì chỉ làm "xác nhận giá hẹn" bằng tin nhắn |
| F8 | **Lịch thu hoạch & dự báo sản lượng** (nông dân báo ngày chín, thương lái xếp lịch cắt) | Biết khi nào có người mua, đỡ hàng chín mà không ai tới | Lập kế hoạch xe/nhân công, gom đủ hàng | M | Có: `FarmerGarden.EstimatedYieldKg`, `CollectionSession.SessionDate`. Thiếu: ngày thu hoạch dự kiến, luồng xác nhận |
| F9 | **Cảnh báo thời tiết/sâu bệnh/xâm nhập mặn** | Giảm thiệt hại | Giảm rủi ro nguồn hàng | M–L | Có: Lat/Long vườn. Thiếu: nguồn dữ liệu thời tiết/mặn chính thống (API bên thứ ba), kênh gửi. Giá trị tốt nhưng không đặc thù Arily, có thể dùng dịch vụ có sẵn; làm sau |
| F10 | **Điểm tín dụng từ lịch sử giao dịch để vay (vd Agribank)** | Có hồ sơ chứng minh doanh thu để vay, ít lệ thuộc ứng vốn đắt của thương lái | Phụ thuộc nguồn hàng ổn định | L | Có: `Farmer.ReputationScore` (`Farmer.cs:22`; mapper còn `Ignore` tại `ArilyApplicationAutoMapperProfile.cs:21`, chưa dùng thực tế). **Cẩn trọng pháp lý:** chấm điểm tín dụng/chia sẻ dữ liệu với ngân hàng cần đồng ý rõ ràng theo mục đích (`04-compliance.md:114-115`, mục đích riêng, không dùng chấm điểm liên-tenant) và có thể chịu quy định hoạt động thông tin tín dụng (cần luật sư). Đề xuất: chỉ cung cấp "bản sao sổ giao dịch có chữ ký" do nông dân tự tải/chia sẻ, không tự chấm điểm gửi ngân hàng |
| F11 | **Trả lời/khiếu nại một chạm**: nút "Tôi thấy sai" trên phiếu/công nợ, tạo ticket cho thương lái, giữ lịch sử | Có kênh phản đối có ghi nhận | Xử lý có hồ sơ, giảm cãi miệng | S–M | Thiếu: entity khiếu nại. Rẻ, nên làm cùng F1/F2 |
| F12 | **Giải thích khấu trừ**: hiển thị vì sao trừ (hao hụt, tạp chất, bì) bằng câu đơn giản | Hiểu mình bị trừ gì | Khó bị nghi ngờ gian | S | Có: `LossAmount`, `TareWeightKg`, `GradeName`. Thiếu: lý do hao hụt dạng danh mục (doc có: dập/hư/không đạt chuẩn, `ProductPlanning.md:112-116`) |

**Loại/hoãn khỏi 6 tháng đầu:** F9 (dịch vụ ngoài làm tốt hơn, Arily ghép sau), F10 (rủi ro pháp lý cao, cần đối tác ngân hàng), F7 bản đầy đủ (cần luật sư, chữ ký điện tử). **Tính năng em bổ sung:** F11, F12 (rẻ, tác động trực tiếp tới niềm tin).

---

## 4. Nguyên tắc UX cho nông dân

1. **Không bắt tài khoản.** Vào bằng link một lần gửi qua Zalo/SMS (token ngắn hạn gắn SĐT); cần xác thực thì OTP/Zalo. Không mật khẩu, không cài app, không form đăng ký.
2. **Ngôn ngữ đời thường.** "Tiền còn lại bác nhận" thay vì "NetPayableAmount"; câu ngắn, không thuật ngữ kế toán; dùng "kg", "đồng", nhóm số bằng dấu chấm (1.250.000đ) và đọc to số tiền khi bấm nút loa.
3. **Chữ to, tương phản cao**, nút lớn, một việc mỗi màn hình (đồng bộ nguyên tắc chữ lớn/nút lớn của app thương lái, `03-ui-ux-trader-app.md:67-75, 240-243`). Số tiền là phần to nhất.
4. **Giọng nói là công dân hạng nhất:** nút "Đọc cho tôi nghe" (TTS tiếng Việt), nhập bằng giọng nói cho nhật ký (`03-ui-ux-trader-app.md:142`). Nghe số tiền quan trọng hơn đọc.
5. **Chạy trên 3G/2G yếu:** trang web nhẹ, vài chục KB, không SPA nặng, ảnh nén, hoạt động khi mất mạng nửa chừng; SMS là phương án dự phòng khi Zalo không tới. Phía thương lái đã offline-first (`ProductPlanning.md:64-67`), phiếu gửi phải có hàng đợi gửi lại.
6. **Bằng chứng nhìn được:** ảnh cân, chữ ký/đồng ý, giờ giấc. Nông dân tin ảnh hơn bảng số.
7. **Tiếng dân tộc nếu khả thi:** bắt đầu bằng giọng đọc/bản thu âm cho tiếng Ê Đê, Gia Rai… qua phiên dịch viên/cán bộ khuyến nông địa phương trên một vài câu cốt lõi (số tiền, số cân, "còn lại"). Không hứa dịch toàn bộ; chất lượng máy dịch cho các ngôn ngữ này [cần kiểm chứng]. Biểu tượng + màu hỗ trợ khi ngôn ngữ chưa có.
8. **Riêng tư:** che SĐT/số tài khoản, chỉ hiển thị dữ liệu của chính họ; lấy đồng ý ghi nhận khi thương lái thêm nông dân (`04-compliance.md:114`). Cho phép trống SĐT là việc compliance đã nêu (`:116`) nhưng F1/F2 cần SĐT, nên nông dân không có SĐT chỉ nhận phiếu in.
9. **Không thay thế người:** người thân/nhân viên cân đọc cho nông dân khi cần. In phiếu giấy vẫn là mặc định song song (`ProductPlanning.md:58-62`).

---

## 5. TOP 5 cho 6 tháng đầu (tác động lớn / chi phí thấp)

| Hạng | Tính năng | Vì sao |
|---|---|---|
| 1 | **F1 Phiếu cân điện tử qua Zalo/SMS** | Đánh vào nỗi đau lớn nhất (nghi cân). Dữ liệu `WeighingTicket` đã có; thêm ảnh cân + kênh gửi. Thương lái thấy lợi ngay (ít cãi). Nền cho mọi tính năng khác |
| 2 | **F2 Link công nợ nông dân tự xem** | Công thức công nợ đã nằm trong doc và `PurchaseOrder`; chủ yếu là một trang đọc-chỉ nhẹ. Giảm gọi hỏi số dư, tăng minh bạch ứng vốn. Cần xây sổ công nợ riêng và bản ghi thanh toán trước |
| 3 | **F12 + F11 Giải thích khấu trừ và nút "Tôi thấy sai"** | Rất rẻ (S), biến dữ liệu hao hụt/bì thành sự tin cậy, tạo kênh khiếu nại có hồ sơ. Ghép vào trang của F1/F2 |
| 4 | **F3 (bản nhẹ) Biên nhận thanh toán + VietQR đến tài khoản tenant** | Rút ngắn thời gian nhận tiền, có chứng từ không tiền mặt. Bản nhẹ: chỉ sinh VietQR và ghi nhận xác nhận/đối soát thủ công; chưa tự động chi hộ, tránh rủi ro cấp phép (`04-compliance.md:84-88`). Cần sửa `PaymentMethod` thành enum (`:91`) |
| 5 | **F4 (bản nhẹ) Bảng giá niêm yết của chính thương lái theo ngày/phiên** | Dữ liệu giá đã có ở đơn/phiên. Thương lái đăng "giá hôm nay" gửi nhóm Zalo nông dân; chưa làm giá thị trường liên-tenant. Tạo minh bạch giá mà ít rủi ro |

Chuẩn bị nền (không tính hạng): entity consent + che PII + hàng đợi gửi tin (`04-compliance.md:114,118`), vì mọi mục trên đều gửi dữ liệu cá nhân ra ngoài.

**Để 6–12 tháng:** F8 lịch thu hoạch (cần đủ nông dân dùng F1/F2), F5/F6 nhật ký + truy xuất (khi có DN/xuất khẩu thật sự mua), F7 hợp đồng điện tử đầy đủ. **Chưa làm:** F10, F9.

---

## 6. KPI tác động lên nông dân

Đo theo tenant, so trước/sau khi bật tính năng; mỗi KPI ghi đúng định nghĩa để đo được từ dữ liệu.

| KPI | Định nghĩa | Nguồn dữ liệu | Hướng tốt |
|---|---|---|---|
| Thời gian nhận tiền | Từ `WeighedAt` đến thời điểm xác nhận trả nốt (cần bản ghi thanh toán) | `WeighingTicket.WeighedAt` có; thanh toán cuối thiếu | Giảm (trung vị, P90) |
| % phiếu có biên nhận số | Số phiếu cân đã gửi thành công / tổng phiếu | Cần log gửi tin | Tăng |
| Tỷ lệ tranh chấp cân | Số khiếu nại liên quan cân / tổng phiếu (F11) | Cần entity khiếu nại | Giảm; lưu ý ban đầu có thể tăng do dễ báo cáo |
| Thời gian giải quyết khiếu nại | Từ tạo đến đóng | F11 | Giảm |
| % nông dân tự xem công nợ | Số nông dân mở link ít nhất 1 lần/tháng / số nông dân có công nợ | Log mở link | Tăng |
| % nông dân trả lời/xác nhận phiếu | Bấm "Đúng" trên phiếu | F1 | Tăng |
| Tỷ lệ tiền nhận qua kênh có chứng từ | Giá trị thanh toán không tiền mặt / tổng thanh toán | `PaymentMethod` chuẩn hóa | Tăng |
| Tỷ lệ nông dân quay lại bán cho cùng thương lái mùa sau | Số nông dân có đơn mùa này và mùa trước | `PurchaseOrder.FarmerId`, `PurchaseDate` | Tăng (lợi ích win-win cho thương lái) |
| Chênh lệch giá nhận được so với giá tham chiếu vùng | (UnitPrice − giá tham chiếu)/giá tham chiếu, theo phiên | `UnitPrice` có; giá tham chiếu thiếu (F4 liên-tenant) | Thu hẹp chênh lệch bất lợi |
| % lô có hồ sơ vùng trồng | Số hộ có `FarmerGarden` đủ lat/long + nhật ký / tổng hộ | Sau F5/F6 | Tăng |
| Mức hài lòng nông dân | Hỏi 1 câu bằng biểu tượng sau mỗi phiếu ("Phiếu rõ ràng chưa?") | Cần thu thập | Tăng |
| Độ tin cậy gửi tin | Tỷ lệ tin gửi thành công, thời gian giao | Log nhà cung cấp | Tăng |

**Lưu ý đo lường:** KPI là chỉ số về nông dân nên cần đồng ý lưu và dùng dữ liệu (`04-compliance.md:114-115`). Không dùng KPI để chấm điểm cá nhân nông dân. Chỉ tiêu mục tiêu cụ thể (ví dụ giảm tranh chấp X%) chưa có baseline, nên đặt sau 1–2 tháng đo thử với vài tenant.

---

## 7. Câu hỏi mở cho trưởng nhóm / chủ dự án

1. Bật tính năng minh bạch theo tenant là mặc định hay tuỳ chọn? (em đề xuất tuỳ chọn, bật mặc định cho tenant mới.)
2. Kênh gửi: Zalo ZNS (cần OA + đăng ký mẫu, tốn phí/tin) hay SMS brand name trước? Chưa tra giá và điều kiện, **[cần kiểm chứng]**.
3. Có chấp nhận làm F3 chỉ ở mức sinh VietQR + đối soát thủ công trong 6 tháng đầu không?
4. Có nguồn giá tham chiếu hợp pháp cho F4 liên-tenant chưa?
5. Cần phỏng vấn thực địa ít nhất 3 hộ mỗi persona trước khi khoá thiết kế UI.
