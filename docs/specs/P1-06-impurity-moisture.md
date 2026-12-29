# P1-06 – Trừ tạp chất và độ ẩm vào công thức tiền (lúa, cà phê)

Nguồn: `05-roadmap.md` P1-06 (dòng 84) và hàng 6 bảng khoảng trống (dòng 32); `03-farmer-value.md` F12, persona P2/P3.
Nhãn: **[code]** thấy trong repo, **[suy luận]**, **(cần kiểm chứng)**.
Tiêu chí roadmap: công thức ghi rõ, phiếu hiển thị từng khoản trừ, test với ca lúa/cà phê.

## 1. Mục tiêu & persona

- **Mục tiêu:** nhân viên cân nhập % tạp chất và % độ ẩm đo được. Hệ thống tính khối lượng quy chuẩn (kg tính tiền) và tiền theo một công thức cố định, ghi từng khoản trừ thành dòng riêng để giải thích (P1-03). Quy tắc độ ẩm cấu hình theo sản phẩm, không hard-code.
- **Persona:** anh Tư (lúa, bị trừ ẩm/tạp tuỳ ý), chị H'Nhi (cà phê, không kiểm tra được phép tính), thương lái (cần công thức nhất quán, không tính tay), quản trị tenant (đặt bảng quy đổi).
- **Ngoài phạm vi:** máy đo ẩm kết nối tự động, phân hạng chất lượng (grade) tự động, giá theo chất lượng (P1-05), UI chi tiết (chỉ nêu trường/API).

## 2. Hiện trạng trong code

- `WeighingTicket`: `GrossWeightKg`, `TareWeightKg`, `NetWeightKg = Gross − Tare`, `WeighedAt`, `Note`, `ClientRequestId`; không có tạp chất/độ ẩm [code: `src/Arily.Domain/Collection/WeighingTicket.cs:16-29`, `43-55`]. Tare phải < Gross.
- `PurchaseOrderDetail`: `QuantityKg`, `UnitPrice`, `Amount = VndMoney.Round(quantityKg * unitPrice)` [code: `PurchaseOrderDetail.cs:14-31`]. Không có trường tạp chất/độ ẩm.
- `Product.DefaultLossRate` có nhưng chưa nối vào tiền (roadmap dòng 32). Hao hụt khác (dập/hư) là việc của `LossAdjustmentOrder` (P1-03), không nhập nhằng với tạp chất/độ ẩm.
- **KHÔNG THẤY** bảng quy đổi độ ẩm hay tiêu chuẩn ẩm theo sản phẩm.
- Nhân viên khác đang sửa `WeighingTicket`/`PurchaseOrderDetail` (working tree có thay đổi): trường mới phải thống nhất với họ trước khi code.

## 3. User story & tiêu chí chấp nhận

