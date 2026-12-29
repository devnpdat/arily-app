# 02 - Phân tích thị trường Việt Nam & đối thủ (Arily)

> Phạm vi: chỉ phân tích, không sửa code.
> Nguồn: hiểu biết chung đến 2025-2026. Phiên này không tra được web (WebSearch bị từ chối theo luật nhân viên), nên **mọi số liệu đều chưa kiểm chứng**. Đã gắn nhãn `[CKC]` = chưa kiểm chứng.
> Nhãn: **[Suy luận]** là em suy ra từ logic ngành, không phải dữ kiện đã đối chiếu. **[Plan]** là thấy trong tài liệu kế hoạch của repo.
> Trong `docs/planning/06-startup-roadmap-trader-saas.md` chỉ thấy dòng 228 "ít đối thủ" (chưa có phân tích đối thủ/giá). Phần giá, beachhead: KHÔNG THẤY trong 06.

---

## 1. Bức tranh chuỗi nông sản VN

### 1.1 Chuỗi giá trị

```
Nông dân/chủ vườn → Thương lái/cò (gom nhỏ) → Vựa/đầu nậu (gom lớn, sơ chế, đóng gói)
   → Doanh nghiệp thu mua/xuất khẩu (nhà máy, đóng gói, chế biến) → TQ / EU / US / ASEAN / Nhật-Hàn
```

- Nông dân: sản xuất nhỏ lẻ (hộ 0,5-3 ha là phổ biến) [CKC]. Bán "tại vườn" hoặc bán đứng cây/đứng vườn cho thương lái.
- Thương lái/cò: cầm vốn mỏng, chạy xe/ghe, thường làm cho 1 vựa hoặc nhiều vựa. Thu nhập từ chênh lệch giá và phí/kg.
- Vựa/đầu nậu: có kho/bãi, cân lớn, xe tải, nhân công bốc xếp, bán cho DN hoặc xuất tiểu ngạch. Là **nút thắt gom hàng và chịu rủi ro công nợ lớn nhất**. [Suy luận]
- DN/xuất khẩu: cần mã số vùng trồng (MSVT), mã cơ sở đóng gói, hồ sơ truy xuất, kiểm dư lượng, chứng nhận (GlobalGAP/VietGAP tùy thị trường).
- Trung Quốc là thị trường lớn nhất của rau quả tươi và sầu riêng [CKC]. Từ khi TQ siết quy định (mã số vùng trồng, cơ sở đóng gói, kiểm Cadimi/vàng ô), thương lái tiểu ngạch thuần túy bị ép chuyển dần sang chính ngạch. [CKC, hiểu biết 2024-2025]

### 1.2 Ngành hàng trọng điểm (đặc điểm liên quan phần mềm)

Kim ngạch xuất khẩu chỉ là bậc độ lớn để so sánh, `[CKC]`.

| Ngành hàng | Vùng chính | Mùa vụ (xấp xỉ) | Kim ngạch XK năm 2024 (ước lượng, CKC) | Đặc điểm cho phần mềm |
|---|---|---|---|---|
| Sầu riêng | Tây Nguyên (Đắk Lắk, Lâm Đồng), ĐBSCL (Tiền Giang, Bến Tre, Cần Thơ), ĐNB (Đồng Nai) | Chính vụ ~T4-T8; rải vụ nhờ xử lý ra hoa | vài tỷ USD, nhóm cao nhất của rau quả | Giá/kg cao, giá theo loại A/B/C, cắt theo ngày, tranh chấp "bẻ kèo", mã vùng trồng bắt buộc cho TQ |
| Thanh long | Bình Thuận, Long An, Tiền Giang | Quanh năm, rộ T5-T9 | vài trăm triệu USD | Xuất tươi TQ, giá biến động mạnh |
| Xoài | ĐBSCL (Đồng Tháp, An Giang), ĐNB | ~T3-T6 | trăm triệu USD | Nhiều giống, phân loại kích cỡ |
| Chuối | ĐNB, Tây Nguyên, ĐBSCL | Gần như quanh năm | trăm triệu USD | Đơn giá thấp, khối lượng lớn, cân tạ/tấn |
| Lúa gạo | ĐBSCL | 3 vụ/năm (ĐX, HT, TĐ) | ~5 tỷ USD [CKC] | Chuỗi dài, bán theo ruộng/ghe, thương lái xay xát, công nợ lớn, độ ẩm/tạp chất |
| Cà phê | Tây Nguyên | Thu hoạch ~T10-T2 | ~5 tỷ USD [CKC] | Đại lý cấp 1/2, bán theo độ ẩm, ứng phân thuốc rất phổ biến |
| Hồ tiêu | Tây Nguyên, ĐNB | ~T2-T4 | ~1 tỷ USD [CKC] | Giá khô, chu kỳ giữ hàng chờ giá |
| Điều | ĐNB (Bình Phước) | ~T2-T5 | vài tỷ USD (chủ yếu nhân điều chế biến) [CKC] | Nhập hạt thô từ nước ngoài, thương lái nội địa mua hạt |
| Thủy sản | ĐBSCL | Quanh năm | ~10 tỷ USD [CKC] | Cá tra, tôm; chuỗi lạnh, DN lớn, kiểm kháng sinh |
| Rau | ĐBSCL, Đà Lạt | Quanh năm, theo luống | thị trường nội địa là chính | Hàng nhanh hỏng, bán sỉ chợ đầu mối, thanh toán nhanh |

