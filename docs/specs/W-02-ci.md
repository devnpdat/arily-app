# W-02 – CI GitHub Actions

**Mục tiêu:** mỗi lần push/PR, GitHub chạy build + toàn bộ test .NET và flutter analyze + test. CI xanh trên GitHub mới tính xong.

**Được đụng:** chỉ thư mục `.github/` (file mới). Không sửa code, test, csproj. Nếu test chỉ fail trên Linux (đường dẫn, múi giờ, culture) thì báo lại, KHÔNG tự sửa code, KHÔNG skip test.

**Yêu cầu:**
- Workflow `.github/workflows/ci.yml`, trigger `push` (mọi nhánh) + `pull_request`.
- Job `dotnet` (ubuntu-latest): `actions/setup-dotnet` đúng SDK repo dùng (net9.0; máy dev là SDK 10 — chọn SDK build được `Arily.sln`), cache NuGet, `dotnet restore`, `dotnet build --no-restore -c Release`, `dotnet test --no-build -c Release` cho cả solution (test dùng SQLite, không cần Postgres). Biến `TZ`/culture nếu cần để giống local.
- Job `flutter` (ubuntu-latest, working-directory `mobile`): `subosito/flutter-action` kênh stable, phiên bản khớp `mobile/pubspec.yaml` (sdk ^3.12.1, local dùng Flutter 3.44.1), cache, `flutter pub get`, `flutter analyze`, `flutter test`. Không chạy integration_test.
- `concurrency` huỷ lượt cũ cùng nhánh. Không dùng secret nào.
- Kiểm cú pháp: `actionlint` nếu có, không thì kiểm YAML bằng python.

**Tiêu chí đạt:** file YAML hợp lệ; lệnh trong workflow chạy được ở local (build + test + flutter analyze/test xanh). Minh Khánh push và xem lượt chạy trên GitHub.
