# Arily – SaaS Quản Lý Thương Lái Nông Sản

Nền tảng SaaS giúp thương lái nông sản quản lý toàn bộ quy trình kinh doanh: thu mua, công nợ, kho, bán hàng, vận chuyển, nhân công. Hoạt động **offline-first**, kiến trúc **multi-tenant**.

---

## Yêu cầu môi trường

| Tool | Phiên bản |
|------|-----------|
| .NET SDK | 9.0+ |
| Node.js | 20.11+ |
| Docker | 24+ |
| dotnet-ef (CLI) | 9.x |

Cài dotnet-ef nếu chưa có:
```bash
dotnet tool install --global dotnet-ef
```

---

## Khởi động nhanh

### 1. Chạy infrastructure (Docker, chỉ dùng local)

```bash
docker compose up -d                                  # Postgres, Redis, MinIO
docker compose --profile observability up -d          # thêm Elasticsearch, Kibana, APM (tuỳ chọn)
docker compose --profile kafka up -d                  # thêm Zookeeper, Kafka, Kafka UI (tuỳ chọn)
```

> Các mật khẩu dưới đây là **giá trị mặc định chỉ dùng local** (`docker-compose.yml` dùng `${VAR:-mặc định}`, ghi đè được bằng biến môi trường). Không dùng cho môi trường thật; production xem mục [Chạy production bằng docker compose](#chạy-production-bằng-docker-compose).

| Service | URL / Port | Thông tin (chỉ local) |
|---------|-----------|-----------|
| PostgreSQL | `localhost:5432` | DB: `Arily`, User: `root`, Pass: `myPassword` |
| Redis | `localhost:6379` | — |
| Elasticsearch | `localhost:9200` | profile `observability` |
| Kibana | `localhost:5601` | UI cho Elasticsearch, profile `observability` |
| Kafka | `localhost:9092` | profile `kafka` |
| Kafka UI | `localhost:8080` | UI quản lý Kafka topics, profile `kafka` |
| MinIO | `localhost:9000` / `9001` | User: `arily_minio`, Pass: `arily_minio_secret` |

### 2. Chạy migration & seed data

```bash
DOTNET_ENVIRONMENT=Development dotnet run --project src/Arily.DbMigrator
```

> Log bình thường khi chạy lần đầu: EF Core sẽ báo lỗi `__EFMigrationsHistory` không tồn tại rồi tự tạo — không phải lỗi thật. Chờ đến dòng `Successfully completed all database migrations.`

### 3. Chạy API

```bash
dotnet run --project src/Arily.HttpApi.Host
```

API chạy tại: `https://localhost:44379`
Swagger UI: `https://localhost:44379/swagger`

Tài khoản mặc định (chỉ khi chạy Development): `admin` / `1q2w3E*`

---

## Chạy production bằng docker compose

1. Tạo file `.env` từ mẫu rồi điền giá trị thật. **Không commit `.env`** (đã có trong `.gitignore`/`.dockerignore`).

   ```bash
   cp .env.example .env
   ```

2. Các cấu hình bắt buộc. `docker-compose.prod.yml` dựng chúng từ `.env`; thiếu biến nào thì compose báo lỗi và dừng.

   | Cấu hình trong app | Lấy từ biến `.env` |
   |---|---|
   | `ConnectionStrings__Default` | `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB` |
   | `Redis__Configuration` | `REDIS_PASSWORD` |
   | `StringEncryption__DefaultPassPhrase` | `STRING_ENCRYPTION_PASSPHRASE` |
   | `ARILY_ADMIN_PASSWORD` (mật khẩu admin seed) | `ARILY_ADMIN_PASSWORD` |
   | `OpenIddict__Applications__Arily_Swagger__RootUrl`, `App__SelfUrl` | `APP_SELF_URL` |
   | `App__CorsOrigins` (nhiều origin cách nhau bằng dấu phẩy) | `APP_CORS_ORIGINS` |
   | `AuthServer__Authority` | `AUTH_AUTHORITY` |
   | `ARILY_PII_ENC_KEY`, `ARILY_PII_INDEX_KEY` (khoá PII, `openssl rand -base64 32`) | cùng tên |
   | `Arily__Pii__HmacKey` (khoá HMAC PII, `openssl rand -base64 32`, khác 2 khoá ENC/INDEX) | `ARILY_PII_HMAC_KEY` |
   | MinIO | `MINIO_ROOT_USER`, `MINIO_ROOT_PASSWORD` |

   - Thiếu `ARILY_ADMIN_PASSWORD` thì admin được tạo với mật khẩu ngẫu nhiên, không bao giờ là `1q2w3E*`.
   - Thiếu `RootUrl` của Swagger thì migrator bỏ qua client `Arily_Swagger`.
   - Khoá PII (kể cả `ARILY_PII_HMAC_KEY`) và `STRING_ENCRYPTION_PASSPHRASE` phải giữ cố định sau khi đã có dữ liệu.

3. Chạy migrator trước, rồi mới chạy api:

   ```bash
   docker compose -f docker-compose.prod.yml --env-file .env up -d --build postgres redis minio
   docker compose -f docker-compose.prod.yml --env-file .env run --rm migrator   # phải exit 0
   docker compose -f docker-compose.prod.yml --env-file .env up -d api
   ```

   - `api` phụ thuộc `migrator` (`service_completed_successfully`), nên `up -d api` sẽ chạy lại migrator một lần nữa. Migrator idempotent nên việc này không ảnh hưởng.
   - Postgres và Redis không publish cổng ra host. Chỉ `api` publish cổng `${API_PORT:-8080}`, cần đặt sau reverse proxy có HTTPS.

---

## Cấu trúc solution

```
aspnet-core/
├── docker-compose.yml               # Infrastructure: PG, Redis, ES, Kafka, MinIO
├── src/
│   ├── Arily.Domain.Shared          # Enums, constants, error codes
│   ├── Arily.Domain                 # Entities theo modules:
│   │   ├── Catalog/                 #   ProductCategory, Product, ProductGrade, UnitOfMeasure
│   │   ├── Crm/                     #   Farmer, FarmerGarden, Customer
│   │   ├── Collection/              #   CollectionSession, PurchaseOrder, WeighingTicket, PurchaseAdvance
│   │   ├── Inventory/               #   Warehouse, Lot, InventoryLot
│   │   ├── Finance/                 #   LossAdjustmentOrder, FarmerDebtLedger
│   │   └── Sales/                   #   SalesOrder, CustomerDebtLedger
│   ├── Arily.Application.Contracts  # DTOs, IAppService interfaces, Permissions
│   │   └── Crm/Farmers/             #   FarmerDto, CreateUpdateFarmerDto, IFarmerAppService
│   ├── Arily.Application            # App services, AutoMapper
│   │   └── Crm/                     #   FarmerAppService (CRUD + filter)
│   ├── Arily.EntityFrameworkCore    # DbContext, EF Fluent API, Migrations
│   ├── Arily.HttpApi                # Controllers (ABP convention-based)
│   ├── Arily.HttpApi.Host           # Entry point, middleware pipeline
│   └── Arily.DbMigrator             # Migration runner + data seeder
└── test/
    └── Arily.TestBase
```

---

## Migrations

```bash
# Tạo migration mới
dotnet ef migrations add <TênMigration> \
  --project src/Arily.EntityFrameworkCore \
  --startup-project src/Arily.HttpApi.Host

# Xem danh sách migrations
dotnet ef migrations list \
  --project src/Arily.EntityFrameworkCore \
  --startup-project src/Arily.HttpApi.Host
```

Migrations hiện có (đã apply):
- `20260323082423_Initial` — ABP system tables
- `20260323101934_AddMvpBusinessTables` — 19 business tables MVP

---

## Modules & Permissions

Permissions được định nghĩa trong `ArilyPermissions.cs`:

```
Arily.Farmers          → .Create / .Edit / .Delete
Arily.Customers        → .Create / .Edit / .Delete
Arily.CollectionSessions → .Create / .Edit / .Delete
Arily.PurchaseOrders   → .Create / .Edit / .Delete
Arily.SalesOrders      → .Create / .Edit / .Delete
```

---

## Authentication

Dùng **OpenIddict** (OAuth2 / JWT).

Tài khoản mặc định sau khi seed (chỉ Development):
- Admin: `admin` / `1q2w3E*`
- Ngoài Development: mật khẩu admin lấy từ `ARILY_ADMIN_PASSWORD`.

Swagger UI hỗ trợ đăng nhập OAuth2 trực tiếp.

---

## Tài liệu thiết kế

Xem thư mục `doc/`:

| File | Mô tả |
|------|-------|
| `00-progress-summary.md` | Tổng hợp tiến độ dự án |
| `01-database-schema-trader-saas.md` | Schema 85 bảng |
| `02-system-architecture-trader-saas.md` | Kiến trúc scale 1M user |
| `03-ui-ux-trader-app.md` | User flow mobile |
| `04-postgresql-ddl-core-tables.md` | DDL PostgreSQL |
| `05-erd-diagram-mermaid.md` | ERD Mermaid |
| `06-startup-roadmap-trader-saas.md` | Startup roadmap |
| `07-mvp-build-plan-90-days.md` | MVP 90-day plan |
| `08-full-system-modules-breakdown.md` | Module breakdown |

---

## Liên kết tham khảo

- [ABP Framework Docs](https://abp.io/docs/latest)
- [ABP DDD Architecture](https://abp.io/docs/latest/framework/architecture/domain-driven-design)
- [OpenIddict Config](https://documentation.openiddict.com)
