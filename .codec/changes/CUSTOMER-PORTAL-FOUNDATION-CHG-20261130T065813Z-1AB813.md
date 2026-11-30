# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T065813Z-1AB813

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T065813Z-1AB813`
- Created UTC: 2026-11-30T06:58:13.151861+00:00
- Tiêu đề: Link Tao QR tren tien do noi bat hon
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: link Tạo QR trên bước Tạo đơn hàng cần nổi bật hơn. Đổi thành nút-link xanh có viền, gạch chân, biểu tượng QR, chữ Tạo QR ngay, dưới dòng Đã lưu, chưa tạo QR. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Orders/Details.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerEInvoiceTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- SafeCustomerEInvoiceTests 30/30 pass; xem trên trang mẫu.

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
