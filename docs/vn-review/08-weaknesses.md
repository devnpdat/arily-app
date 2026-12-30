# 08 – Điểm yếu hiện tại của Arily (đánh giá 31/12/2026)

Đánh giá trên nhánh `feat/vn-market-phase0-1` (commit `b1e841e`), sau khi 38 hạng mục roadmap (05) đã xong.
Kế hoạch sửa: mục "Giai đoạn W" trong `PROGRESS.md`. Người làm code: nhân viên Kiro; Minh Khánh điều phối, review, gộp.

Mức độ: **Cao** = chặn đưa vào dùng thật · **TB** = cần trước khi có khách · **Thấp** = nợ kỹ thuật/không chặn.

## 1. Code và hạ tầng

| ID | Điểm yếu | Mức | Bằng chứng |
|---|---|---|---|
| W-01 | 125 commit chỉ ở máy local, nhánh chưa push; `docs/planning/` chưa commit | Cao | `git ls-remote --heads origin` chỉ có `main` |
| W-02 | Không có CI, mọi kết quả test là tự chạy ở local | Cao | không có `.github/workflows/` |
| W-03 | Hạ tầng nặng: Kafka, ES, Kibana, Elastic APM bật mặc định; không có code dùng Kafka | TB | `docker-compose.yml`; `src/Arily.HttpApi.Host/ArilyHttpApiHostModule.cs:79-80` (`ElasticsearchSetupService`, `AddAllElasticApm`) |
| W-04 | Không có Dockerfile / compose prod, chưa chạy migration (81 file) trên DB sạch | Cao | không có `Dockerfile*`; `src/Arily.EntityFrameworkCore/Migrations/` |
| W-05 | Mật khẩu mặc định trong config và README; CORS/SelfUrl là giá trị mẫu | Cao | `src/Arily.HttpApi.Host/appsettings.json:3-4,11`; `src/Arily.DbMigrator/appsettings.json:3`; `README.md:35,41,60,131`; `docker-compose.yml:10,150` |
| W-06 | Không có quy trình cất giữ/xoay vòng khoá PII; mất khoá là mất SĐT/địa chỉ đã mã hoá | Cao | khoá `ARILY_PII_ENC_KEY`, `ARILY_PII_INDEX_KEY` (P1-11); không có `docs/ops/` |

## 2. Tích hợp bên ngoài

| ID | Điểm yếu | Mức | Bằng chứng |
|---|---|---|---|
| W-07 | Zalo ZNS: access token dán tay theo tenant, không có luồng OAuth/refresh token → hết hạn là gửi lỗi | Cao | `src/Arily.Application/Notifications/NotificationAppService.cs:150`; `ZaloZnsSender.cs:80` |
| W-08 | SMS brandname luôn "không khả dụng" | TB | `src/Arily.Domain/Notifications/SmsBrandnameSender.cs:15-18` |
| W-09 | HĐĐT chỉ có provider giả | TB | `src/Arily.Domain/EInvoicing/FakeEInvoiceProvider.cs:16`; `IEInvoiceProvider.cs:8` |
| W-10 | In Bluetooth: iOS chỉ BLE, chưa hỗ trợ máy in Classic (phổ biến, rẻ) | TB | ghi chú P2-01 trong `PROGRESS.md` |

## 3. App mobile

| ID | Điểm yếu | Mức | Bằng chứng |
|---|---|---|---|
| W-11 | Offline chỉ có phiếu cân + tạm ứng; thanh toán, công nợ, nông dân cần mạng | Cao | `mobile/lib/sync/`, `mobile/lib/data/local_db.dart` (outbox chỉ 2 loại) |
| W-12 | Đăng nhập bắt người dùng tự gõ URL server | Cao | `mobile/lib/ui/login_screen.dart:23`; `mobile/lib/main.dart:27` |
| W-13 | Integration test trên iPhone chưa chạy được ca nào sau thay đổi 30/12 (máy khoá); chưa test Android máy cũ, Safari iPhone | TB | `/tmp/arily_xct.log` (30/12) |
| W-14 | Chưa phát hành: `1.0.0+1`, chưa TestFlight/Play | TB | `mobile/pubspec.yaml:4` |

## 4. SaaS và nợ kỹ thuật

| ID | Điểm yếu | Mức | Bằng chứng |
|---|---|---|---|
| W-15 | Không có tự đăng ký tenant, không có gói cước | TB | không có code signup/edition; chỉ `src/Arily.HttpApi/Controllers/Settings/FeatureController.cs` |
| W-16 | Mã tự sinh có thể trùng khi hai người tạo cùng giây (DB chặn, người dùng nhận lỗi) | Thấp | commit `3965f4f` |
| W-17 | API số dư công nợ chưa có index trên bảng sổ nợ | Thấp | commit `9962c24` |
| W-18 | Một nhánh khổng lồ chưa merge `main`, chưa có review độc lập | TB | `git log origin/main..HEAD` = 125 commit |

## 5. Sản phẩm, thị trường, pháp lý (không sửa bằng code)

| ID | Điểm yếu | Mức | Bằng chứng |
|---|---|---|---|
| W-19 | Chưa có người dùng thật, định vị/beachhead/KPI là [Giả thuyết]; chưa kiểm rủi ro "thương lái không muốn minh bạch" | Cao | `05-roadmap.md` §1 |
| W-20 | Làm rộng (EUDR, cadimi, nhật ký, tín dụng) khi luồng chính chưa chạy hiện trường → đóng băng tính năng giai đoạn 3 | TB | `PROGRESS.md` P3-01…P3-08 |
| W-21 | Pháp lý chưa có luật sư duyệt | TB | `07-legal-research.md` |
