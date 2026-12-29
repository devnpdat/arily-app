# PROGRESS – Theo dõi tiến độ lộ trình Arily

Nguồn hạng mục: `05-roadmap.md`. Cập nhật lần cuối: 30/12/2026.
Trạng thái: ☐ Chưa · ◐ Đang · ☑ Xong. Cột "Bằng chứng/MR" điền link MR, commit hoặc kết quả test khi chuyển ☑.

## Tổng quan tiến độ

| Giai đoạn | Thời gian | Tổng | ☐ Chưa | ◐ Đang | ☑ Xong |
|---|---|---|---|---|---|
| 0 – Nền tiền và cân | 29/12/2026 → 15/01/2027 | 8 | 1 | 0 | 7 |
| 1 – MVP thương lái + nông dân | 18/01 → 31/03/2027 | 12 | 2 | 0 | 10 |
| 2 – Offline và tuân thủ thuế | 01/04 → 30/06/2027 | 8 | 4 | 0 | 4 |
| 3 – Truy xuất, EUDR, hợp đồng | 01/07 → 31/12/2027 | 9 | 6 | 0 | 3 |
| **Tổng** | | **37** | **13** | **0** | **24** |

## Bảng hạng mục

| ID | Hạng mục | Giai đoạn | Ưu tiên | Trạng thái | Người làm | Bằng chứng/MR | Ghi chú |
|---|---|---|---|---|---|---|---|
| P0-01 | Sửa build `main` (CS0121 `RedisService.cs`) | 0 | Cao | ☑ Xong | Kiro | build 0 lỗi (29/12) | 5 lỗi ở dòng 41, 61, 86, 145, 153 (01 §5) |
| P0-02 | Bộ test nền: tiền, cân, vòng đời, cô lập tenant | 0 | Cao | ☑ Xong | Kiro | FoundationTests (tenant, làm tròn, tạo-xoá phiếu cân) + MoneyGuardTests; test 16/16 + 53/53 (29/12) | |
| P0-03 | Sổ công nợ tự ghi từ phiếu cân/tạm ứng/thanh toán/hao hụt | 0 | Cao | ☑ Xong | Kiro | Ghi sổ + đảo khi xoá + unique index + khoá theo nông dân (P0-05) + thanh toán (P0-04); test 7/7 + 47/47 (29/12). Migration chưa chạy Postgres | Hao hụt ghi sổ ngay khi tạo (chưa có bước duyệt) |
| P0-04 | Bản ghi thanh toán + enum `PaymentMethod` | 0 | Cao | ☑ Xong | Kiro | Enum PaymentMethod + migration chuyển dữ liệu; `FarmerPayment` + API + quyền; test 46/46 (29/12) |
| P0-05 | Idempotency key + unique index `(TenantId, ClientRequestId)` | 0 | Cao | ☑ Xong | Kiro | ClientRequestId cho phiếu cân/tạm ứng/thanh toán + unique index; khoá Redis theo nông dân giữ tới sau commit; test 7/7 + 47/47 (29/12). Chưa chạy thật với Redis/Postgres | |
| P0-06 | Làm tròn VND | 0 | Cao | ☑ Xong | Kiro | `VndMoney.Round` (AwayFromZero) ở PurchaseOrderDetail, PurchaseAdvance, LossAdjustment, SalesOrder, CustomerDebtLedger, sổ nợ; chặn số âm (29/12) | PurchaseOrder.Advance/Loss/NetPayable chưa có logic tính → làm tròn khi thêm |
| P0-07 | Chặn Net âm (Tare ≤ Gross) | 0 | Cao | ☑ Xong | Kiro | `WeighingTicket.SetWeights` (setter private) + `[Range]` DTO; test (29/12) | |
| P0-08 | Luật sư/kế toán xác nhận mục [CKC] ưu tiên (04 §8) | 0 | Cao | ☐ Chưa | | | Việc phi code |
| P1-01 | Phiếu cân điện tử gửi Zalo/SMS + ảnh cân + hàng đợi/log | 1 | Cao | ☑ Xong | Kiro | commit d6424a8 + 2a9679e (migration AddNotificationOutbox); em tự chạy test 106/106 + 152/152 (30/12) | Hàng đợi outbox (khoá theo idempotency, lùi thời gian khi lỗi) → Zalo ZNS → hết lượt thì chuyển sang in phiếu. Phiếu chưa chốt giá ghi "Chưa chốt giá", không gửi "0đ". Phiếu kẹt ở trạng thái Sending vẫn tính lượt thử, không gửi lại mãi. Đồng hồ hệ thống chạy UTC, ngày tính theo giờ VN. SĐT chỉ lưu dạng HMAC (cần đặt khoá Arily:Pii:HmacKey ở môi trường thật). Còn: ảnh cân, gửi SMS thật, giờ yên lặng, đối chiếu mã lỗi Zalo với tài liệu chính thức |
| P1-02 | Link công nợ nông dân tự xem | 1 | Cao | ☑ Xong | Kiro | commit ea71c15 + a40e3af (migration AddFarmerAccessLinks); em tự chạy test 90/90 + 126/126 (30/12) | Link bí mật 43 ký tự, DB chỉ lưu SHA-256; mỗi lần mở kiểm lại consent và ghi log truy cập; rút consent DebtView thì thu hồi mọi link. Ghi rõ ai nợ ai ("Thương lái còn nợ bác …"). Giới hạn 120 lượt/phút/IP (mạng di động VN dùng CGNAT, nhiều bác chung 1 IP). Phân trang theo keyset. Còn: OTP, gửi link qua P1-01 |
| P1-03 | Giải thích khấu trừ + "Tôi thấy sai" (khiếu nại) | 1 | Cao | ☑ Xong | Kiro | phía thương lái (trước 30/12) + commit 54ee5f9 phía nông dân (P1-03b); em tự chạy test 106/106 + 177/177 (30/12) | Nông dân mở link công nợ → xem phiếu cân, khoản trừ giải thích bằng lời thường, bấm "Tôi đã xem phiếu" hoặc "Tôi thấy sai" (chọn lý do nhanh, ghi chú ≤500 ký tự). Phiếu/khiếu nại của người khác trả 404 giống token sai. Tối đa 5 khiếu nại/ngày (giờ VN), gửi lặp không tính. Không hiện ghi chú nội bộ. "Chưa đồng ý" thì mở lại (≤7 ngày, 1 lần). Không cần migration. Đã thêm (P1-03c, commit 6a381cc + a9495a1): báo kết quả khiếu nại qua Zalo, không có consent thì in phiếu. Đã vá bảo mật trang nông dân (P1-03d, 3411a0d): không ghi token vào audit log, giới hạn 30 lần gửi/10 phút mỗi link, header bảo mật, ẩn ghi chú thương lái, thiếu khoá HMAC thì app không chạy. Còn: liên kết sổ nợ→phiếu đang dựa quy ước ReferenceNo "WT-{id}" |
| P1-04 | VietQR + biên nhận (bản nhẹ) | 1 | Cao | ☑ Xong | Kiro | commit 55268be + dc2eae6 (migration AddFarmerPaymentIntents); em tự chạy test 90/90 + 113/113 (30/12) | Không giữ/chi hộ tiền: chỉ sinh mã VietQR (EMVCo, đã khớp vector mẫu), thương lái xác nhận đã chuyển thì mới ghi sổ. Không lưu chuỗi QR, dựng lại khi xem. Còn: test nhánh tranh chấp tạo trùng, mã lỗi riêng khi đổi tài khoản ngân hàng |
| P1-05 | Bảng giá niêm yết theo ngày/phiên | 1 | Trung bình | ☑ Xong | Kiro | commit 4df4c7c + migration AddPriceBoard; em tự chạy test 106/106 + 165/165 (30/12) | Giá chỉ thêm, không sửa đè: sửa giá tạo phiên bản mới, xem được lịch sử sửa (minh bạch với nông dân). Đổi giá >50% so với bản trước, hoặc so với ngày gần nhất nếu là bản đầu ngày, phải xác nhận (chống gõ nhầm 250.000 thay 25.000). Đơn mua thấp hơn giá niêm yết >5% thì chỉ gắn cờ BelowPostedPrice, không chặn. Ngày theo giờ VN. Đã thêm (P1-05b, commit 21c3ade + e81ac79): bản giá đầu tiên trong ngày báo qua Zalo cho nông dân đã đồng ý và có bán sản phẩm đó trong 90 ngày, tối đa 500 người mỗi lần, mặc định TẮT theo tenant. Còn: so theo hạng hàng, cờ ở danh sách đơn |
| P1-06 | Trừ tạp chất/độ ẩm | 1 | Cao | ☑ Xong | | | Spec: docs/specs/P1-06-impurity-moisture.md |
| P1-07 | Đơn vị tạ/tấn | 1 | Trung bình | ☑ Xong | Kiro | 30/12/2026 | Nếu thiếu thời gian, dời sang P2 |
| P1-08 | In phiếu cân Bluetooth | 1 | Cao | ☐ Chưa | | | Client = Flutter (anh chốt 29/12); spike 3–5 ngày trước. Xem docs/specs/00-client-platform-decision.md |
| P1-09 | Consent dữ liệu cá nhân + che PII | 1 | Cao | ☑ Xong | Kiro | commit 1dde82d; migration AddConsentRecords; em tự chạy test 58/58 + 98/98 (30/12) | Bản ghi đồng ý chỉ thêm (append-only), giấy/miệng bắt buộc có bằng chứng, che SĐT 090****123 trừ quyền Pii.ViewFullPhone. Vòng sau (P1-09b): mã hoá cột, ẩn danh hoá, che SĐT ở CustomerDto |
| P1-10 | Entity `Scale` + số hiệu/kiểm định trên phiếu cân | 1 | Trung bình | ☑ Xong | Kiro | 30/12/2026 | Luật Đo lường (cần kiểm chứng) |
| P1-11 | Mã hoá trường nhạy cảm + TTL cache Redis | 1 | Cao | ☐ Chưa | | | |
| P1-12 | Vòng đời đơn mua, chặn xoá chứng từ đã chốt | 1 | Trung bình | ☑ Xong | | | |
| P2-01 | Offline sync mobile | 2 | Cao | ☐ Chưa | | | Cần P0-05. Client = Flutter (anh chốt 29/12) |
| P2-02 | Bảng kê mua hàng nông sản (01/TNDN) | 2 | Cao | ☐ Chưa | | | Cần P0-08, P1-09, P1-11 |
| P2-03 | Sổ doanh thu/chi phí hộ KD + cảnh báo ngưỡng | 2 | Cao | ☐ Chưa | | | Ngưỡng cần đối chiếu văn bản gốc |
| P2-04 | Tích hợp HĐĐT (`IEInvoiceProvider`) | 2 | Trung bình | ☑ Xong | Kiro | commit 0759bab + 4823d60 (migration AddEInvoices); em tự chạy test 228/228 + 294/294 (30/12) | Bản khung: interface + provider giả, CHƯA nối VNPT/Viettel/MISA. Mỗi đơn chỉ 1 hoá đơn còn hiệu lực (unique có lọc), khoá idempotency `{đơn}-{lần}` gửi sang nhà cung cấp để thử lại không phát hành trùng. Đơn đã có hoá đơn thì không huỷ được. Thử lại khi tổng đơn đã đổi thì ghi lỗi ORDER_CHANGED, không phát hành sai số tiền. Còn: worker thử lại chạy nền, thông tin người bán theo tenant, kiểm rollback trên Postgres thật |
| P2-05 | `SalesOrderDetail`, server tính tổng/thuế, MST khách | 2 | Trung bình | ☑ Xong | Kiro | e20b65f, 14d5bbf | Chiết khấu phân bổ trước thuế, VAT null = KCT, chặn nợ âm, kiểm tham chiếu khách/hàng/lô; test 228/228 + 267/267 |
| P2-06 | Nối thu mua → kho/lô, `Lot.GardenId` | 2 | Trung bình | ☑ Xong | Kiro | commit 62ec77a + 273e819 (migration AddLotSourceAndGarden); em tự chạy test 154/154 + 241/241 (30/12) | Đơn mua hoàn tất tự tạo lô `LOT-{số đơn}`, trùng mã lô tay thì thêm -2, -3…; số kg = tổng kg tính tiền; mỗi đơn chỉ 1 lô (unique theo SourcePurchaseOrderId). Lô ghi vườn gốc, vườn phải đúng của nông dân. Xuất kho có khoá, không cho tồn âm. Còn: đơn bán chưa trừ kho, lô vào kho active sớm nhất, huỷ sau Hoàn tất không áp dụng |
| P2-06b | Đơn bán giao hàng thì trừ tồn lô | 2 | Trung bình | ☑ Xong | Kiro | commit c91d56c + bf1e843 (migration AddSalesOrderStockIssuedAt); em tự chạy test 228/228 + 316/316 (30/12) | Ngoài roadmap, nối tiếp P2-06. Giao đơn: khoá đơn, khoá mọi lô theo thứ tự, kiểm đủ tồn tất cả lô rồi mới trừ (không trừ dở dang), không cho tồn âm. Đơn đã giao thì không sửa/xoá. Còn: dòng không gắn lô thì không trừ kho, chưa test hai lần giao song song |
| P2-07 | Thu toạ độ/polygon vườn sơ bộ | 2 | Trung bình | ☑ Xong | Kiro | bf5c110, 0731876 | Polygon GeoJSON, server tính diện tích, chặn tự cắt; danh sách + CSV vườn thiếu toạ độ; test 191/191 + 251/251. Có điều kiện: khách xuất khẩu; hạn EUDR DN nhỏ 30/06/2027 |
| P2-08 | Export và ẩn danh hoá dữ liệu chủ thể | 2 | Trung bình | ☐ Chưa | | | |
| P3-01 | Truy xuất QR tới hộ/vườn (không lộ PII) | 3 | Trung bình | ☑ Xong | Kiro | commit 12a8168 + cfce1f4 (migration AddLotTraceLinks); em tự chạy test 228/228 + 280/280 (30/12) | Link `/t/{token}` công khai: chỉ hiện sản phẩm, ngày, vùng (mã tỉnh/huyện), diện tích vườn (đo hay khai báo), tên thương lái; không có tên/SĐT nông dân. Thông tin vườn chỉ hiện khi nông dân đồng ý. Mỗi lô 1 link còn hiệu lực (unique ở DB + khoá). Còn: cấu hình `App:LotTraceUrl` mỗi môi trường, rate limit đang chung với /f/, tạo trùng đồng thời trả 500 thay vì lỗi nghiệp vụ, tên tỉnh/huyện |
| P3-02 | Mã số vùng trồng + chứng nhận VietGAP/GlobalGAP | 3 | Trung bình | ☑ Xong | Kiro | commit 04b2aaf + 9423b64 (migration AddGrowingAreaAndCertifications); em tự chạy test 228/228 + 311/311 (30/12) | Vườn có mã vùng trồng; chứng nhận VietGAP/GlobalGAP/Hữu cơ có số, ngày cấp, hạn, danh sách sắp hết hạn. Lô ghi mã vùng trồng, mã cơ sở đóng gói, ngày thu hoạch, thị trường đích; lô thiếu mã khi xuất TQ hoặc chứng nhận hết hạn thì hiện cảnh báo (không chặn). Còn: sửa nguồn gốc lô đang dùng quyền Lots.Create |
| P3-03 | Polygon đầy đủ + báo cáo thẩm định EUDR | 3 | Cao | ☐ Chưa | | | Cà phê, cao su |
| P3-04 | Hợp đồng bao tiêu (nhẹ: xác nhận giá hẹn) | 3 | Thấp | ☐ Chưa | | | Bản đầy đủ chờ P3-09 |
| P3-05 | Nhật ký canh tác ảnh + giọng nói | 3 | Thấp | ☐ Chưa | | | |
| P3-06 | Lịch thu hoạch/dự báo sản lượng | 3 | Thấp | ☐ Chưa | | | Cần đủ nông dân dùng P1-02 |
| P3-07 | Xuất sổ giao dịch có chữ ký cho tín dụng | 3 | Thấp | ☐ Chưa | | | Chờ P3-09, không tự chấm điểm |
| P3-08 | Kết quả kiểm Cd/vàng O gắn `Lot` | 3 | Trung bình | ☑ Xong | Kiro | commit c2a23e3 + 3da5941 (migration AddLotLabTests); em tự chạy test 228/228 + 326/326 (30/12) | Phiếu kiểm nghiệm theo lô (cadimi, vàng O, dư lượng thuốc BVTV): có giá trị đo và ngưỡng thì tự tính Đạt/Không đạt. Lô xuất TQ thiếu kết quả cadimi/vàng O, hoặc có chỉ tiêu không đạt, thì hiện cảnh báo. Còn: cảnh báo thiếu kết quả đang áp cho mọi sản phẩm xuất TQ, chưa riêng sầu riêng |
| P3-09 | Tư vấn pháp lý: HĐ điện tử, dữ liệu tín dụng, chuyển dữ liệu | 3 | Cao | ☐ Chưa | | | Việc phi code; nên làm sớm hơn nếu quyết định làm P3-04/P3-07 |

