# W-03/04/05 – Gọn hạ tầng, đóng gói Docker, bỏ mật khẩu mặc định

**Mục tiêu:** chạy API ở prod chỉ với Postgres + Redis + MinIO; có Dockerfile và compose prod; không còn mật khẩu thật/mặc định trong config prod.

**Được đụng:** `src/Arily.HttpApi.Host/ArilyHttpApiHostModule.cs`, `src/Arily.HttpApi.Host/appsettings*.json`, `src/Arily.DbMigrator/appsettings*.json`, `docker-compose.yml`, file mới `Dockerfile` (API + DbMigrator), `.dockerignore`, `docker-compose.prod.yml`, `.env.example`, `README.md`. Không đổi nghiệp vụ.

**W-03 – Hạ tầng:**
- Elasticsearch (`ElasticsearchSetupService`), Elastic APM (`AddAllElasticApm`) bật/tắt bằng config `App:Elasticsearch:Enabled`, `App:ElasticApm:Enabled`, MẶC ĐỊNH TẮT. Tắt thì API khởi động bình thường, không cố kết nối ES. Chỗ nào code ghi ES (audit, search) thì khi tắt phải bỏ qua an toàn — liệt kê trong báo cáo.
- Kafka: tìm mọi chỗ đăng ký/dùng; nếu không dùng thì bỏ khỏi cấu hình mặc định.
- `docker-compose.yml` (dev): Postgres, Redis, MinIO mặc định; ES, Kibana, Kafka, Kafka UI chuyển sang `profiles: [observability]` / `[kafka]`.
- Test: thêm test (hoặc kiểm bằng khởi động host) chứng minh tắt ES/APM thì module vẫn nạp.

**W-04 – Docker:**
- `Dockerfile` multi-stage (sdk → aspnet runtime, user không phải root) cho `Arily.HttpApi.Host`; target/Dockerfile riêng cho `Arily.DbMigrator`.
- `docker-compose.prod.yml`: api, migrator (chạy xong thoát), postgres, redis, minio; mọi mật khẩu/khoá lấy từ `.env` (có `.env.example`, không có giá trị thật). Healthcheck cho postgres/api.
- Build image bằng Kiri: `docker build` phải thành công. Chạy migrator vào một Postgres SẠCH (container mới, tên `arily-w04-pg`, cổng khác 5432, ví dụ 55432) và ghi số migration áp được + lỗi nếu có vào `docs/ops/migration-clean-db.md`. Xong xoá container đó.

**W-05 – Bí mật & config:**
- `appsettings.json` (base) không chứa mật khẩu: connection string, Redis, MinIO lấy từ biến môi trường (`ConnectionStrings__Default`…). `appsettings.Development.json` giữ giá trị local được.
- `App:SelfUrl`, `App:CorsOrigins`, `AuthServer:Authority` qua biến môi trường; ngoài Development mà thiếu thì log cảnh báo rõ (hoặc không khởi động nếu ABP bắt buộc).
- Mật khẩu admin seed: ngoài Development lấy từ biến môi trường `ARILY_ADMIN_PASSWORD`, thiếu thì không seed admin mặc định `1q2w3E*`.
- README: bỏ mật khẩu prod, ghi rõ giá trị dev chỉ dùng local; hướng dẫn chạy prod bằng compose + `.env`.

**Verify:** `dotnet build -v q && dotnet test --no-build -v q`; `docker build` thành công.
