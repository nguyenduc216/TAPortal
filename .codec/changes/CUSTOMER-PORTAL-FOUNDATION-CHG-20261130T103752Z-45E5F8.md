# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T103752Z-45E5F8

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T103752Z-45E5F8`
- Created UTC: 2026-11-30T10:37:52.464738+00:00
- Tiêu đề: Huong dan chuyen khoan co hinh minh hoa buoc 3 va 4
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: bước 3 (quét QR từ ảnh) và bước 4 (kiểm tra, xác nhận) của hướng dẫn chuyển khoản chỉ có chữ; thêm hình vẽ minh họa chung (SVG tự vẽ, không dùng ảnh/logo ngân hàng). Tour hỗ trợ trường image cho bước. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD src/TACustomerPortal.Web/wwwroot/img/tour/scan-from-photo.svg
- ADD src/TACustomerPortal.Web/wwwroot/img/tour/confirm-transfer.svg
- MODIFY src/TACustomerPortal.Web/wwwroot/js/cp-tour.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerTourTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- SafeCustomerTourTests 12/12 pass; trang mẫu 375px: bước 3 và 4 hiện hình trong hộp hướng dẫn.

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
