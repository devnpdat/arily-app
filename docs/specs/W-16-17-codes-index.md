# W-16/17 – Chống trùng mã tự sinh, index số dư công nợ

**W-16:** `src/Arily.Domain/Documents/DocumentNumberGenerator.cs` sinh ND/KH/PM/BH/HH + yyMMdd-NNNN theo ngày VN. Hai người tạo cùng lúc có thể ra trùng → DB chặn, người dùng nhận lỗi.
- Sửa để không trùng khi đồng thời: ưu tiên bộ đếm trong DB theo (TenantId, loại, ngày) cập nhật nguyên tử (bảng counter + UPDATE … RETURNING / khoá phân tán đã có trong repo), hoặc tối thiểu: bắt vi phạm unique index của mã tự sinh và thử lại sinh số mới (≤ 5 lần) trong AppService.
- Chỉ áp cho mã tự sinh; mã người dùng tự gõ bị trùng vẫn báo lỗi như cũ.
- Test: tạo song song ≥ 10 bản ghi cùng ngày cùng tenant → mã khác nhau, không lỗi (với SQLite test nếu không mô phỏng được đồng thời thật thì test logic thử lại bằng cách giả lập trùng).

**W-17:** API số dư công nợ theo nông dân (`FarmerDebtLedgerAppService`, commit 9962c24) — xem câu query, thêm index phù hợp trên `FarmerDebtLedgers` (ví dụ `(TenantId, FarmerId, <cột thứ tự ghi sổ>)`) trong `ArilyDbContextModelBuilderExtensions.cs`, sinh migration `dotnet ef migrations add AddDebtBalanceIndex` (project EntityFrameworkCore, startup DbMigrator hoặc theo cách repo đang làm). Không chạy `database update`.

**Được đụng:** DocumentNumberGenerator, các AppService gọi nó, model builder, Migrations, test. Nếu cần bảng counter thì cũng nằm trong migration này.
**Verify:** `dotnet build -v q && dotnet test --no-build -v q`.
