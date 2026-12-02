# Change SERVICE-PACKAGES-CHG-20261202T185628Z-82D267

- Feature ID: `SERVICE-PACKAGES`
- Change ID: `SERVICE-PACKAGES-CHG-20261202T185628Z-82D267`
- Created UTC: 2026-12-02T18:56:28.797945+00:00
- Tiêu đề: Gói dịch vụ Hóa đơn tự động: gói, sổ sử dụng, workspace, vai trò, công nợ
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator chốt ngày 2026-12-02 và 2026-12-03, qua trao đổi trong phiên. Change này chỉ là đặc tả và kế hoạch, chưa có code.

### 1. Bảng gói (giá đã gồm VAT, dùng 12 tháng kể từ ngày mua)
| | Cơ bản | Tiêu chuẩn | Doanh nghiệp |
|---|---|---|---|
| Giá bán | 499.000 đ | 899.000 đ | 1.799.000 đ |
| Giá gốc (600 đ/GD) | 600.000 đ | 1.200.000 đ | 3.000.000 đ |
| Số giao dịch | 1.000 | 2.000 | 5.000 |
| Workspace | 1 | 3 | 10 |
| Tài khoản ngân hàng kết nối | 1 | 2/workspace | 5/workspace |
| Người dùng | 1 | 3 | 10 |
| Mẫu phiếu đề nghị thanh toán | Thư viện + 1 mẫu riêng | Thư viện + 3 mẫu riêng | Thư viện + 5 mẫu riêng |
| Webhook | không | có | có |
| API | không | không | có |
| Hết số giao dịch | Tắt đồng bộ | Vượt gói 600 đ/GD | Vượt gói 600 đ/GD |

Mọi gói đều có: QR riêng cho từng đơn, trang `/pay`, tự xác nhận tiền về, xuất hóa đơn điện tử khi đơn đã thanh toán đủ, kênh Zalo OA và ZNS riêng của doanh nghiệp. Phí Zalo OA/ZNS và phí hóa đơn điện tử doanh nghiệp tự trả cho nhà cung cấp; T.A không thu hộ, chỉ tính phí hệ thống.

### 2. Workspace và người dùng
- Workspace là một doanh nghiệp hoặc một chi nhánh, có sản phẩm, tài khoản ngân hàng, đơn hàng và cấu hình riêng.
- **Chủ tài khoản** là tài khoản tạo đầu tiên. Chủ tài khoản là người dùng duy nhất xem được toàn bộ workspace, và được tính vào số người dùng của workspace đầu tiên.
- Mỗi người dùng có: họ tên, số điện thoại (số Zalo), email, **phòng ban**, **chức vụ**, vai trò, workspace được giao, trạng thái, lần đăng nhập cuối.

### 3. Vai trò
| Việc | Chủ tài khoản | Quản trị workspace | Nhân viên |
|---|---|---|---|
| Phạm vi | Mọi workspace | Workspace được giao | Workspace được giao |
| Tạo đơn, gửi QR, xem mọi đơn trong phạm vi | có | có | có |
| Hoàn thành/hủy đơn, xử lý cảnh báo tiền, xuất hóa đơn | có | có | không |
| Tạo người dùng, đặt lại mật khẩu | có | có (trong workspace) | không |
| Thêm sản phẩm | có | có (trong workspace) | không |
| Kết nối ngân hàng, cấu hình Zalo OA/ZNS, mẫu phiếu | có | có (trong workspace) | không |
| Tạo/xóa workspace | có | không | không |
| Mua gói, xem công nợ, sổ sử dụng, webhook/API | có | không | không |

### 4. Đếm giao dịch
- Tính **mọi giao dịch tiền vào** của các tài khoản ngân hàng đã kết nối, kể cả tiền không khớp với đơn nào.
- Mỗi lần tính được ghi vào **sổ sử dụng**: thời gian, workspace, tài khoản nhận, mã giao dịch ngân hàng, đơn được khớp (nếu có), trong gói hay vượt gói, đơn giá (0 hoặc 600 đ), số giao dịch còn lại.

