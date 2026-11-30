# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T053457Z-6D1A8B

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T053457Z-6D1A8B`
- Created UTC: 2026-11-30T05:34:57.695105+00:00
- Tiêu đề: Tao QR co xac nhan, link QR chi hien khi da co QR
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30 (trang chi tiết đơn): (1) khung Tạo QR thanh toán thu gọn mặc định, nút Tạo QR nằm trên dòng tiêu đề; (2) Link QR cho khách hàng chỉ hiện khi đơn đã có QR; (3) bước Tạo đơn hàng chưa có QR là link, bấm vào giống nút Tạo QR: mở hộp xác nhận ghi chú sau khi tạo QR đơn không sửa được, chỉ có thể hủy. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Orders/Details.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerEInvoiceTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- SafeCustomer 185/185 pass; trang mẫu: nút trên dòng tiêu đề mở hộp xác nhận mà không mở khung, nút xác nhận gửi đúng form issueQrForm.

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
