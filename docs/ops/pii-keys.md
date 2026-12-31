# Khoá PII: tạo, cất giữ, xoay vòng, khôi phục

Áp dụng cho `ARILY_PII_ENC_KEY`, `ARILY_PII_ENC_KEY_ID`, `ARILY_PII_INDEX_KEY` (và `ARILY_PII_ENC_KEYS_RETIRED` sau khi W-06 phần code được merge).
Code: `src/Arily.Domain/Privacy/PiiKeyRingFactory.cs`, `PiiKeyRing.cs`, `PiiProtector.cs`.

## 1. Khoá dùng để làm gì

| Biến | Vai trò | Mất khoá thì sao |
|---|---|---|
| `ARILY_PII_ENC_KEY` (base64 32 byte) | AES-256-GCM mã hoá SĐT, địa chỉ… Bản mã lưu dạng `enc:v1:<kid>:<base64>` | **Không giải mã được** mọi PII đã mã hoá bằng khoá đó. Không có cửa sau. |
| `ARILY_PII_ENC_KEY_ID` (mặc định `k1`) | Tên khoá hiện tại, ghi vào bản mã | Đặt sai kid → dữ liệu mới mang kid sai, dữ liệu cũ không tìm thấy khoá |
| `ARILY_PII_INDEX_KEY` (base64 32 byte) | HMAC-SHA256 làm blind index để tìm theo SĐT | Tìm theo SĐT và chống trùng SĐT hỏng hết cho tới khi tính lại index |
| `ARILY_PII_ENC_KEYS_RETIRED` | Khoá cũ, chỉ để giải mã: `k1:<base64>,k0:<base64>` | Bản mã cũ mang kid đó không đọc được |

Ngoài Development/Test, thiếu khoá thì API **không khởi động** (cố ý). Development tự sinh khoá tạm, dữ liệu mất khi khởi động lại.

Ngoài ra còn `Arily:Pii:HmacKey` (biến môi trường `Arily__Pii__HmacKey`, base64 hoặc chuỗi ngẫu nhiên ≥ 32 byte): khoá HMAC băm SĐT trong hàng đợi thông báo (`PiiHasher`). Từ W-18, ngoài Development/Test thiếu khoá này thì mọi lần xếp tin vào hàng đợi thông báo (`NotificationOutboxEnqueuer`, vd ZNS) sẽ **báo lỗi** (không còn rơi về khoá dev nằm trong mã nguồn). Tạo bằng `openssl rand -base64 32`, cất cùng chỗ với các khoá trên, khác với khoá ENC và INDEX.

## 2. Tạo khoá

```bash
openssl rand -base64 32   # chạy 2 lần: một cho ENC, một cho INDEX
```

- Tạo trên máy tin cậy, không dán vào chat, issue, commit, log CI.
- Khoá ENC và INDEX phải **khác nhau**.

## 3. Cất giữ

1. **Bản chính**: trình quản lý mật khẩu của anh (mục "Arily PROD PII keys"), ghi cả kid và ngày tạo.
2. **Bản dự phòng ngoại tuyến**: in giấy hoặc USB mã hoá, cất chỗ khác bản chính. Mất cả hai là mất dữ liệu khách.
3. **Trên server**: dùng file khoá thay vì biến môi trường lộ trong `docker inspect`:
   - file `/etc/arily/pii.keys`, chủ sở hữu là user chạy API, `chmod 600`;
   - nội dung dạng `ARILY_PII_ENC_KEY=...` mỗi dòng một biến;
   - trỏ bằng `App__Pii__KeyFile=/etc/arily/pii.keys` (chỉ đường dẫn nằm trong cấu hình).
4. **Backup DB không chứa khoá.** Backup Postgres và khoá cất ở hai nơi khác nhau; khi khôi phục cần cả hai.
5. Mỗi môi trường (dev/staging/prod) một bộ khoá riêng. Không copy khoá prod về máy dev.

## 4. Xoay vòng khoá mã hoá

> Cần W-06 phần code (`ARILY_PII_ENC_KEYS_RETIRED`) đã merge. Trước đó **không được đổi** `ARILY_PII_ENC_KEY` trên môi trường có dữ liệu.

Khi nào xoay: nghi lộ khoá, người giữ khoá nghỉ việc, hoặc định kỳ 12 tháng.

Ví dụ dưới đây xoay từ `k1` sang `k2`. Chỉ xoay **khoá mã hoá**; `ARILY_PII_INDEX_KEY` giữ nguyên (mục 5).

**Bước 1: thêm khoá mới.**
1. Tạo khoá mới (mục 2), chọn kid mới chưa từng dùng, ví dụ `k2` (chữ, số, `_`, `-`, tối đa 16 ký tự).
2. Cất bản chính + dự phòng khoá mới **trước** khi đổi server.

**Bước 2: chuyển khoá cũ sang RETIRED.**
3. Sửa file khoá (của API **và** của DbMigrator, cùng một nội dung):
   ```
   ARILY_PII_ENC_KEY_ID=k2
   ARILY_PII_ENC_KEY=<khoá mới>
   ARILY_PII_ENC_KEYS_RETIRED=k1:<khoá cũ>
   ARILY_PII_INDEX_KEY=<giữ nguyên>
   ```
4. Khởi động lại API. Kiểm: mở một nông dân cũ (đọc được SĐT), tạo một nông dân mới.
   Từ đây bản ghi mới/được sửa mang `k2`; bản ghi cũ vẫn mang `k1` và giải mã bằng khoá trong RETIRED.