Ghi chú vùng:
- **ĐBSCL**: nhiều sông rạch → thương lái đi ghe, mạng yếu ở vườn; cây ăn trái, lúa, thủy sản; vựa dày đặc.
- **Tây Nguyên**: cà phê, hồ tiêu, sầu riêng; đại lý ứng vốn/phân thuốc rất phổ biến, địa bàn rộng, 4G yếu ở rẫy.
- **ĐNB**: sầu riêng, chuối, điều, cao su; gần TP.HCM và cảng.

---

## 2. Pain point theo từng bên

| Bên | Pain point (cụ thể) | Loại bằng chứng |
|---|---|---|
| **Nông dân** | Ép giá khi bán đứng vườn; cân gian/trừ bì, trừ "hao" tùy tiện; không biết giá thị trường tại thời điểm cắt; nợ gối đầu (thương lái trả chậm); mua chịu phân thuốc rồi bị trừ vào giá bán, lãi cao; bị bẻ kèo/hủy cọc khi giá rớt; thiếu thông tin MSVT, VietGAP | Phổ biến trong báo chí/khảo sát ngành, [Suy luận] về mức độ, [CKC] |
| **Thương lái** | Vốn mỏng, ứng tiền trước cho chủ vườn nhưng không có chứng từ chặt; sổ tay nhiều nơi, sai/lẫn, quên nợ; tiền mặt nhiều, rủi ro mất/tính sai; giá lên xuống trong ngày, chốt giá cọc rồi giá rớt → hủy cọc; vựa nợ tiền thương lái; nhiều chuyến đi cùng lúc, khó biết lời/lỗ từng chuyến | [Suy luận] từ vận hành điển hình |
| **Vựa/đầu nậu** | Công nợ hai chiều (phải thu từ DN/đại lý; phải trả cho thương lái và nông dân); cân nhiều điểm, nhiều người cân; hao hụt, tồn kho tươi hỏng; quản lý nhân công bốc xếp (trả theo kg/ngày); xe tải, cước; hồ sơ cho DN (hóa đơn, bảng kê); không rõ lãi gộp theo lô | [Suy luận] |
| **DN/xuất khẩu** | Thiếu nguồn hàng đủ chuẩn; MSVT, mã cơ sở đóng gói đủ hồ sơ; truy xuất theo lô (từ vườn → vựa → cơ sở đóng gói); kiểm dư lượng, kim loại nặng, Cadimi/vàng ô (sầu riêng); thông quan cửa khẩu (ùn tắc, thay đổi quy định phía TQ); thanh toán, tỷ giá, chứng từ; mua hàng qua nhiều lớp trung gian khó đối soát | Quy định/quan sát ngành 2024-2025 [CKC]; mức độ chi tiết là [Suy luận] |

Điểm chung mà phần mềm có thể giải quyết được ngay (không phụ thuộc cơ quan nhà nước): **ghi cân, ghi nợ, ghi tạm ứng minh bạch, in phiếu, đối soát, báo cáo lãi/lỗ theo chuyến**. Các vấn đề cần cơ quan/thị trường (thông quan, kiểm dư lượng, MSVT) chỉ nên hỗ trợ ở mức lưu hồ sơ và gắn lô.

---

## 3. Đối thủ / giải pháp hiện có

Lưu ý quan trọng: em không kiểm chứng được tên sản phẩm, giá, hay trạng thái hoạt động (web bị chặn). Cột "Giá" chỉ là bậc độ lớn từ hiểu biết cũ; **cần trưởng nhóm tra lại trước khi dùng vào pitch/quyết định**. Tên có dấu `(?)` là em không chắc còn tồn tại hoặc đúng tên.