### 5. Gói Cơ bản hết số giao dịch
- **Tắt đồng bộ**: hệ thống không nhận giao dịch tiền về. Doanh nghiệp vẫn tạo đơn được, khách vẫn quét QR và chuyển tiền bình thường.
- Mua gói mới thì bật lại đồng bộ. Với các giao dịch dồn lại trong thời gian tắt, chủ tài khoản chọn một trong hai:
  (a) **Đồng bộ, xuất hóa đơn tay**: khớp giao dịch vào đơn, không tự xuất hóa đơn;
  (b) **Đồng bộ và xuất hóa đơn**: khớp giao dịch vào đơn và tự xuất hóa đơn cho các đơn đã khớp đủ tiền.
- Báo trước khi còn 20% và 5% số giao dịch, qua email và Zalo cho chủ tài khoản.

### 6. Vượt gói và công nợ (Tiêu chuẩn, Doanh nghiệp)
- Không dừng dịch vụ. Mỗi giao dịch vượt tính 600 đ và ghi vào sổ sử dụng.
- Cuối tháng, hệ thống cộng dồn phí vượt, lập **phiếu thu và hóa đơn** của tháng đó.
- **Mua thêm gói chỉ cộng thêm số giao dịch**, không trừ vào nợ. Phí vượt chưa trả vẫn là **công nợ**.
- Công nợ **quá 30 ngày** chưa thanh toán thì tự chuyển về chế độ như gói Cơ bản hết giao dịch (tắt đồng bộ), dù gói vẫn còn giao dịch. Trả hết nợ thì mở lại.
- **Dashboard** của doanh nghiệp hiển thị thông báo công nợ: số tiền, hạn thanh toán, số ngày còn lại trước khi bị tắt đồng bộ.

### 7. Mẫu phiếu đề nghị thanh toán
- Có **thư viện mẫu của T.A**. Doanh nghiệp chọn mẫu rồi chỉnh logo, màu, câu chữ.
- **Mẫu riêng**: doanh nghiệp tải file mẫu lên (Word, Excel hoặc PDF). Hệ thống phân tích file, nhận ra chỗ đặt các trường (tên khách hàng, mã số thuế, số tiền, nội dung, hạn thanh toán) và **vị trí mã QR**, rồi dựng thành mẫu chạy trên hệ thống. Doanh nghiệp xem thử và chỉnh trước khi dùng.

### Hiện trạng code (đọc ngày 2026-12-03)
- Bảng `dbo.Customers` (một doanh nghiệp) là ứng viên tự nhiên cho workspace. Sản phẩm (`CustomerProducts`), tài khoản ngân hàng (`CustomerBankAccounts`) và đơn hàng đều đã tách theo `CustomerId`.
- Bảng `dbo.CustomerPortalMemberships` có `PortalRole` OWNER/ADMIN/VIEWER và cho một người dùng thuộc nhiều doanh nghiệp (màn chọn tài khoản đã có).
- Chưa có: nhóm workspace dưới một chủ tài khoản, bảng gói, sổ sử dụng, công nợ, giới hạn theo gói, phòng ban/chức vụ, vai trò Nhân viên với quyền như trên, webhook/API cho khách, mẫu phiếu đề nghị thanh toán.

### Kế hoạch theo giai đoạn (mỗi giai đoạn là một change riêng, có migration và test riêng)
1. **Tài khoản dịch vụ và gói**: nhóm các workspace dưới một chủ tài khoản; bảng gói, lần mua gói, số giao dịch còn lại; màn hình xem gói. Admin T.A gán gói bằng tay.
2. **Sổ sử dụng và đếm giao dịch**: ghi mỗi giao dịch tiền vào ở bộ xử lý Tingee; trừ vào số còn lại; tính vượt gói; báo 20% và 5%.
3. **Tắt/bật đồng bộ và đồng bộ lại**: gói Cơ bản hết giao dịch hoặc công nợ quá hạn thì tắt; mua gói hoặc trả nợ thì mở lại, với hai lựa chọn (a) và (b).
4. **Công nợ**: cộng dồn cuối tháng, phiếu thu và hóa đơn của T.A, chuyển trạng thái quá 30 ngày, thông báo trên dashboard.
5. **Người dùng và vai trò**: phòng ban, chức vụ; vai trò Chủ tài khoản, Quản trị workspace, Nhân viên; giới hạn workspace, tài khoản ngân hàng, người dùng theo gói.
6. **Webhook và API** cho khách.
7. **Mẫu phiếu đề nghị thanh toán**: thư viện mẫu, tải mẫu lên, phân tích mẫu, giới hạn số mẫu riêng theo gói.

