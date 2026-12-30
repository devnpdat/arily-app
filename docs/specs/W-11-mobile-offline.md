# W-11 – Mobile offline: thanh toán, công nợ, tạo nông dân

**Hiện trạng:** outbox offline (`mobile/lib/data/`, `mobile/lib/sync/`) chỉ có phiếu cân + tạm ứng; server `src/Arily.Application/Sync/SyncAppService.cs` `POST api/app/sync/push` nhận 2 loại đó (≤200 item, idempotent theo clientRequestId), `GET api/app/sync/pull` kéo dữ liệu tham chiếu. Thanh toán, xem công nợ, tạo nông dân đang gọi API trực tiếp → mất sóng là không làm được.

**Yêu cầu:**
1. **Thanh toán nông dân offline** (`FarmerPayment`, đã có ClientRequestId + unique index từ P0-05): thêm loại item `FarmerPayment` vào sync push phía server (gọi lại AppService hiện có, giữ quyền, khoá theo nông dân, cảnh báo tiền mặt ≥ 5 triệu như tạm ứng), và vào outbox phía app. Màn `mobile/lib/features/debt/payment_form_screen.dart` lưu vào outbox khi offline/luôn qua outbox giống tạm ứng.
2. **Tạo nông dân offline:** loại item `Farmer`; server cần ClientRequestId cho Farmer (thêm cột + unique index có lọc `(TenantId, ClientRequestId)` + migration) để gửi lặp không tạo trùng. Phiếu cân/tạm ứng/thanh toán tạo offline cho nông dân mới tạo offline: thứ tự push phải là Farmer trước; item tham chiếu nông dân bằng clientRequestId của nông dân khi chưa có Id server (server ánh xạ). Nếu thiết kế ánh xạ quá phức tạp thì: chặn tạo phiếu cho nông dân chưa đồng bộ, hiện "Nông dân chưa đồng bộ — cần mạng" (ghi rõ lựa chọn trong báo cáo).
3. **Xem công nợ offline:** pull thêm số dư công nợ theo nông dân (từ API số dư đã có, commit 9962c24) + N dòng sổ gần nhất (N=50) mỗi nông dân, lưu SQLite; tab Công nợ đọc từ local khi offline, hiện "Cập nhật lúc …". Số dư chỉ hiển thị, không tự cộng phía app.
4. Màn nào vẫn cần mạng (bán hàng, kho, báo cáo…) thì khi offline hiện banner "Cần mạng" thay vì lỗi kỹ thuật.

**Không đụng:** `mobile/lib/ui/login_screen.dart`, `mobile/lib/auth/`, `mobile/lib/main.dart` (đang có việc khác sửa). Tiền dùng decimal phía server, đồng chẵn phía app như phiếu tạm ứng.
**Test:** server — push FarmerPayment/Farmer lặp 2 lần ra 1 bản ghi, sai quyền bị chặn, thứ tự Farmer → phiếu; app — outbox thanh toán, công nợ offline đọc local, banner cần mạng.
**Verify:** `dotnet build -v q && dotnet test --no-build -v q && cd mobile && flutter analyze && flutter test`.