| # | Giải pháp | Đối tượng | Tính năng chính | Giá (CKC) | Điểm mạnh | Điểm yếu / khoảng trống cho Arily |
|---|---|---|---|---|---|---|
| 1 | **Excel / sổ tay giấy** | Đa số thương lái, vựa | Ghi cân, nợ, tạm ứng thủ công | 0 đ | Quen, không cần học, không cần mạng | Sai sót, mất sổ, không có công nợ liên thông, không báo cáo lãi/lỗ, không có bằng chứng khi tranh chấp |
| 2 | **Zalo (nhóm chat, ghi chú, chuyển khoản)** | Mọi bên | Chat, gửi ảnh phiếu, hỏi giá | 0 đ | Mọi người đã dùng | Không có sổ cái; thông tin trôi theo tin nhắn |
| 3 | **KiotViet** | Bán lẻ/cửa hàng, ngành hàng nhiều loại | POS, tồn kho, công nợ khách, báo cáo | vài trăm nghìn đ/tháng (CKC) | Thương hiệu mạnh, phổ biến, đại lý hỗ trợ rộng | Mô hình bán lẻ theo SKU, **không có "phiên thu mua/cân tại vườn", nông dân là nhà cung cấp, bì/độ ẩm, offline ngoài vườn yếu** [Suy luận] |
| 4 | **Sapo** | Bán lẻ, đa kênh | POS, đơn online, kho | tương tự KiotViet (CKC) | Tích hợp sàn TMĐT | Cùng điểm yếu với KiotViet; không thiết kế cho thu mua nông sản |
| 5 | **MISA (eShop / AMIS / kế toán)** | Kế toán, DN nhỏ-vừa | Kế toán, hóa đơn điện tử, kho | từ vài trăm nghìn đến hàng triệu đ/tháng (CKC) | Hóa đơn điện tử, kế toán chuẩn VN | Nặng với thương lái cá thể; không có quy trình thu mua tại vườn |
| 6 | **Phần mềm quản lý vựa/thương lái chuyên biệt** | Vựa/thương lái | Cân, công nợ nông dân | Không rõ | [Có thể có vài sản phẩm nhỏ, nội bộ hoặc theo vùng] | KHÔNG THẤY dữ liệu đủ để kết luận; **cần khảo sát tại chỗ ở ĐBSCL/Tây Nguyên**. Đây là cơ sở cho nhận định "ít đối thủ" ở `06:228` |
| 7 | **App sổ nợ/sổ bán hàng cá nhân (dạng "Sổ Bán Hàng", "Sổ Nợ"… (?))** | Tiểu thương | Ghi nợ khách, nhắc nợ | Miễn phí / freemium (CKC) | Dễ dùng, mobile, phổ biến với tạp hóa | Không có phiên thu mua/cân, không có GPS vườn, không in phiếu cân |
| 8 | **Sàn nông sản (Postmart, Voso…)** | Người mua B2B/B2C, nông hộ | Đăng bán, kết nối mua | thu phí hoa hồng (CKC) | Có khả năng kết nối cung-cầu | Là sàn/kênh bán, **không phải công cụ vận hành sổ sách thương lái**; tình trạng hoạt động cần kiểm lại |
| 9 | **App nông nghiệp (2Nông (?), Nông Sản Việt (?), …)** | Nông dân | Giá, kỹ thuật, kết nối | Miễn phí / freemium (CKC) | Tiếp cận nông dân | Tập trung thông tin/kỹ thuật; không giải bài toán công nợ thương lái |
| 10 | **MimosaTEK** | Nông trại/DN | IoT tưới, giám sát đất | Dự án/dịch vụ (CKC) | Công nghệ nông nghiệp thông minh | Ở đầu chuỗi sản xuất, không phải thu mua |
| 11 | **Fasal** (Ấn Độ, không phải VN) | Nông dân Ấn Độ | Dự báo/tư vấn canh tác | — | Tham chiếu mô hình | Không phục vụ VN; chỉ để tham khảo, không phải đối thủ trực tiếp |
| 12 | **TE-FOOD** | DN thực phẩm/nông sản | Truy xuất nguồn gốc, tem QR, blockchain | Thu theo DN/dự án (CKC) | Truy xuất, đối thoại với DN, đối tác chính phủ | Không có công nợ/cân/kho thương lái; chi phí cao với cá thể |
| 13 | **iCheck / Check Vàng (?)** | Người tiêu dùng, nhãn hàng | Quét mã xác thực hàng hóa | Thu theo nhãn hàng (CKC) | Quen thuộc với người tiêu dùng | Hướng hàng đóng gói tiêu dùng, không phải thương lái |
| 14 | **Cổng truy xuất nguồn gốc quốc gia** | Cơ quan quản lý/DN | Đăng ký truy xuất, mã định danh | Chủ yếu miễn phí/chính sách (CKC) | Có tính pháp lý, là chuẩn tham chiếu | Cần nhập liệu thủ công, không hỗ trợ vận hành thu mua hằng ngày |
| 15 | **Zalo Mini App** | Mọi tổ chức | Ứng dụng nhẹ trong Zalo | Nền tảng (miễn phí/phí cho dev) (CKC) | Không cần cài app, kênh quen thuộc | Là **kênh phân phối**, không phải đối thủ; giới hạn offline và phần cứng (Bluetooth cân/máy in) [Suy luận] |

