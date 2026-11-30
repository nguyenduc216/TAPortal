# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T131416Z-00482D

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T131416Z-00482D`
- Created UTC: 2026-11-30T13:14:16.223384+00:00
- Tiêu đề: Pay link preview shows seller and transfer content
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: thẻ xem trước link thanh toán (Zalo) phải thấy tên doanh nghiệp và nội dung chuyển khoản. og:title/title = "<tên doanh nghiệp bán> · <tiêu đề>" (tên lên đầu vì Zalo cắt 2 dòng); og:description = "Nội dung chuyển khoản: <mã> · Khách hàng: <tên khách>". Áp dụng trang thanh toán đơn hàng và công nợ. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Pay/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Pay/Collection.cshtml
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPayPageTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 909 pass, 0 fail.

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
- Zalo lưu bộ nhớ đệm thẻ xem trước theo URL: link đã gửi trước đó có thể vẫn hiện tiêu đề cũ.
