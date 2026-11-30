# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T043252Z-CE5B19

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T043252Z-CE5B19`
- Created UTC: 2026-11-30T04:32:52.518161+00:00
- Tiêu đề: Tien do don hang dang ngang tren dau trang
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: Tiến độ đơn hàng nằm trên cùng trang đơn, dạng ngang; xong xanh lá, dừng đỏ, bỏ qua vàng, chưa làm xám. TimelineState đổi thành Done/Stopped/Skipped/Todo (thu một phần và hóa đơn nháp chờ ký = Todo; lệch tiền, tin lỗi, hóa đơn lỗi, chưa gửi email, đơn hủy = Stopped; không áp dụng = Skipped). Điện thoại hiển thị dọc. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Models/OrderTimeline.cs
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
- Payments + EInvoice tests 79/79 pass; trang mẫu tĩnh xem ở 1280px (ngang) và 375px (dọc).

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