### 3.1 Khoảng trống Arily có thể chiếm

1. **Phiên thu mua + cân + tạm ứng + công nợ nông dân gắn liền một luồng** (KiotViet/Sapo không có khái niệm "nông dân là nhà cung cấp, thu tại vườn"). [Suy luận]
2. **Offline-first tại vườn + in phiếu Bluetooth + ảnh/giọng nói** [Plan: ProductPlanning.md mục 2.1 dòng 52-67].
3. **Báo cáo lãi/lỗ theo chuyến/lô** (thương lái ít khi biết lãi thật).
4. **Bằng chứng giao dịch** (phiếu cân có ảnh, GPS, giờ cân) giảm tranh chấp cân gian/bẻ kèo.
5. **Cầu nối truy xuất ở mức nhẹ**: gắn lô → vườn → MSVT, xuất bảng kê phục vụ DN; không tự làm blockchain.
6. Chưa có: tích hợp VietQR, ví, và sổ cái chuẩn cho vựa hai chiều (phải thu/phải trả).

Rủi ro cạnh tranh: KiotViet/MISA thêm module "thu mua nông sản"; Zalo/ngân hàng tặng sổ nợ miễn phí; DN lớn tự làm hệ thống (không phải khách hàng mục tiêu). [Suy luận]

---

## 4. Hành vi số của người dùng

| Quan sát | Hàm ý thiết kế | Loại |
|---|---|---|
| Zalo là kênh liên lạc chính; Facebook cho nhóm mua bán | Chia sẻ phiếu/sao kê qua Zalo (ảnh hoặc link); đăng nhập bằng số điện thoại + OTP (có thể qua Zalo); cân nhắc Zalo Mini App cho phần xem công nợ của nông dân | Phổ biến, [CKC] |
| Điện thoại Android tầm thấp (RAM 3-4 GB, dung lượng đầy), nhiều máy cũ | App nhẹ, ít RAM, ảnh nén, đồng bộ nền tiết kiệm pin; hỗ trợ Android cũ | [Suy luận] |
| Mạng yếu/mất sóng ở vườn, ruộng, rẫy | **Offline-first bắt buộc**, hàng đợi đồng bộ, giải quyết xung đột an toàn | [Plan] khớp |
| Tuổi cao, ít gõ chữ, ngón tay to, thường làm việc ngoài trời nắng | Chữ lớn, tương phản cao, ít bước; **nhập giọng nói** (đọc số kg, giá), nút lớn, số bàn phím to | [Suy luận] |
| Tin ảnh hơn chữ | Chụp ảnh cân + ảnh hàng gắn vào giao dịch | [Plan] khớp |
| Cần chứng từ giấy tại chỗ | **In phiếu Bluetooth** (máy in nhiệt 58mm/80mm), phiếu cân, phiếu tạm ứng | [Plan] khớp |
| Tiền mặt vẫn nhiều, nhưng chuyển khoản qua app ngân hàng đã phổ biến | **VietQR** ngay trên phiếu để nông dân quét nhận tiền; đối soát theo mã giao dịch (cần tích hợp ngân hàng/aggregator, chưa rõ chi phí) | [Suy luận], [CKC] |
| Tên người/biệt danh, không phải họ tên đầy đủ | Danh bạ chủ vườn tìm theo biệt danh, số điện thoại, vị trí | [Suy luận] |

Điểm cần kiểm: tỉ lệ Android vs iOS theo nhóm tuổi, tỉ lệ có tài khoản ngân hàng/dùng VietQR ở nông hộ vùng sâu, độ phủ 4G ở vùng mục tiêu. **KHÔNG THẤY** số liệu trong repo; cần khảo sát.

---

## 5. Kết luận