| ID | Story | AC |
|---|---|---|
| US-01 | Nhập chỉ số đo | **AC-01** Given phiếu cân sản phẩm có bật `UsesQualityDeduction`, When nhân viên nhập `ImpurityPercent` (0–100) và `MoisturePercent` (0–100) , Then lưu cùng phiếu; giá trị ngoài khoảng bị từ chối. Sản phẩm không bật thì bỏ qua (kg tính tiền = Net). |
| US-02 | Công thức nhất quán | **AC-02** Given Net, tạp chất, độ ẩm, bảng quy đổi, When tính, Then `PayableWeightKg` đúng công thức §4.4, cùng đầu vào luôn cùng kết quả (hàm thuần, không phụ thuộc giờ/nguồn gọi). |
| US-03 | Dòng khấu trừ rõ | **AC-03** Given kết quả tính, When lưu, Then sinh dòng `WeighingDeductionLine` (P1-03 §4.3) loại `Impurity`/`Moisture` với kg trừ, %, nguồn `Auto-*`; không sinh dòng khi kg trừ = 0. |
| | | **AC-04** Given tổng kg: `Net − Σ kg trừ = PayableWeightKg` (không lệch do làm tròn), When kiểm, Then đúng với mọi phiếu (dòng trừ cuối nhận phần dư làm tròn). |
| US-04 | Tiền theo kg quy chuẩn | **AC-05** Given `PayableWeightKg` và đơn giá, When tạo/sửa chi tiết đơn, Then `Amount = VndMoney.Round(PayableWeightKg × UnitPrice)` (làm tròn tiền một lần ở cuối, AwayFromZero) [code: `VndMoney.cs`]. |
| US-05 | Cấu hình theo sản phẩm | **AC-06** Given quản trị tenant, When đặt `StandardMoisturePercent`, `MoistureMode`, bảng bậc, Then áp dụng cho phiếu tạo sau đó; phiếu cũ giữ snapshot đã dùng. |
| US-06 | Hiển thị | **AC-07** Given phiếu, When xem/in/gửi, Then hiện: Net, % tạp chất → kg trừ, % ẩm đo vs chuẩn → kg trừ, kg tính tiền, đơn giá, thành tiền; câu giải thích mẫu §4.4 của P1-03. |
| US-07 | Sửa phiếu | **AC-08** Given phiếu đã có đơn, When sửa chỉ số đo, Then tính lại dòng trừ và tiền trong cùng UoW, ghi audit giá trị cũ/mới, tăng `Revision` (P1-01 AC-12). Sau khi đơn chốt (P1-12) thì chặn. |
| US-08 | Hạn mức bất thường | **AC-09** Given `ImpurityPercent` hoặc kg trừ vượt ngưỡng cảnh báo tenant (mặc định gợi ý 10%, cần thử với tenant), When lưu, Then cần xác nhận lần 2 và ghi cờ `NeedsReview`. |

## 4. Thiết kế dữ liệu

Quy ước: decimal dùng `HasPrecision`, kg 3 chữ số thập phân, % 2 chữ số, tiền 0 chữ số (VND) [suy luận theo `VndMoney`].

### 4.1 Trường mới trên `WeighingTicket`

| Trường | Kiểu | Ghi chú |
|---|---|---|
| ProductId | Guid? | cần để chọn quy tắc; **KHÔNG THẤY** ProductId trên phiếu, hiện chỉ có `PurchaseOrderId` → lấy qua `PurchaseOrderDetail`/đơn; dev quyết: thêm `ProductId` hoặc tính ở cấp chi tiết đơn |
| ImpurityPercent | decimal(5,2)? | 0–100 |
| MoisturePercent | decimal(5,2)? | 0–100 |
| ImpurityDeductionKg | decimal(18,3) | snapshot kết quả |
| MoistureDeductionKg | decimal(18,3) | |
| PayableWeightKg | decimal(18,3) | = Net − hai khoản trên |
| QualityRuleSnapshotJson | jsonb? | quy tắc đã dùng (chuẩn ẩm, mode, bậc, phiên bản) |
| NeedsReview | bool | AC-09 |

`NetWeightKg` giữ nguyên nghĩa Gross − Tare. Các cột mới có giá trị mặc định 0/NULL, migration không chạm dữ liệu cũ: phiếu cũ coi `PayableWeightKg = NetWeightKg` (backfill nếu cần báo cáo). Nếu nhóm quyết định tính ở cấp `PurchaseOrderDetail`, đặt cùng nhóm trường ở đó.

### 4.2 `ProductQualityRule` (bảng `AppProductQualityRules`, mỗi sản phẩm tối đa 1 bản hiệu lực)

| Trường | Kiểu | Ghi chú |
|---|---|---|
| Id, TenantId, ProductId | | unique `(TenantId, ProductId, EffectiveFrom)` |
| UsesImpurity / UsesMoisture | bool | |
| StandardMoisturePercent | decimal(5,2) | ví dụ cấu hình, KHÔNG nhúng cố định trong code |
| MoistureMode | int | `Formula = 1` (theo công thức §4.4) / `Table = 2` (bảng bậc) |
| MoistureToleranceFreePercent | decimal(5,2) | dưới/bằng mức này không trừ (vd ẩm ≤ chuẩn) |
| ImpurityFreePercent | decimal(5,2) | % tạp chất miễn trừ |
| ImpurityDeductionFactor | decimal(5,2) | hệ số trừ mỗi 1% (mặc định 1,00 = trừ đúng % khối lượng) |
| KgRounding | decimal | bước làm tròn kg (mặc định 0,001) |
| WarnImpurityPercent | decimal(5,2)? | AC-09 |
| EffectiveFrom | timestamptz | |

