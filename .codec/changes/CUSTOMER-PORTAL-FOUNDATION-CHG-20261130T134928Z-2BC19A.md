# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T134928Z-2BC19A

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T134928Z-2BC19A`
- Created UTC: 2026-11-30T13:49:28.091881+00:00
- Tiêu đề: Fix QR share button icons size
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30 (ảnh chụp): khu Gửi ảnh QR vỡ giao diện vì quy tắc `.cp-qr svg` (khung 260px, viền) áp cả icon trên nút. Đổi thành `.cp-qr > svg`; JS lấy mã QR bằng `:scope > svg`. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPayPageTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 909 pass; trang mẫu: icon nút 16px, không viền.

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
