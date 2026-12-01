# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T065554Z-F6BA9F

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T065554Z-F6BA9F`
- Created UTC: 2026-12-01T06:55:54.526770+00:00
- Tiêu đề: Order invoice: issue, draft or none (migration 082)
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-12-01: hóa đơn của đơn chọn 1 trong 3 (radio): xuất hóa đơn / xuất hóa đơn nháp / không xuất. Đơn chọn "xuất hóa đơn nháp" thì khi có thanh toán đủ (QR) hoặc khi bấm "Hoàn thành đơn" hệ thống tự tạo hóa đơn nháp.
- Tạo/sửa đơn: radio thay ô tích "Tự động xuất hóa đơn"; mặc định theo Cài đặt thanh toán + cách xuất trong cài đặt hóa đơn.
- Hoàn thành đơn: radio 3 lựa chọn, mặc định theo đơn.
- OrderInvoicer: cách xuất của đơn (hoặc của lần gọi) thay cách xuất trong cài đặt; đơn đã chọn cách xuất được xuất tự động kể cả khi cài đặt tắt tự động.
- Gợi ý sản phẩm hiện tên + đơn giá; ô số tiền hoàn thành đơn có dấu phần nghìn.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD database/migrations/082-order-invoice-issue-mode.sql
- ADD database/scripts/151-verify-order-invoice-issue-mode.sql
- ADD database/scripts/152-rollback-order-invoice-issue-mode.sql
- MODIFY src/TAPortal.Integrations/Tingee/OrderInvoices.cs
- MODIFY src/TAPortal.Integrations/Tingee/SqlOrderInvoiceStore.cs
- MODIFY src/TACustomerPortal.Web/Services/PaymentStore.cs
- MODIFY src/TACustomerPortal.Web/Models/PaymentModels.cs
- MODIFY src/TACustomerPortal.Web/Controllers/OrdersController.cs
- MODIFY src/TACustomerPortal.Web/Views/Orders/Create.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Orders/Details.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/js/cp-tour.js
- MODIFY tests/TACustomerPortal.Tests/SafeOrderCompleteTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerEInvoiceTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerTourTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: database/migrations/082-order-invoice-issue-mode.sql
- Thứ tự chạy: sau 081; chạy trước khi deploy TACustomerPortal.Web (OrderSelect và ClaimAsync đọc cột mới)
- Preflight / Verify / Rollback: 151-verify-order-invoice-issue-mode.sql / 152-rollback-order-invoice-issue-mode.sql
- Execution: PENDING

## Test và kết quả
- TACustomerPortal.Tests: 970 pass.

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
- Đơn cũ (InvoiceIssueMode NULL) vẫn theo cài đặt hóa đơn như trước.
- Đơn đã chọn cách xuất được xuất tự động cả khi cài đặt hóa đơn tắt tự động (lựa chọn trên đơn được ưu tiên).