### 4.3 `ProductMoistureBand` (chỉ khi `Table`)

`Id, RuleId, FromPercent (decimal 5,2), ToPercent (decimal 5,2), DeductKgPer100Kg (decimal 7,3)`. Khoảng nửa mở `[From, To)`, không chồng lấn (kiểm khi lưu). Dùng khi thương lái theo "bảng trừ ẩm" địa phương, không theo công thức.

### 4.4 Công thức

Ký hiệu: `N` = Net kg; `i` = % tạp chất; `m` = % ẩm đo; `m0` = ẩm chuẩn; `f` = hệ số trừ tạp chất; `i0`, `t` = mức miễn trừ.

1. **Tạp chất:** `i' = max(0, i − i0)`; `ImpurityKg = round(N × (i' × f) / 100)`.
2. **Độ ẩm (Formula)** áp dụng trên khối lượng sau tạp chất `N1 = N − ImpurityKg`:
   `m' = m nếu m > m0 + t, ngược lại m0`; `N2 = N1 × (100 − m') / (100 − m0)`; `MoistureKg = N1 − round(N2)`.
   (Đây là cách quy đổi thông dụng về độ ẩm chuẩn [suy luận]; tên gọi/thứ tự trừ trong thực tế thương lái địa phương có thể khác: **(cần kiểm chứng)** với 5–10 thương lái lúa và cà phê trong vòng phỏng vấn, mục 4 roadmap.)
3. **Độ ẩm (Table):** `MoistureKg = round(N1 × DeductKgPer100Kg(m) / 100)`.
4. `PayableWeightKg = N − ImpurityKg − MoistureKg`; ràng buộc `PayableWeightKg > 0`.
5. **Làm tròn:** kg theo `KgRounding` (mặc định 3 chữ số, `MidpointRounding.AwayFromZero`, cùng quy ước `VndMoney`); chỉ làm tròn trên kg trừ từng khoản, không làm tròn trung gian khác; dòng trừ cuối nhận phần dư để thoả AC-04. Tiền làm tròn một lần: `Amount = VndMoney.Round(PayableWeightKg × UnitPrice)`.
6. **Thứ tự** tạp chất trước, độ ẩm sau là mặc định, ghi trong snapshot; đổi thứ tự thay đổi kết quả nên phải do chủ dự án chốt sau phỏng vấn.

Ví dụ minh hoạ (số giả định chỉ để viết test, KHÔNG phải tiêu chuẩn ngành): `N = 1.000 kg`, `i = 2%` (`i0 = 0`, `f = 1`) → tạp chất 20 kg, `N1 = 980`; `m = 18%`, `m0 = 14%` (`t = 0`) → `N2 = 980 × 82/86 = 934,419… → 934,419 kg`, ẩm trừ 45,581 kg; `Payable = 934,419`; đơn giá 7.000 đ/kg → `6.540.933 đ` (làm tròn tiền một lần). Tính kỹ lại khi viết test.

## 5. API

### 5.1 Permission

```
Arily.ProductQualityRules            (Default: xem)
Arily.ProductQualityRules.Manage     (tạo/sửa quy tắc)
Arily.WeighingTickets.OverrideQuality (xác nhận vượt ngưỡng, sửa sau khi gửi)
```

### 5.2 Endpoint

