# Change SERVICE-PACKAGES-CHG-20261203T000013Z-19B013

- Feature ID: `SERVICE-PACKAGES`
- Change ID: `SERVICE-PACKAGES-CHG-20261203T000013Z-19B013`
- Created UTC: 2026-12-03T00:00:13.871824+00:00
- Tiêu đề: Giai đoạn 2: sổ sử dụng, đếm mọi giao dịch tiền về, vượt gói, cảnh báo 20%/5%/hết
- Trạng thái: IN_PROGRESS

## Yêu cầu và phạm vi
Operator 2026-12-03: "Ok, vậy làm tiếp các bước tiếp theo đi" (giai đoạn 2-7 của SERVICE-PACKAGES-CHG-20261202T185628Z-82D267).
Giai đoạn 2, theo đặc tả mục 4 và 5:
- Mọi giao dịch tiền vào (CREDIT) trên tài khoản ngân hàng đã kết nối của doanh nghiệp được tính 1 lượt, kể cả giao dịch không khớp đơn.
  Giao dịch nhận trước migration 093 không bị tính (dbo.ServiceUsageState.StartTransactionId).
- Trừ vào lần mua đã thanh toán còn hạn hết hạn sớm nhất (QUOTA). Hết lượt: gói hiện tại có giá vượt gói thì OVERAGE với đơn giá đó (Tiêu chuẩn, Doanh nghiệp 600 đ),
  không có thì NO_QUOTA (Cơ bản, hoặc chưa mua gói). Doanh nghiệp không giới hạn (migration 090): UNLIMITED, không trừ.
- Ghi sổ sử dụng dbo.ServiceUsageEntries: giao dịch, lần mua bị trừ, loại, đơn giá, số còn lại sau khi trừ.
- Cảnh báo khi còn 20%, 5% và khi hết, mỗi ngưỡng một lần cho mỗi lần mua gần nhất: email (kênh email Portal/hệ thống) và tin Zalo OA
  (chỉ khi số điện thoại chủ tài khoản đã liên kết và tương tác với OA trong 7 ngày) cho mọi chủ tài khoản (OWNER).
- Trang Gói dịch vụ của doanh nghiệp: mục "Sổ sử dụng" (tổng theo tháng, 50 giao dịch gần nhất).
Bộ đếm chạy nền ở site webhook mỗi 30 giây, tách khỏi luồng xử lý tiền về: lỗi bộ đếm không ảnh hưởng đơn hàng.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/093-service-usage-ledger.sql`, `database/scripts/173-verify-service-usage-ledger.sql`, `database/scripts/174-rollback-service-usage-ledger.sql`:
  bảng ServiceUsageEntries (UNIQUE PaymentTransactionId), ServiceUsageAlerts (UNIQUE CustomerId+Threshold+BasisPurchaseId), ServiceUsageState (1 dòng).
- ADD `src/TAPortal.Shared/ServiceUsage.cs`: ServiceUsageKind, ServiceUsageRules (ngưỡng, nội dung cảnh báo), IServiceUsageStore, SqlServiceUsageStore.
- ADD `src/TAPortal.Webhooks/ServiceUsageMeter.cs`: ServiceUsageMeter, ServiceUsageWorker. MODIFY `src/TAPortal.Webhooks/Program.cs` (đăng ký).
- MODIFY `src/TAPortal.Integrations/Notifications/ZaloOaChat.cs`: NotifyPhoneAsync (tin OA chat tới số đã liên kết, trong cửa sổ 7 ngày).
- MODIFY `src/TACustomerPortal.Web/Controllers/ServicePackagesController.cs`, `Models/ServicePackageModels.cs`, `Views/ServicePackages/Index.cshtml`, `Program.cs`: mục Sổ sử dụng.
- ADD `tests/TACustomerPortal.Tests/SafeServiceUsageTests.cs`: 12 test.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: 093 EXECUTED 2026-12-03T00:04:38Z bằng `deploy/windows/Invoke-TAMigrations.ps1 -Plan 093:173:174`: pre-check NOT_APPLIED;
  dry-run PASS/NOT_APPLIED, @@TRANCOUNT=0; gates 1024/1024; chạy thật, verify PASS.
  Log: `.codec/reports/SERVICE-PACKAGES-CHG-20261203T000013Z-19B013-migrations-20261203T000056Z.log`.

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi. Safe tests: 1024/1024 pass (gồm 12 test mới SafeServiceUsageTests).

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
- Quyết định: doanh nghiệp chưa mua gói nào được ghi NO_QUOTA (như Cơ bản hết lượt). Production 2026-12-03: chỉ 1 doanh nghiệp có tài khoản ngân hàng
  (T.A, không giới hạn), nên không doanh nghiệp nào bị ảnh hưởng.
- SQL của SqlServiceUsageStore.MeterAsync không chạy được trong Safe test (không dùng SQL); kiểm tra bằng log SERVICE_USAGE_* sau deploy.
- Rollback 174 không trả lại lượt đã trừ khỏi lần mua.
- Giai đoạn 3 (tắt/bật đồng bộ khi NO_QUOTA hoặc công nợ quá hạn) dùng sổ này.