### 5.1 Định vị đề xuất

"**Sổ cái thu mua cầm tay cho thương lái và vựa**": cân tại vườn, ghi nợ/tạm ứng minh bạch, in phiếu, biết lãi/lỗ từng chuyến, chạy được khi mất mạng." Không định vị là sàn giao dịch hay hệ thống truy xuất blockchain.

Tránh: cạnh tranh trực diện POS bán lẻ (KiotViet/Sapo) và đua tính năng truy xuất với TE-FOOD.

### 5.2 Phân khúc khởi đầu (beachhead) - đề xuất [Suy luận, cần xác minh bằng phỏng vấn]

- **Vựa và thương lái sầu riêng/trái cây ở ĐBSCL (Tiền Giang, Bến Tre, Đồng Tháp...) và Tây Nguyên (Đắk Lắk)**, quy mô 3-20 nhân sự/thương lái cộng tác.
- Lý do chọn: giá trị/kg cao nên chấp nhận trả tiền phần mềm; công nợ lớn nên nỗi đau rõ; áp lực MSVT/hồ sơ từ TQ tạo động lực số hóa; cụm địa lý tập trung nên truyền miệng nhanh.
- Cân nhắc phương án thay thế: cà phê/hồ tiêu Tây Nguyên (đại lý ứng phân thuốc, công nợ theo vụ), vì mùa vụ rõ và quan hệ đại lý-nông dân bền. Chọn **một** ngành hàng trước, tránh dàn trải 10 ngành.

### 5.3 Mô hình giá (VNĐ/tháng) - đề xuất, chưa có dữ liệu sẵn lòng trả [CKC]

| Gói | Giá đề xuất | Nội dung |
|---|---|---|
| Miễn phí | 0 đ | 1 người dùng, giới hạn giao dịch/tháng, có phiếu in; để lan truyền |
| Thương lái | ~99.000-199.000 đ/tháng | Phiên thu mua, công nợ, đồng bộ, in phiếu, 1-3 thiết bị |
| Vựa | ~399.000-799.000 đ/tháng | Nhiều người cân/kho/nhân công, báo cáo lãi lỗ theo lô, xuất Excel |
| Doanh nghiệp | Thỏa thuận (từ ~1-3 triệu đ/tháng, CKC) | Nhiều chi nhánh, API, hồ sơ truy xuất, hỗ trợ riêng |

Nguyên tắc: giá thấp hơn nhiều so với một phiếu cân bị sai; trả theo **tháng hoặc theo mùa vụ** (nhiều thương lái chỉ hoạt động theo vụ → cân nhắc gói "theo vụ"); thanh toán qua VietQR/chuyển khoản, không bắt thẻ.
Biên lợi nhuận phụ thuộc chi phí SMS/OTP, lưu trữ ảnh, VietQR; **KHÔNG THẤY** bảng chi phí trong phần đã đọc (ProductPlanning.md đọc đến dòng 80).

### 5.4 Kênh phân phối

1. **Hội/nhóm thương lái, hợp tác xã (HTX)** ở vùng mục tiêu: demo tại cuộc họp, đào tạo 1 buổi cho cả nhóm.
2. **Đại lý phân bón/thuốc BVTV, đại lý cấp 1**: có quan hệ trực tiếp với nông dân và thương lái, có thể giới thiệu đổi lấy hoa hồng/ưu đãi.
3. **Nhóm Zalo/Facebook** nông sản theo ngành hàng, video hướng dẫn ngắn (1-2 phút) dạng "cân - in - ghi nợ".
4. **Nhân sự hiện trường (đại diện vùng)** hỗ trợ cài máy, ghép máy in Bluetooth; coi đây là chi phí thu hút khách, không bỏ qua.
5. Kênh phụ: đối tác DN xuất khẩu yêu cầu các vựa vệ tinh dùng hệ thống để có bảng kê và hồ sơ lô chuẩn.

### 5.5 Việc cần làm tiếp (để thay thế các nhãn CKC)

- Khảo sát 15-30 vựa/thương lái ở 2 vùng: đang dùng gì, sẵn lòng trả bao nhiêu, nỗi đau số 1.
- Kiểm tra lại giá và tính năng của KiotViet/Sapo/MISA/TE-FOOD, và xác nhận tên/trạng thái các app đánh dấu `(?)`.
- Tra số liệu XK mới nhất (Bộ NN&PTNT, Tổng cục Hải quan, VASEP, VICOFA, VPA).
- Kiểm tra quy định MSVT/mã cơ sở đóng gói hiện hành cho TQ và EU.