| Method + route | Quyền | Mô tả |
|---|---|---|
| `GET/PUT api/app/products/{id}/quality-rule` | `ProductQualityRules(.Manage)` | Đọc/ghi quy tắc + bậc. Ghi tạo `EffectiveFrom` mới, không sửa bản cũ. |
| `POST api/app/weighing-tickets/quality-preview` | `WeighingTickets` | Body `{ ProductId, NetKg, ImpurityPercent?, MoisturePercent? , UnitPrice? }` → trả `QualityCalculationDto { ImpurityKg, MoistureKg, PayableKg, Amount, Lines[] , ExplainTexts[] }`; không lưu (cho app hiện kết quả ngay khi nhập). |
| `CreateWeighingTicketDto` | hiện có | Thêm `ImpurityPercent?`, `MoisturePercent?`, `ConfirmOverThreshold` (bool). |
| `WeighingTicketDto` | hiện có | Thêm các trường §4.1 (read-only trừ hai % khi sửa). |

Tính toán đặt ở một lớp miền thuần `QualityDeductionCalculator.Calculate(QualityRule rule, decimal netKg, decimal? impurity, decimal? moisture) : QualityResult`, được gọi bởi cả AppService lẫn `quality-preview` (cùng một đường code, tránh lệch).

## 6. Luồng & trạng thái

```
Nhập Gross/Tare -> Net -> nhập tạp chất/ẩm -> preview (client)
 -> Lưu phiếu: Calculator -> ghi trường §4.1 + WeighingDeductionLine (cùng UoW)
 -> PurchaseOrderDetail.QuantityKg = PayableWeightKg ; Amount = Round(Payable × giá)
 -> PurchaseOrder tổng hợp lại (Gross/Advance/Loss/NetPayable) [code: PurchaseOrder]
```

- **Chưa chốt:** `PurchaseOrderDetail.QuantityKg` lưu kg thực (Net) hay kg tính tiền (Payable). Khuyến nghị: thêm `PayableQuantityKg` riêng, `QuantityKg` giữ Net để đối chiếu với cân; nếu không, mọi báo cáo kho/tồn sẽ dùng nhầm kg đã trừ ẩm (kho thực tế cần kg thật). Chủ dự án và người đang sửa `PurchaseOrderDetail` phải thống nhất.
- Sửa quy tắc sản phẩm không ảnh hưởng phiếu đã lưu (snapshot).
- Trạng thái duy nhất mới: `NeedsReview` (cờ), gỡ khi quản lý xác nhận.

## 7. Case biên

1. Tạp chất 0 và ẩm ≤ chuẩn: không sinh dòng trừ, Payable = Net.
2. Ẩm dưới chuẩn (khô hơn): mặc định **không** cộng thêm kg (chỉ trừ); có cộng bù hay không là chính sách thương lái (cần kiểm chứng, mặc định tắt).
3. Ẩm ≥ 100 hoặc tạp chất ≥ 100: từ chối; Payable ≤ 0: từ chối.
4. Ẩm nhập sai kiểu 1.4 thay 14: cảnh báo khi chênh chuẩn > ngưỡng (cấu hình), cần xác nhận.
5. Nhiều lô trong 1 đơn (nhiều phiếu, mỗi phiếu ẩm khác nhau): tính theo từng phiếu rồi cộng; không trộn trung bình.
6. Đổi bảng quy đổi giữa ngày: `EffectiveFrom` và snapshot đảm bảo phiếu cũ không đổi.
7. Sản phẩm không có quy tắc (trái cây): bỏ qua, không lỗi.
8. Làm tròn cộng dồn: kiểm tra AC-04 bằng test với nhiều phiếu số lẻ.
9. Nhập từ offline (P2-01): preview chạy trên client cùng công thức; server tính lại và là nguồn đúng, nếu lệch thì trả kết quả server và ghi cảnh báo. Cần đồng bộ phiên bản quy tắc xuống thiết bị.
10. Phiếu đã gửi nông dân rồi sửa chỉ số: gửi phiếu điều chỉnh (P1-01 AC-12).
11. Tránh lạm dụng: thương lái có thể nhập % tuỳ ý; giảm nhẹ bằng ngưỡng cảnh báo, audit, và hiển thị cho nông dân (P1-03 giải thích + khiếu nại). Không khoá cứng vì ngưỡng chuẩn khác nhau theo vùng.

