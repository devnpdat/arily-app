VERDICT: CHANGES_REQUIRED

# W-18 Review: mobile Flutter + CI (nhánh feat/vn-market-phase0-1 so với main)

Phạm vi: `mobile/lib`, `mobile/test`, `.github/workflows/ci.yml` (merge-base `8d621b8`, HEAD `87ed8e1`). Không đọc `src/`, `docs/`.

## Findings

| # | Mức | File:dòng | Vấn đề | Kịch bản lỗi | Đề xuất sửa |
|---|---|---|---|---|---|
| 1 | HIGH | `mobile/lib/auth/auth_service.dart:96-141`, `:175-181`; `mobile/lib/state/app_state.dart:137-141` | Khi logout hoặc đăng nhập lại, outbox, cache tham chiếu và mốc `lastPullServerTime` đều được giữ nguyên. `login()` không kiểm tra tài khoản hay máy chủ có đổi không, rồi gọi `syncNow()` ngay. | (a) Máy dùng chung: A tạo tạm ứng tiền mặt khi offline rồi đăng xuất. B đăng nhập, bản ghi của A được push bằng token của B, nên tiền ghi nhận dưới tài khoản B. (b) Đổi "Địa chỉ máy chủ" ở mục Nâng cao: outbox của server cũ đẩy sang server mới (farmerId/purchaseOrderId lạ, bị Rejected hoặc ghi sai). Pull dùng `since` của server cũ nên thiếu dữ liệu, và danh sách nông dân/đơn cũ vẫn hiện. | Lưu `userName + baseUrl` đã đồng bộ. Khi login khác cặp này: nếu còn Pending thì chặn hoặc cảnh báo ("còn N phiếu chưa gửi của tài khoản X"). Nếu không còn Pending thì xoá cache tham chiếu và `sync_state`. Cần xác minh server có kiểm owner/tenant của payload không. |
| 2 | MEDIUM | `mobile/lib/auth/auth_service.dart:145-162`; `mobile/lib/main.dart:35`, `:58` | `refresh()` không gộp các lượt chạy cùng lúc (không có single-flight). SyncRunner và RestClient cùng gọi được nó. Nếu refresh bị 400/401 thì gọi `logout()`, xoá luôn access token. | Access token hết hạn khi một màn online đang tải và sync cũng đang chạy. Cả hai nhận 401 và gửi cùng một refresh_token. Nếu server xoay vòng refresh token (mặc định của OpenIddict), lượt thứ hai bị `invalid_grant` 400 và gọi `logout()`, xoá token mới mà lượt thứ nhất vừa lấy. Người dùng bị đẩy ra màn đăng nhập dù vẫn có mạng. Cần xác minh cấu hình rotation phía server. | Giữ một `Future<bool>? _refreshing` dùng chung trong AuthService. Hoặc trước khi logout, kiểm tra refresh token đang lưu đã khác token vừa gửi chưa. |
| 3 | MEDIUM | `mobile/lib/data/local_store.dart` (chỉ có `markSynced` / `markRejected`); `mobile/lib/features/farmers/farmers_screen.dart:78-83`, `:150`; `mobile/lib/state/app_state.dart:60-61` | Bản ghi Rejected được hiển thị, nhưng không có đường nào để sửa, gửi lại hay xoá. Code không có hàm đưa bản ghi về Pending hoặc xoá bản ghi outbox. | Nông dân tạo offline bị từ chối (vd trùng SĐT) giữ chip "Bị từ chối" vĩnh viễn. Bấm vào chỉ hiện "chưa đồng bộ". `isFarmerUnsynced` trả true mãi, nên ai làm theo hướng dẫn trên màn hình sẽ bị chặn. Phiếu cân hay tạm ứng bị từ chối cũng chỉ hiện lỗi, không xử lý tiếp được. | Thêm `deleteOutbox` / `resetToPending(id, newPayload)` vào LocalStore. Màn chi tiết bản ghi Rejected có nút "Sửa và gửi lại" hoặc "Bỏ". Câu báo cho nông dân bị Rejected nên khác câu cho nông dân Pending. |
| 4 | MEDIUM | `mobile/lib/api/rest_client.dart:69-96`; ví dụ `mobile/lib/features/sales/sales_tab.dart:399`, `mobile/lib/features/inventory/warehouses_screen.dart:135`, `mobile/lib/features/inventory/loss_adjustments_screen.dart:166-173` | POST tạo mới ở các màn online không có khoá idempotency. Khi timeout 30s, client báo "Máy chủ phản hồi chậm" nhưng server có thể đã ghi xong. `runAction` trả false nên nút Lưu bật lại. | Mạng 3G chậm: tạo đơn bán hoặc phiếu hao hụt, server ghi xong ở giây thứ 31. App báo lỗi, người dùng bấm Lưu lần nữa và có 2 đơn bán hoặc 2 phiếu hao hụt (sai tồn kho, sai công nợ khách). Cần xác minh server không tự chống trùng. | Màn có tiền hoặc tồn kho nên gửi kèm một `clientRequestId` sinh một lần cho mỗi form (server dedupe). Tối thiểu, khi timeout thì báo "Có thể đã lưu, tải lại danh sách để kiểm tra" và tự reload trước khi cho bấm lại. |
| 5 | LOW | `mobile/lib/state/app_state.dart:185`, `:320` | Lệnh tạo trong lúc đang sync gọi `syncNow()`, nhưng hàm này return ngay vì `syncing == true`. Nếu bản ghi được chèn sau khi vòng push đã đọc outbox rỗng (tức lúc đang pull), lượt sync đó vẫn báo OK và không hẹn chạy lại. | Bản ghi nằm Pending tới lần kích hoạt sau (tạo phiếu khác, đổi mạng, bấm nút đồng bộ, mở lại app). Ngoài ruộng có mạng ổn định, phiếu có thể không gửi lên hàng giờ. | Thêm cờ `_dirty`: nếu `syncNow` bị gọi lúc đang chạy thì đặt cờ, và trong `finally` thấy cờ thì chạy thêm một lượt. |
| 6 | LOW | `mobile/lib/auth/server_config.dart:8`, `:16-22` | Nếu build release không truyền `--dart-define=ARILY_API_BASE_URL` thì URL mặc định là localhost qua scheme http (giá trị `devDefault`). CI không có bước build release, nên không có gì chặn lỗi này. | Bản phát hành bị build thiếu define sẽ đăng nhập vào localhost và báo "Không kết nối được máy chủ" cho mọi người dùng. | Ở `kReleaseMode`, nếu thiếu define thì báo lỗi rõ ràng hoặc dùng URL prod. Ghi lệnh build vào README/CI. |
| 7 | LOW | `mobile/lib/auth/auth_service.dart:102`; `mobile/ios/Runner/Info.plist:29-33` | `login()` chấp nhận URL scheme `http` (không TLS), và iOS bật `NSAllowsLocalNetworking` cả ở bản release. | Bản release trên iOS có thể gửi mật khẩu và token dạng không mã hoá tới một IP trong mạng nội bộ (wifi kho) nếu người dùng nhập địa chỉ scheme http tới 192.168…. | Bản release chỉ nhận `https`. Đưa `NSAllowsLocalNetworking` vào cấu hình Debug. |
| 8 | LOW | `mobile/lib/data/local_db.dart:37-46` | Outbox SQLite lưu payload Farmer (họ tên, SĐT, địa chỉ) dạng thường, không mã hoá. | Máy bị root hoặc backup adb lấy được PII nông dân chưa đồng bộ. Phía server thì PII đã được mã hoá (W-06). | Cân nhắc dùng sqlcipher hoặc mã hoá payload Farmer bằng khoá trong Keystore. Ít nhất đặt `android:allowBackup="false"`. Cần trưởng nhóm quyết. |
| 9 | LOW | `mobile/lib/features/reports/expenses_screen.dart:47`, `:149`; `mobile/lib/features/reports/notifications_screen.dart:49` | Path API có `/` đầu, trái với quy ước của repo. Hiện vẫn chạy vì `RestClient.uri` bỏ `/` đầu. | Nếu sau này có code gọi `ApiContract.buildUri` trực tiếp với các path này thì sẽ mất đường dẫn con của baseUrl. | Bỏ `/` đầu cho thống nhất. |

