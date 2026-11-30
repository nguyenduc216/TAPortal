# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T152200Z-EAA53B

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T152200Z-EAA53B`
- Created UTC: 2026-11-30T15:22:00.587643+00:00
- Tiêu đề: Push notice inside the open page
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: khi đang mở trang Hóa đơn tự động trên Chrome thì thấy ngay thông báo đẩy, không phụ thuộc cài đặt thông báo của Windows. sw.js chuyển mỗi push vào các trang đang mở (postMessage); customer.js hiện khung báo trong trang (góc dưới phải trên máy tính, phía trên trên điện thoại), 10 giây, bấm mở trang liên quan. Thông báo hệ thống vẫn hiện như cũ. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/wwwroot/sw.js
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPushTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 921 pass; trang mẫu hiện khung báo đúng.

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