## Nhật ký

| Ngày | Nội dung |
|---|---|
| 29/12/2026 | Hoàn thành đánh giá (01–05). Bắt đầu P0-01 "Sửa build main" (Kiro). |
| 29/12/2026 | P0-01 xong. P0-03/06/07 vòng 1 xong (chưa commit); vòng 2: async query, số dư theo thứ tự ghi sổ, unique index, bút toán đảo, Redis giả cho test EF. Scout đang viết spec P1. |
| 29/12/2026 | Sổ nợ vòng 3: khoá chống trùng theo id chứng từ (trước dùng số phiếu client gõ → mất dòng). Em tự chạy test: 7/7 + 30/30 xanh. Bắt đầu P0-04 thanh toán + enum PaymentMethod. |
| 29/12/2026 | P0-04 xong (thanh toán nông dân, enum, API + quyền). Em tự chạy test 7/7 + 39/39. Bắt đầu P0-05 chống gửi trùng + khoá ghi sổ. |
| 29/12/2026 | P0-05 xong sau 2 vòng (vòng 2: khoá nhả sau commit, kiểm tra trùng sau khi khoá). Em tự chạy test 7/7 + 47/47. |
| 29/12/2026 | P0-02/06/07 xong: làm tròn VND mọi chỗ lưu tiền, chặn số âm, test cô lập tenant. Em tự chạy test 16/16 + 53/53. Giai đoạn 0 còn P0-08 (phi code). Scout đã ghi 5/7 spec P1. |
| 29/12/2026 | Đủ 7 spec P1 trong docs/specs/ (P1-01/02/03/04/06/09 + 00-client-platform-decision). Bắt đầu code P1-06 (Kiro): Formula, trừ tạp trước rồi ẩm, quy tắc theo sản phẩm. |
| 29/12/2026 | P1-06 xong sau 2 vòng (vòng 2: sửa cân lại thì tính lại khoản trừ theo % và chuẩn ẩm đã lưu). Em tự chạy test 34/34 + 59/59. Bắt đầu P1-12 vòng đời đơn mua (Kiro). |
| 29/12/2026 | Anh chốt: gửi tin Zalo ZNS trước; client Flutter; KHÔNG lưu CCCD, định danh nông dân bằng số điện thoại; cho tạo nhánh + commit (nhánh feat/vn-market-phase0-1). |
| 29/12/2026 | P1-12 xong sau 2 vòng (vòng 2: tạm ứng phải cùng nông dân với đơn, chỉ khoá 1 nông dân). Em tự chạy test 50/50 + 70/70. Commit nhánh feat/vn-market-phase0-1 (chưa push). Tiếp: P1-03. |
| 29/12/2026 | P1-03a (phía thương lái) xong sau 2 vòng (vòng 2: mở lại rồi xử lý lại thì đảo dòng điều chỉnh cũ; worker quá hạn dùng IClock; seed lý do khấu trừ mặc định). Em tự chạy test 50/50 + 88/88. Tiếp: P1-09 → P1-02. |
| 30/12/2026 | P1-09 xong sau 2 vòng (vòng 2: xoá cache cả sau commit, unique index có lọc cho chính sách hiện hành, giấy/miệng bắt buộc bằng chứng). Em tự chạy test 58/58 + 98/98. Commit 1dde82d. |
| 30/12/2026 | Anh giao toàn quyền quyết định tới 06:00 31/12. P1-04 VietQR xong (9 finding sửa trong 1 vòng). Gộp vào nhánh, sinh migration, em tự chạy test 90/90 + 113/113. Đang chạy song song P1-02 (link công nợ, chưa OTP) và P1-01 (hàng đợi gửi Zalo ZNS + in phiếu dự phòng). |
| 30/12/2026 | P1-02 xong sau 3 vòng (vòng 2–3: hai người mở link cùng lúc không còn lỗi 500, ghi rõ ai nợ ai, rate limit 120/phút vì CGNAT, phân trang keyset). Gộp vào nhánh, sinh migration, áp lên Postgres local (Kiri), em tự chạy test 90/90 + 126/126. Bắt đầu P1-03b (nông dân khiếu nại/xem phiếu trên link) và review P1-01 vòng 1 (8 finding). |
| 30/12/2026 | P1-01 xong sau 2 vòng (vòng 2 làm trong phiên mới vì phiên cũ quá dài: phiếu kẹt vẫn tính lượt thử, "Chưa chốt giá", đồng hồ UTC, ưu tiên xử lý host, test hai worker cùng nhận một phiếu). Gộp vào nhánh, sửa xung đột tay, migration áp lên Postgres local, em tự chạy test 106/106 + 152/152. Bắt đầu P1-05 bảng giá niêm yết. |
| 30/12/2026 | P1-05 xong sau 2 vòng (vòng 2: so đổi giá >50% với ngày trước khi là bản đầu ngày, kiểm quyền thêm ở AppService). Gộp, migration AddPriceBoard áp lên Postgres local, test 106/106 + 165/165. Bắt đầu P1-02b (gửi link công nợ qua hàng đợi Zalo) và P1-10 (cân + kiểm định). |
| 30/12/2026 | P1-03b (nông dân xem phiếu + khiếu nại trên link) đạt ngay vòng 1, gộp, test 106/106 + 177/177. P1-03 chuyển Xong. |
| 30/12/2026 | P1-10 (danh mục cân, hạn kiểm định, chặn quá tải; cân hết hạn chỉ cảnh báo, không chặn) đạt vòng 1. Gộp, migration AddScales áp lên Postgres local (UX_Scales_Tenant_Code lọc IsDeleted), test 124/124 + 189/189. Bắt đầu P1-07 đơn vị tạ/tấn. |
| 30/12/2026 | P1-02b (gửi link công nợ qua hàng đợi Zalo: cần consent DebtView + kênh, idempotent theo link, xoá token khỏi payload sau khi gửi/huỷ/chuyển kênh, chặn gửi lại thủ công) đạt vòng 1. Gộp, migration AddDebtLinkTemplate, test 124/124 + 199/199. Review bảo mật trang nông dân xong (1 HIGH: token lọt audit log; 2 MEDIUM) → giao P1-03d vá. |
| 30/12/2026 | P1-07 (nhập kg/yến/tạ/tấn, quy đổi chính xác, quá 3 số lẻ kg thì báo lỗi chứ không làm tròn ngầm, hiển thị "12,5 tạ (1.250 kg)") đạt vòng 1. Gộp, migration AddWeighingInputUnit, test 145/145 + 206/206. Đang chạy: P1-03d vá bảo mật trang nông dân, P1-05b báo giá qua Zalo. |
| 30/12/2026 | P1-03c (báo kết quả khiếu nại) và P1-05b (báo giá Zalo; vòng 2: không in phiếu cho báo giá, chặn gửi lại tay, test giới hạn 500 và lỗi handler) gộp kèm 2 migration, test 145/145 + 222/222. P1-03d (vá bảo mật trang nông dân) đạt vòng 1, gộp, test 145/145 + 233/233. |
| 30/12/2026 | P2-06 (thu mua → lô, vườn gốc; vòng 2: mã lô trùng thì thêm hậu tố) gộp, migration AddLotSourceAndGarden áp lên Postgres local, đã kiểm index, test 154/154 + 241/241. Đang chạy: P2-05 (dòng đơn bán, server tính tổng/VAT, MST khách) và P2-07 (ranh giới vườn + danh sách vườn thiếu toạ độ). |
| 30/12/2026 | P2-07 (ranh giới vườn; vòng 2: không mất ranh giới khi sửa, chặn đa giác tự cắt, xuất CSV) và P2-05 (dòng đơn bán; vòng 2: chiết khấu trước thuế, KCT, chặn nợ âm, kiểm tham chiếu) gộp kèm migration AddGardenBoundary, AddSalesOrderDetailsAndCustomerTax, test 228/228 + 267/267. Đang chạy: P3-01 (QR truy xuất lô, không lộ PII) và P2-04 (khung HĐĐT, provider giả). |
| 30/12/2026 | P3-01 (QR truy xuất lô; vòng 2: 1 link còn hiệu lực mỗi lô, diện tích đo/khai báo), P2-04 (khung HĐĐT; vòng 2: khoá idempotency theo lần phát hành, chặn huỷ đơn đã có hoá đơn), P3-02 (mã vùng trồng, chứng nhận vườn), trừ tồn lô khi giao đơn bán (P2-06b) và P3-08 (kiểm nghiệm cadimi/vàng O theo lô) gộp kèm 5 migration đã áp lên Postgres local. Em tự chạy test 228/228 + 326/326. Đang chạy: P2-03 (sổ doanh thu/chi phí hộ KD) và đợt vá lỗi còn mở. |
