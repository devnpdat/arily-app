# Kết quả tự tra cơ sở pháp lý (30/12/2026)

> **Không phải tư vấn pháp lý.** Em tra bằng bài viết của công ty luật, kế toán, báo chí và trang tổng hợp văn bản. Chưa đối chiếu nguyên văn từng điều. Trước khi bật tính năng cho khách thật, phải đối chiếu với văn bản gốc trên vbpl.vn hoặc congbao.chinhphu.vn.
> Câu hỏi gốc nằm ở [06-legal-checklist.md](06-legal-checklist.md).

Quy tắc: tính năng **không đủ cơ sở** thì để **tắt mặc định** bằng cờ cấu hình. Tính năng có cơ sở nhưng còn rủi ro thì giữ bật, kèm ghi chú.

## Tóm tắt quyết định

| # | Kết luận | Mức tin | Việc trong code |
|---|---|---|---|
| A1 | Mẫu **02/TNDN** (TT 20/2026/TT-BTC) thay 01/TNDN từ 12/3/2026 | Khá (nhiều nguồn) | Đổi nhãn bảng kê sang 02/TNDN, vẫn ghi "Bản nháp" |
| A2 | Chưa thấy nguồn nói bắt buộc ghi CCCD trên 02/TNDN | Thấp | Giữ cột định danh để trống, người lập ghi tay |
| A3 | Ngưỡng hộ KD **1 tỷ/năm** (NĐ 141/2026 sửa NĐ 68/2026) | Cao | Mặc định 1.000.000.000; vượt = **lớn hơn** 1 tỷ |
| A4 | Sổ hộ KD theo **TT 152/2025/TT-BTC** (thay TT 88/2021, hiệu lực 01/01/2026), mẫu S1a-HKD… | Khá | CSV sổ vẫn là bản tham khảo, chưa khớp từng cột S1a/S2a |
| A5 | Chi **từ 5 triệu/lần**, hoặc tổng trong ngày với cùng người bán từ 5 triệu, phải có chứng từ không tiền mặt mới được trừ chi phí (NĐ 320/2025, điểm c khoản 1 Điều 9) | Khá | Cảnh báo (không chặn) khi trả tiền mặt vượt ngưỡng; ghi chú ở chân bảng kê |
| B1 | Luật BVDLCN **91/2025/QH15**, hiệu lực 01/01/2026; NĐ hướng dẫn **356/2025/NĐ-CP**; xử phạt NĐ 330/2026 | Cao | Cập nhật căn cứ trong tài liệu consent |
| B2 | Chưa tra được kết luận cụ thể | — | Giữ giả định: thương lái là bên kiểm soát, Arily là bên xử lý |
| B3 | Dữ liệu vị trí xác định qua dịch vụ định vị thuộc nhóm **nhạy cảm** | Khá | Việc còn mở: mã hoá polygon và toạ độ (ghi ở phần rủi ro) |
| B4 | NĐ 13/2023 cho phép đồng ý bằng giọng nói/văn bản, nhưng phải ở dạng in hoặc sao chép được, hoặc kiểm chứng được. Chưa xác nhận Luật 91 còn giữ nguyên | Trung bình | Giữ: đồng ý do thương lái ghi hộ **bắt buộc có bằng chứng** (ảnh giấy ký, mã) |
| B5 | Nhiều nguồn nêu mốc **72 giờ**. Một nguồn nói NĐ 356 có thời hạn khác. Phạt theo NĐ 330/2026 | Trung bình | Runbook: báo trong 72 giờ (lấy mốc chặt hơn) |
| B6 | Zalo của VNG, máy chủ chủ yếu ở VN (nguồn thứ cấp). Không thấy là chuyển ra nước ngoài | Trung bình | Giữ ZNS, chỉ gửi khi có consent |
| B7 | Luật GDĐT 20/2023: hợp đồng điện tử là thông điệp dữ liệu. Chữ ký điện tử không bắt buộc là chữ ký số | Trung bình | Giữ P3-04 là **"xác nhận"**, ghi rõ không thay hợp đồng |
| B8 | Dịch vụ thông tin tín dụng cần giấy chứng nhận NHNN (NĐ 58/2021, sửa bởi NĐ 133/2024). Chưa rõ việc nông dân tự xuất có thuộc diện này không | **Không đủ cơ sở** | **P3-07 TẮT** (`App:CreditStatement:Enabled=false`) |
| B9 | Trung gian thanh toán cần giấy phép (NĐ 52/2024). Chỉ sinh mã QR, không giữ và không chuyển tiền thì nhiều khả năng không thuộc diện này (em tự suy luận) | Trung bình | Giữ P1-04. Không bao giờ giữ tiền hoặc chi hộ |
| C1 | EUDR (sửa bởi QĐ (EU) 2025/2650): DN lớn áp dụng từ 30/12/2026; DN vừa, nhỏ và thể nhân từ 30/6/2027 | Khá | Giữ các mốc trong `EudrReadinessEvaluator` |
| C2–C5 | Chưa tra (chuyên ngành, cần hỏi Cục hoặc Bộ) | — | Giữ nguyên: chỉ cảnh báo, nhập tay |
| C6 | NĐ 91/2020: tin **quảng cáo** chỉ gửi 7h–22h. Chưa thấy giới hạn giờ cho tin giao dịch | Khá | Giờ im lặng hiện tại 21h–6h, chặt hơn quy định, giữ nguyên |

