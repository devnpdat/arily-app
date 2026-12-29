# 00 – Quyết định nền tảng client cho app thương lái

Nguồn: `05-roadmap.md` (P1-08 chặn bởi quyết định client, P2-01 offline cần quyết định client); `03-farmer-value.md`.
Nhãn: **[code]** thấy trong repo, **[suy luận]**, **(cần kiểm chứng)**.
Spec này là tài liệu quyết định, không phải spec tính năng.

## 1. Bối cảnh và yêu cầu

Người dùng: thương lái và nhân viên cân, điện thoại Android tầm thấp, mạng chập chờn tại điểm thu mua.

| # | Yêu cầu | Nguồn |
|---|---|---|
| R1 | In phiếu cân qua máy in nhiệt Bluetooth (ESC/POS) | P1-08 |
| R2 | Đọc cân điện tử qua Bluetooth (nếu cân hỗ trợ) | roadmap, cần kiểm chứng |
| R3 | Offline: ghi phiếu khi mất mạng, đồng bộ sau (SQLite, idempotency `ClientRequestId`) | P2-01 [code: `WeighingTicket.ClientRequestId`, `FarmerPayment.ClientRequestId` đã có] |
| R4 | Chụp ảnh cân/phiếu, nén trước khi tải | P1-01 |
| R5 | Nhập bằng giọng nói (giảm gõ) | roadmap, ưu tiên thấp, cần kiểm chứng |
| R6 | Chạy mượt trên máy RAM thấp (giả định 2–3 GB, cần kiểm chứng với thiết bị thật của thương lái) | suy luận |
| R7 | Backend sẵn là ABP REST API | [code: `src/Arily.HttpApi*`] |
| R8 | Đội nhỏ, ưu tiên ra nhanh, một codebase | suy luận |

**KHÔNG THẤY** trong repo bất kỳ client nào (chỉ có backend `src/Arily.*`); đây là quyết định mới, không phải di cư.

## 2. So sánh

Đánh giá theo hiểu biết chung về nền tảng; các ô đánh dấu (*) cần thử nghiệm thật.

| Tiêu chí | PWA | Flutter | React Native | Android native (Kotlin) |
|---|---|---|---|---|
| R1 in BT ESC/POS | Yếu: Web Bluetooth chỉ BLE, nhiều máy in rẻ dùng Bluetooth Classic (SPP) nên không kết nối được (*) | Có plugin cho cả Classic/BLE, chất lượng tuỳ plugin (*) | Tương tự Flutter, tuỳ thư viện (*) | Tốt nhất: API Bluetooth Classic + BLE gốc |
| R2 cân BT | Như R1 | Plugin, tuỳ giao thức cân | Plugin | Tốt nhất |
| R3 offline + SQLite | IndexedDB, trình duyệt có thể dọn dữ liệu khi thiếu bộ nhớ (*); cần xin `persist()` | SQLite (drift/sqflite) ổn định | SQLite/WatermelonDB ổn định | Room, ổn định nhất |
| R4 ảnh | Camera qua trình duyệt, nén bằng canvas, chậm trên máy yếu (*) | Tốt | Tốt | Tốt nhất |
| R5 giọng nói | Web Speech API không ổn định trên Android WebView/Chrome tiếng Việt (*) | Plugin STT, tiếng Việt cần thử (*) | Tương tự | Tốt, dùng dịch vụ hệ thống |
| R6 máy yếu | Nhẹ khi cài, nhưng JS nặng trên máy RAM thấp (*) | Hiệu năng tốt, APK lớn hơn | Khá, cầu JS có chi phí | Tốt nhất |
| Phát hành | Không qua store, cập nhật tức thì, nhưng không dùng được tính năng thiết bị | Store/APK | Store/APK | Store/APK |
| Tái dùng cho iOS | Có | Có | Có | Không (viết lại) |
| Chi phí đội (R8) | Thấp nếu web dev | 1 codebase, cần học Dart | 1 codebase, đội JS/TS dùng ngay | Android-only, cao nếu cần iOS |
| Rủi ro chính | R1, R2, R3 không chắc | Plugin BT bên thứ ba; tuỳ chất lượng | Thư viện BT/native module dễ lỗi khi nâng bản | Chỉ Android |

## 3. Khuyến nghị

**Chọn Flutter** cho app thương lái (Android trước, iOS sau nếu cần).