Mỗi giai đoạn chỉ bắt đầu khi operator đồng ý.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
Giai đoạn 1 (operator 2026-12-03: "bắt đầu giai đoạn 1"). Hệ thống đã có sẵn gói dịch vụ từ migration 018: danh mục gói, khách
đặt mua, T.A xác nhận thanh toán, số lượng còn lại. Giai đoạn 1 mở rộng phần này thay vì làm lại.
- ADD `database/migrations/089-service-plan-tiers.sql`, `database/scripts/165-verify-service-plan-tiers.sql`, `database/scripts/166-rollback-service-plan-tiers.sql`:
  thêm vào `dbo.ServicePackages` và `dbo.ServicePackagePurchases` các cột IsPlan, ListPrice, MaxWorkspaces,
  MaxBankAccountsPerWorkspace, MaxUsers, CustomTemplates, HasWebhook, HasApi, OverageUnitPrice. Lần mua chép lại các cột này
  tại thời điểm đặt mua.
- MODIFY `src/TAPortal.Shared/ServicePackages.cs`:
  - record `ServicePlanTier` (phần trăm giảm, các dòng quyền lợi);
  - `ServicePackage.Plan` và `ServicePurchase.Plan`;
  - các trường hạng gói trong form, kèm kiểm tra: phải có giao dịch, đủ giới hạn, giá gốc không nhỏ hơn giá bán, có API thì phải có webhook;
  - `ServicePackageRules.CurrentPlan`: lần mua hạng gói gần nhất đã thanh toán và còn hạn.
- MODIFY `src/TAPortal.Web/Views/ServicePackages/Edit.cshtml` (mục "Hạng gói") và `Index.cshtml` (nhãn hạng gói, giới hạn, giá gốc gạch ngang).
- MODIFY `src/TACustomerPortal.Web/Views/ServicePackages/Index.cshtml`: gói hiện tại, bảng giá hạng gói (giá gốc gạch ngang, phần trăm giảm,
  đơn giá mỗi giao dịch, quyền lợi), "Mọi gói đều có", rồi đến "Mua thêm số lượng".
- MODIFY `tests/TACustomerPortal.Tests/SafeServicePackagesTests.cs`, `SafeCustomerPaymentsTests.cs`: thêm 3 test, mở rộng 1 test.
- Dữ liệu (không commit, chạy một lần sau migration): 3 gói CO-BAN, TIEU-CHUAN, DOANH-NGHIEP theo bảng ở mục 1.
- Website hoadontudong.vn (repo HoaDonTuDong.website, commit 77714a4): bảng giá #bang-gia theo 3 hạng gói.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: 089 EXECUTED 2026-12-02T19:12:34Z bằng `deploy/windows/Invoke-TAMigrations.ps1 -Plan 089:165:166`:
  - pre-check NOT_APPLIED;
  - dry-run PASS/NOT_APPLIED, @@TRANCOUNT=0;
  - gates 1009/1009;
  - chạy thật, verify PASS.
  Log: `.codec/reports/SERVICE-PACKAGES-CHG-20261202T185628Z-82D267-migrations-20261202T191048Z.log`.

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi. Safe tests: 1009/1009 pass.
- Website: xem thử trên localhost:5178 ở 1280px và 375px, không tràn ngang.

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch:
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Câu operator "Chủ tài khoản không tính vào số người dùng. Chủ tài khoản tính vào số người dùng của workspace đầu tiên" được hiểu là: chủ tài khoản chiếm 1 suất người dùng, thuộc workspace đầu tiên. Gói Cơ bản có 1 người dùng thì đó là chủ tài khoản. Cần operator xác nhận lại.
- Giá vốn Tingee 100 đến 150 đ/giao dịch (bảng giá Open API công bố, đọc 2026-12-03). Giao dịch dồn lại trong thời gian tắt đồng bộ vẫn bị Tingee tính phí với T.A.
- Thuế suất VAT áp cho gói chưa xác định (8% hay 10%).