## Đã kiểm, ổn

- **Trùng gửi:** `clientRequestId` sinh một lần (`models.dart:31`) và insert dùng `ConflictAlgorithm.ignore`. Nếu app bị kill sau khi server đã ghi, lần gửi lại nhận Duplicate rồi `markSynced`. Khi app bị kill, dữ liệu không mất vì outbox được ghi trước khi gửi.
- **Thứ tự Farmer trước item phụ thuộc:** app chặn tạo tạm ứng hoặc khoản trả cho nông dân chưa đồng bộ (`app_state.dart:199`, `:224`), có test ở `farmers_test.dart:79`. Push gửi theo `createdAt ASC`.
- **Push/pull không lặp vô hạn:** dừng khi `progress == 0` hoặc khi `nextSince` không tiến. Có backoff tối đa 10 phút. 401 chỉ refresh rồi gọi lại một lần.
- **Màn online-only khi mất mạng:** mọi exception được đổi thành `ApiException`, `AsyncLoader` hiện `NeedNetwork`. Màn công nợ hiện bản lưu trên máy. Không thấy đường crash.
- **Token:** lưu bằng `flutter_secure_storage`, có chuyển token cũ khỏi prefs. Code không gọi `print`/`log`.
- **Tiền:** `amount` là `int` VND, `formatVnd` làm tròn số nguyên, form nhập dùng `parseVndAmount` kèm câu báo riêng cho từng màn.
- **CI:** `permissions: contents: read`, không dùng secret, có cache pub/flutter và cache NuGet theo hash của csproj.

## Test nên thêm

1. Đăng xuất rồi đăng nhập user hoặc server khác khi outbox còn Pending: kiểm tra có chặn hoặc cảnh báo và có reset `sync_state` (finding 1).
2. Hai lần gọi `refresh()` song song, server xoay vòng refresh token: người dùng không bị logout (finding 2).
3. Push bản ghi type Farmer nhận Rejected: UI hiện "Bị từ chối" và có hành động sửa/xoá (finding 3).
4. `createTicket` trong lúc `syncNow` đang pull: sau khi sync xong, bản ghi được gửi luôn (finding 5).
5. POST bị timeout ở màn bán hàng: không tạo được đơn thứ hai khi bấm lại (finding 4).

## Câu hỏi mở

- **Finding 1:** server có tự kiểm owner/tenant của payload sync push không? Nếu có thì mức độ (a) giảm, nhưng (b) đổi server vẫn cần reset `sync_state`.
- **Finding 2:** OpenIddict phía server có bật xoay vòng refresh token (rolling refresh tokens) không? Nếu tắt thì finding này hạ xuống LOW.
- **Finding 4:** các API tạo đơn bán, phiếu hao hụt, kho có cơ chế chống trùng request phía server không?
- **Finding 8:** có mã hoá outbox chứa PII nông dân trên máy (sqlcipher / Keystore) không là quyết định sản phẩm, cần trưởng nhóm quyết.