Lý do:
1. R1–R3 là yêu cầu cốt lõi của nghiệp vụ cân/in/offline, PWA có rủi ro lớn nhất ở đúng các điểm này nên loại cho app chính.
2. Một codebase, hiệu năng ổn trên Android tầm thấp (render tự quản, không cầu JS), SQLite ổn định cho offline.
3. Truy cập Bluetooth Classic qua plugin; nếu plugin thiếu, viết `MethodChannel` mỏng sang Kotlin (rủi ro thấp, giới hạn trong module in/cân).
4. Android native bị loại vì chỉ một nền tảng và chi phí đội; vẫn là phương án dự phòng cho riêng module in/cân.
5. React Native ngang Flutter về chức năng; chọn Flutter vì không có cầu JS trên máy yếu và UI nhất quán. Nếu đội đã có sẵn TS/React thành thạo và không có người Dart, RN thành phương án thay thế hợp lệ: **đây là điểm chủ dự án cần chốt theo năng lực đội** (không tìm thấy thông tin về đội trong repo).

**PWA vẫn dùng** cho: trang nông dân `/f/{token}` (P1-02, SSR, không cần app), màn hình quản trị trên máy tính. Không dùng cho app cân/in.

## 4. Điều kiện kiểm chứng trước khi chốt (spike 3–5 ngày)

Trên 2–3 điện thoại Android tầm thấp thật + ít nhất 2 máy in nhiệt BT thương lái hay dùng + 1 cân điện tử nếu có:

1. Kết nối và in ESC/POS tiếng Việt có dấu (bảng mã/ảnh bitmap), in 58mm/80mm, kết nối lại sau khi tắt/mở máy in, in 100 phiếu liên tiếp.
2. Đọc số liệu cân qua BT (giao thức tuỳ hãng cân).
3. Chụp 20 ảnh, nén và tải khi mạng chập chờn; ghi nhận thời gian và RAM.
4. Offline: ghi 200 phiếu khi mất mạng, đồng bộ lại không trùng (kiểm `ClientRequestId` ở server).
5. Tiếng Việt STT: tỷ lệ nhận đúng số và đơn vị "hai trăm ký", "ba tạ" (nếu làm R5).
6. Kích thước APK, thời gian khởi động lạnh, RAM tối đa.

Tiêu chí đạt: in thành công ≥ 99% trên các máy thử; không mất phiếu offline; khởi động lạnh chấp nhận được trên máy mục tiêu (ngưỡng do chủ dự án đặt). Nếu plugin BT không đạt, dùng `MethodChannel` Kotlin trước khi đổi nền tảng.

## 5. Hệ quả cho các spec khác

- **P1-08** (in BT): làm sau spike; giao diện `IReceiptPrinter` trừu tượng để thay plugin.
- **P2-01** (offline): server đã hỗ trợ idempotency [code], cần thêm `since`-based pull và đồng bộ quy tắc (P1-06 §7.9); client dùng SQLite + hàng đợi gửi.
- **P1-01/P1-02**: không phụ thuộc client (tin gửi từ server, trang nông dân là web).
- **API:** giữ REST ABP, thêm sinh client từ OpenAPI (cần kiểm chứng công cụ sinh Dart); version API để app cũ chạy được (người dùng cập nhật chậm).
- **Cập nhật app:** cần cơ chế yêu cầu nâng phiên bản tối thiểu (`MinClientVersion` ở server).

## 6. Rủi ro

| Rủi ro | Giảm nhẹ |
|---|---|
| Plugin BT bên thứ ba bị bỏ rơi | Bọc sau giao diện, dự phòng `MethodChannel` Kotlin |
| Máy in dùng giao thức riêng | Danh mục máy in hỗ trợ, in bitmap làm phương án chung |
| Thương lái không cài app được (không quen) | Giữ web quản trị, in từ PC; hỗ trợ cài đặt |
| iOS cần sau này | Flutter/RN đều có đường đi; BT Classic bị hạn chế trên iOS (cần kiểm chứng), máy in BLE hoặc AirPrint |
| Đội chưa có Dart | Chốt theo năng lực đội, RN là phương án thay |

## 7. Quyết định cần chủ dự án

1. Xác nhận Flutter hay React Native theo năng lực đội.
2. Danh sách máy in/cân thực tế thương lái đang dùng (để spike).
3. Có làm iOS không (ảnh hưởng chọn máy in).
4. Ưu tiên giọng nói (R5) hay hoãn.