## 8. Bảo mật & pháp lý

- Không có PII mới. Là dữ liệu tiền: sửa chỉ số sau khi phát phiếu bắt buộc audit (ABP Auditing: ai, trước/sau, lý do).
- Tiêu chuẩn chất lượng nhà nước (TCVN) cho lúa, cà phê: **KHÔNG THẤY** trong repo/docs đã đọc. Spec không bịa mức chuẩn; mọi chuẩn ẩm do tenant cấu hình. Nếu cần mặc định gợi ý, tra TCVN/thông lệ địa phương: (cần kiểm chứng).
- Công thức hiển thị cho nông dân: dùng lời giải thích trung thực, không che cách tính; liên quan quy định bảo vệ người tiêu dùng/thương mại minh bạch: (cần kiểm chứng) với luật sư nếu đưa vào điều khoản.

## 9. Test cần viết

Đơn vị (`QualityDeductionCalculator`, thuần, không DB):
1. Ca lúa (số giả định): `N=1.000`, tạp 2%, ẩm 18% vs chuẩn 14% → kết quả đúng đến 3 chữ số, tiền đúng sau làm tròn một lần.
2. Ca cà phê: ẩm trong ngưỡng miễn trừ → không trừ ẩm; có tạp chất 1,5% → trừ kg đúng.
3. Chế độ `Table`: ranh giới `[From,To)` (đúng tại 14,00 / 14,01), khoảng chồng lấn bị từ chối khi lưu.
4. Tính chất AC-04: `Net − Σ trừ = Payable` với 1.000 bộ số ngẫu nhiên (property test, hạt giống cố định).
5. Biên: 0%, 100%, âm, Payable ≤ 0, số lẻ rất nhỏ, `MidpointRounding.AwayFromZero`.
6. Tính xác định: cùng đầu vào hai lần ra cùng kết quả; preview = lưu.

Tích hợp:
7. Tạo phiếu có chỉ số → trường §4.1 + `WeighingDeductionLine` đúng, `PurchaseOrderDetail.Amount` đúng, `PurchaseOrder.NetPayable` đúng.
8. Sửa chỉ số → tính lại, audit ghi giá trị cũ/mới, chặn khi đơn đã chốt.
9. Đổi `ProductQualityRule` không đổi phiếu cũ (snapshot).
10. Vượt ngưỡng cảnh báo cần `ConfirmOverThreshold` (AC-09).
11. Migration: phiếu cũ vẫn đọc được, `PayableWeightKg` backfill = Net (nếu chọn backfill).
12. Tenant A không đọc/sửa quy tắc tenant B.

## 10. Ước lượng

**M** (khoảng 2 tuần): calculator + test (S–M), entity quy tắc + API (S), nối vào phiếu/đơn + migration (M, rủi ro vì đang có người sửa cùng file), preview + hiển thị (S). Thời gian phỏng vấn thương lái để chốt công thức không tính ở đây.

## 11. Phụ thuộc

- **Chặn P1-03** (dòng khấu trừ dùng chung `WeighingDeductionLine`); làm P1-06 trước hoặc cùng nhau.
- **P0-02 / P0-03** (tiền, sổ công nợ): `NetPayable` và bút toán phải dùng `Amount` sau trừ.
- **P1-05** (giá theo chất lượng) về sau; **P1-08** (in giấy hiển thị dòng trừ), **P1-01** (mẫu tin v2 hiển thị tạp chất/ẩm), **P2-01** (offline cần đồng bộ quy tắc).
- Người đang sửa `WeighingTicket`/`PurchaseOrderDetail`/`PurchaseOrderAppService`: phải thống nhất trường trước.
- Quyết định chủ dự án: công thức ẩm (Formula hay Table, thứ tự trừ), `QuantityKg` là Net hay Payable, có cộng bù ẩm khô hay không.
