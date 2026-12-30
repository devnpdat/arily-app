# W-08/09 – Adapter SMS brandname và HĐĐT (tắt mặc định)

**W-08 SMS:** `src/Arily.Domain/Notifications/SmsBrandnameSender.cs` luôn không khả dụng. Viết adapter cho 1 nhà cung cấp SMS brandname phổ biến ở VN có API HTTP công khai tài liệu (gợi ý: eSMS.vn hoặc SpeedSMS — chọn 1, ghi URL tài liệu đã đọc trong code comment + báo cáo). Cấu hình theo tenant hoặc hệ thống (ApiKey/SecretKey mã hoá như ZNS token, brandname), `App:Sms:Provider` mặc định rỗng = không khả dụng như cũ. Tôn trọng giờ yên lặng đã có (P1-01b). Phân loại lỗi tạm thời/vĩnh viễn như `ZaloZnsSender.Classify`. Không gọi API thật trong test (HttpClient giả).
**W-09 HĐĐT:** `src/Arily.Domain/EInvoicing/` có `IEInvoiceProvider`, `FakeEInvoiceProvider`, `EInvoiceProviderResolver`. Viết adapter cho 1 nhà cung cấp (ưu tiên nhà cung cấp có tài liệu API công khai rõ nhất trong VNPT Invoice / Viettel S-Invoice / MISA meInvoice — ghi URL tài liệu đã đọc). Map đúng dữ liệu đơn bán (dòng hàng, VAT/KCT, MST khách, chiết khấu) sang payload, khoá idempotency `{đơn}-{lần}` đã có, phân loại lỗi. Chỉ bật khi `App:EInvoice:Provider` = tên adapter và đủ thông tin đăng nhập; không thì resolver giữ hành vi cũ.
Nếu không tìm/đọc được tài liệu chính thức thì DỪNG phần đó và báo, KHÔNG tự bịa endpoint.

**Không đụng:** ZaloZnsSender, TenantNotificationSetting (việc khác đang sửa) — cấu hình SMS để bảng/setting riêng hoặc ABP Setting.
**Verify:** `dotnet build -v q && dotnet test --no-build -v q`.