**Bước 3: dry-run.**
5. Backup DB (giữ cho tới khi xong bước 6).
6. Chạy DbMigrator ở chế độ chỉ đếm:
   ```bash
   dotnet Arily.DbMigrator.dll --reencrypt-pii --dry-run
   ```
   Log in số bản ghi cần mã hoá lại theo bảng (`Farmers`, `Customers`, `FarmerGardens`) và tổng. Không ghi gì vào DB.
   Với `--reencrypt-pii`, DbMigrator **không** chạy migration/seed.

**Bước 4: chạy job.**
7. Chạy thật (nên vào giờ thấp điểm; mỗi lô một transaction, dừng giữa chừng thì chạy lại là tiếp tục được):
   ```bash
   dotnet Arily.DbMigrator.dll --reencrypt-pii [--batch-size 500]
   ```
   - Duyệt theo Id tăng dần, mặc định 500 bản ghi/lô (1 đến 10000), **mọi tenant**, kể cả bản ghi đã xoá mềm.
   - Bản ghi được chọn khi có ít nhất một cột PII là bản mã `enc:v1:` mà kid khác kid hiện tại. Cột được mã hoá lại:
     `AppFarmers` (PhoneNumber, Address, Latitude, Longitude), `AppCustomers` (PhoneNumber, Address),
     `AppFarmerGardens` (Latitude, Longitude, BoundaryGeoJson).
   - `PhoneHash` (blind index) **không đổi**. Bản rõ chưa mã hoá không thuộc job này (seed `PiiDataSeedContributor` lo).
   - Log chỉ có tên bảng, kid hiện tại và số lượng; không có giá trị PII hay khoá.
   - Lỗi "Không tìm thấy khoá giải mã PII cho key id này" → còn kid nào đó chưa có trong RETIRED; thêm vào rồi chạy lại.

**Bước 5: kiểm.**
8. Chạy lại dry-run (bước 3): tổng phải là **0**. Chạy thật lần nữa cũng phải ra 0 (job idempotent).
9. Mở vài nông dân/khách hàng cũ trên app (đọc được SĐT, địa chỉ, vị trí vườn), thử tìm theo SĐT.
   Có thể kiểm thêm bằng SQL chỉ đếm, ví dụ
   `SELECT COUNT(*) FROM "AppFarmers" WHERE "PhoneNumber" LIKE 'enc:v1:k1:%';` phải ra 0 (tương tự cho các cột/bảng khác).

**Bước 6: gỡ khoá cũ.**
10. Chỉ khi bước 5 đạt: xoá `k1` khỏi `ARILY_PII_ENC_KEYS_RETIRED` (API + DbMigrator), khởi động lại API, kiểm lại như bước 9.
11. Giữ bản dự phòng ngoại tuyến của khoá `k1` cho tới khi các backup DB cũ hơn thời điểm bước 7 hết hạn lưu giữ
    (backup cũ vẫn chứa bản mã `k1`). Nếu xoay vì **lộ khoá**, cân nhắc rút ngắn thời hạn giữ các backup đó.

## 5. Khoá blind index

- **Hiện chưa hỗ trợ xoay.** Job `--reencrypt-pii` ở mục 4 chỉ xoay khoá mã hoá, không tính lại blind index. Đổi `ARILY_PII_INDEX_KEY` làm mọi index cũ sai, nên tìm theo SĐT và chống trùng SĐT hỏng.
- Nếu buộc phải đổi (lộ khoá): cần một lệnh tính lại index cho toàn bộ bảng (giải mã SĐT → HMAC bằng khoá mới) chạy trong giờ bảo trì. Lệnh này chưa có.
- Rủi ro khi lộ khoá index: kẻ có DB + khoá index dò được SĐT nào có trong hệ thống (thử từng số), nhưng không đọc được địa chỉ.

## 6. Khôi phục sau sự cố

| Tình huống | Làm gì |
|---|---|
| Server mất, còn backup DB + khoá | Dựng server mới, đặt file khoá y hệt (đúng kid), khôi phục DB, khởi động API, kiểm một nông dân cũ |
| API báo "Thiếu khoá PII" khi khởi động | Kiểm `App__Pii__KeyFile` trỏ đúng file, quyền đọc file, tên biến đúng chính tả |
| Lỗi "Không tìm thấy khoá giải mã PII cho key id này" | Dữ liệu mang kid không có trong ring → thêm khoá cũ vào `ARILY_PII_ENC_KEYS_RETIRED` |
| Mất khoá ENC, không còn bản dự phòng | PII đã mã hoá không cứu được. Phải liên hệ lại khách để nhập lại SĐT/địa chỉ; đánh giá nghĩa vụ thông báo theo NĐ 13/2023 / Luật BVDLCN 2025 (xem `docs/vn-review/04-compliance.md` mục 12, chưa có luật sư duyệt) |
| Nghi lộ khoá | Xoay khoá ENC (mục 4), ghi sự cố, đánh giá nghĩa vụ thông báo cơ quan chức năng (NĐ 13 nêu 72 giờ, cần kiểm chứng — xem `04-compliance.md` mục 12) |

## 7. Việc còn mở

- Lệnh tính lại blind index khi đổi khoá index.
- Diễn tập khôi phục: dựng DB sạch từ backup + khoá, chưa làm lần nào.