**Tính năng tạm ẩn:** chỉ **P3-07** (sổ giao dịch cho vay). Các tính năng còn lại có cơ sở ở mức chấp nhận được, hoặc vốn chỉ là công cụ ghi chép hay cảnh báo, không thay thủ tục pháp lý.

## Chi tiết và nguồn

### A1, A2: Bảng kê thu mua không hoá đơn
- Mẫu 02/TNDN ban hành kèm TT 20/2026/TT-BTC, thay 01/TNDN của TT 78/2014. Công văn 2646/CT-CS (2026) nêu áp dụng từ 12/3/2026.
- Bảng kê do người đại diện theo pháp luật hoặc người được uỷ quyền ký. Chưa thấy nguồn nói bắt buộc ghi CCCD người bán. Một bài trên xcyber có nhắc tới CCCD, địa chỉ, SĐT, nhưng chưa xác minh.
- Nguồn: [Công văn 2646/CT-CS](https://thuvienphapluat.vn/cong-van/Thue-Phi-Le-Phi/Cong-van-2646-CT-CS-2026-huong-dan-chinh-sach-thue-703650.aspx) · [MISA 02/TNDN](https://sme.misa.vn/349797/bang-ke-02-tndn/) · [meinvoice](https://www.meinvoice.vn/?p=51891) · [Kế toán Thiên Ưng](https://ketoanthienung.net/mau-bang-ke-02-tndn-theo-thong-tu-20.htm_p26) · [xcyber](https://xcyber.vn/?p=11952) · [lsvn: hoá đơn khi thu mua nông sản](https://lsvn.vn/bo-tai-chinh-huong-dan-quy-dinh-hoa-don-chung-tu-khi-thu-mua-nong-san-a184522.html)

### A3: Ngưỡng hộ kinh doanh
- NĐ 141/2026/NĐ-CP (29/4/2026) thay cụm "500 triệu đồng" bằng "01 tỷ đồng" ở các Điều 3, 4, 8 của NĐ 68/2026. Hộ có doanh thu năm từ 1 tỷ trở xuống không phải nộp GTGT và TNCN. Hộ trên 1 tỷ phải dùng HĐĐT có mã hoặc HĐĐT khởi tạo từ máy tính tiền.
- Nguồn: [Kế toán An Phát](https://ketoananpha.vn/nghi-dinh-141-2026-nd-cp) · [MISA AMIS](https://amis.misa.vn/269759/nghi-dinh-141-2026-nd-cp/) · [Nhân Dân](https://nhandan.vn/ho-kinh-doanh-co-doanh-thu-hon-1-ty-dong-phai-dung-hoa-don-dien-tu-post959209.html) · [VnEconomy](https://vneconomy.vn/ho-kinh-doanh-co-doanh-thu-duoi-1-ty-dong-chua-bat-buoc-dung-hoa-don-dien-tu.htm) · [einvoice](https://einvoice.vn/tin-tuc/nghi-dinh-141-2026-nd-cp-dieu-chinh-chinh-sach-thue-hkd-cnkd)
- Còn mở: doanh thu tính trước hay sau VAT. Code đang tính **gồm** VAT (cách thận trọng, cảnh báo sớm hơn).

### A4: Sổ kế toán hộ kinh doanh
- TT 152/2025/TT-BTC (31/12/2025) thay TT 88/2021, hiệu lực 01/01/2026. Sổ chia theo nghĩa vụ thuế, gồm các mẫu S1a-HKD (sổ doanh thu) và S2a đến S2e-HKD.
- Nguồn: [Công báo](https://congbaocdn.chinhphu.vn/180507251028987904/2026/1/28/final-152signed-17695739990221209521402.pdf) · [VnEconomy](https://vneconomy.vn/ho-kinh-doanh-se-ap-dung-che-do-ke-toan-moi-tu-nam-2026.htm) · [Sapo](https://www.sapo.vn/blog/thong-tu-152-2025-tt-btc) · [TVPL](https://thuvienphapluat.vn/ma-so-thue/phap-luat-thue/file-excel-mau-so-ke-toan-thong-tu-1522025ttbtc-thay-the-tt882021-cho-ho-kinh-doanh-218224.html)
- Việc sau: đối chiếu cột của S1a-HKD với CSV sổ trong P2-03 (bản Công báo ở trên là nguồn gốc).

### A5: Thanh toán không dùng tiền mặt
- NĐ 320/2025/NĐ-CP (hiệu lực 15/12/2025), điểm c khoản 1 Điều 9: khoản chi từng lần từ 5 triệu đồng phải có chứng từ không tiền mặt. Nhiều lần dưới 5 triệu trong cùng ngày nhưng tổng từ 5 triệu cũng phải như vậy. Mua nông sản trực tiếp của người sản xuất được dùng bảng kê 02/TNDN. Nông dân không có tài khoản thì có thể chuyển cho bên thứ ba nếu có uỷ quyền bằng văn bản.
- Quy định này áp dụng cho bên mua tính thuế TNDN, tức doanh nghiệp thu mua. Với thương lái hộ KD, cảnh báo chỉ để tham khảo.
- Nguồn: [Báo Pháp Luật](https://doanhnhan.baophapluat.vn/thu-mua-nong-san-khong-hoa-don-duoc-tru-thue-tndn-khi-du-bang-ke-02-tndn-va-thanh-toan-khong-dung-tien-mat.html) · [VnEconomy](https://vneconomy.vn/cuc-thue-neu-dieu-kien-duoc-tinh-chi-phi-duoc-tru-khi-mua-nong-san-khong-hoa-don.htm) · [RSM](https://www.rsm.global/vietnam/sites/default/files/media/spotlight/2026/RSM_VN_Tax_Spotlight_Decree_3202025_guiding_the_2025_Law_on_Corporate_Income_Tax_vn.pdf) · [luatvietnam](https://luatvietnam.vn/tin-van-ban-moi/hoa-don-tu-5-trieu-dong-phai-thanh-toan-khong-tien-mat-de-duoc-tru-thue-tndn-186-106006-article.html)

### B1, B3, B4, B5: Bảo vệ dữ liệu cá nhân
- Luật 91/2025/QH15 (thông qua 26/6/2025, hiệu lực 01/01/2026). NĐ 356/2025/NĐ-CP hướng dẫn và thay NĐ 13/2023. NĐ 330/2026/NĐ-CP (19/8/2026) quy định xử phạt.
- Doanh nghiệp nhỏ và khởi nghiệp được chọn chưa áp dụng Điều 21, Điều 22 và khoản 2 Điều 33 (đánh giá tác động, nhân sự phụ trách) trong 5 năm. Arily nên vẫn giữ một hồ sơ đánh giá tác động gọn.
- Vị trí xác định qua dịch vụ định vị thuộc dữ liệu nhạy cảm.
- Thông báo sự cố: nhiều nguồn nêu 72 giờ. Bảng tóm tắt ghi phạt 100–300 triệu nếu không báo đúng hạn.
- Nguồn: [TVPL Luật 91](https://thuvienphapluat.vn/van-ban/Bo-may-hanh-chinh/Luat-Bao-ve-du-lieu-ca-nhan-2025-so-91-2025-QH15-625628.aspx) · [PwC Luật mới](https://www.pwc.com/vn/vn/publications/legal-news-brief/250811-personal-data-protection-law.html) · [PwC NĐ 356](https://www.pwc.com/vn/vn/publications/legal-news-brief/20260128-new-rules-personal-data-protection.html) · [EY NĐ 356](https://www.ey.com/vi_vn/technical/tax/tax-and-law-updates/nghi-dinh-so-356-2025-nd-cp-quy-dinh-chi-tiet-mot-so-dieu-va-bien-phap-thi-hanh-luat-bao-ve-du-lieu-ca-nhan) · [EY NĐ 330](https://www.ey.com/content/dam/ey-unified-site/ey-com/vi-vn/technical/tax/documents/ey-vn-decree-330-providing-sanctions-for-personal-data-protection.pdf) · [luatvietnam mẫu thông báo vi phạm](https://luatvietnam.vn/bieu-mau/mau-thong-bao-vi-pham-quy-dinh-ve-bao-ve-du-lieu-ca-nhan-moi-nhat-571-106398-article.html) · [Luật Minh Khuê mức phạt](https://luatminhkhue.vn/muc-phat-doi-voi-doanh-nghiep-lam-lo-du-lieu-ca-nhan-khach-hang-2026.aspx)

### B6: Zalo ZNS
- Zalo do VNG vận hành. Nguồn thứ cấp nói máy chủ chủ yếu đặt ở VN. Chưa có tài liệu chính thức về nơi lưu dữ liệu ZNS.
- Nguồn: [Hoàng Hà Mobile](https://hoanghamobile.com/tin-tuc/zalo-cua-nuoc-nao/) · [zalo.me products](https://zalo.me/en/products)

### B7: Xác nhận qua link
- Luật GDĐT 20/2023/QH15 (hiệu lực 01/7/2024), khoản 16 Điều 3: hợp đồng điện tử là hợp đồng thiết lập dưới dạng thông điệp dữ liệu. Chữ ký số chỉ là một loại chữ ký điện tử. Việc xác nhận qua link chứng minh được sự đồng ý, nhưng P3-04 không tự xưng là hợp đồng.
- Nguồn: [Luật 20/2023 (bản PDF)](https://binhphuoc.gov.vn/uploads/binhphuoc/news/2024_04/luat20-2023-qh15.pdf) · [Báo Pháp Luật](https://doanhnhan.baophapluat.vn/mot-so-diem-moi-cua-luat-giao-dich-dien-tu-nam-2023-52591.html) · [Bộ Tư pháp giới thiệu](https://vku.udn.vn/wp-content/uploads/2024/05/Tai-lieu-gioi-thieu-Luat-giao-dich-dien-tu_23.10.23_final.pdf)

### B8: Thông tin tín dụng (P3-07)
- NĐ 58/2021 (sửa bởi NĐ 133/2024): cung ứng dịch vụ thông tin tín dụng cần Giấy chứng nhận của NHNN, với điều kiện cao. Chỉ vài công ty có. Chưa có nguồn nói việc người vay tự xuất dữ liệu của mình có nằm ngoài phạm vi hay không. → **Tắt**, chờ ý kiến NHNN hoặc luật sư.
- Nguồn: luatvietnam.vn (NĐ 58/2021) · vcci.com.vn (tra lại theo số hiệu)

### B9: VietQR
- NĐ 52/2024/NĐ-CP: dịch vụ trung gian thanh toán cần giấy phép. Arily chỉ dựng chuỗi VietQR theo chuẩn công khai, không giữ tiền, không chuyển tiền.
- Nguồn: thuvienphapluat.vn (Decree 52/2024/ND-CP) · datafiles.chinhphu.vn (123/VBHN-NHNN)

### C1: EUDR
- Nguồn: taxnews.ey.com (2026-0237) · trade.ec.europa.eu · Baker McKenzie · KPMG

### C6: Giờ gửi tin
- NĐ 91/2020: tin nhắn quảng cáo chỉ gửi 7h–22h, trừ khi có thoả thuận khác. Đang có dự thảo nghị định thay NĐ 91 (Bộ Công an, 9/2026).
- Nguồn: [thitruongtaichinhtiente](https://thitruongtaichinhtiente.vn/tu-1-10-chi-duoc-nhan-tin-goi-dien-quang-cao-khi-nguoi-nhan-dong-y-28626.html) · [hethongphapluat Điều 13](https://hethongphapluat.com/nghi-dinh-91-2020-nd-cp-ve-chong-tin-nhan-rac-thu-dien-tu-rac-cuoc-goi-rac/dieu-13) · [Dự thảo thay NĐ 91](https://bocongan.gov.vn/media/bca-media/library-20260909084715-f7e1171f-eb0c-4ae2-97ed-7017b136dc65-1-nghi-inh-thay-the-n-91.doc)

## Rủi ro còn lại (ưu tiên)
1. **Toạ độ và polygon vườn là dữ liệu nhạy cảm** nhưng chưa mã hoá cột. Đã có: không ghi log, chỉ người có quyền mới xem. Nên làm tiếp: mã hoá ở mức ứng dụng, cùng cơ chế với SĐT (P1-11).
2. Bảng kê 02/TNDN mới đổi nhãn. Bố cục cột chưa đối chiếu với mẫu gốc của TT 20/2026.
3. Sổ hộ KD chưa khớp mẫu S1a-HKD của TT 152/2025.
