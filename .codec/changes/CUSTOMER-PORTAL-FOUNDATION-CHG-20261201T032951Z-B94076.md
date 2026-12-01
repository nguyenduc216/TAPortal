# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T032951Z-B94076

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T032951Z-B94076`
- Created UTC: 2026-12-01T03:29:51.084154+00:00
- Tiêu đề: Hoàn thành đơn hàng: ghi nhận tiền thu ngoài QR (migration 080)
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-12-01: khách không chuyển khoản theo QR (trả tiền mặt hoặc chuyển khoản khác) thì cần chức năng "Hoàn thành đơn hàng": nhập lại số tiền khách đã trả, chọn hình thức (tiền mặt / chuyển khoản), tích hoặc không tích xuất hóa đơn điện tử; các trạng thái thanh toán, khớp số tiền, báo khách, hóa đơn cập nhật theo số tiền nhập so với tổng đơn.
- Nút "Hoàn thành đơn" + hộp thoại trên chi tiết đơn (đơn chờ thanh toán / thu một phần / hết hạn QR / nháp, không nằm trong phiếu thu gộp đang mở, quyền quản lý).
- Số tiền mặc định = số còn phải thu; đủ hoặc dư -> PAID (đóng QR động), thiếu -> PARTIALLY_PAID.
- Tích xuất hóa đơn + đã cài đặt hóa đơn: xuất ngay; không tích: AutoIssueInvoice=0, chỉ cập nhật đơn hoàn thành.
- Dòng thời gian: thanh toán ghi "Tiền mặt / Chuyển khoản (ghi nhận tay)", khớp số tiền = ghi nhận tay, báo khách = "Khách đã thanh toán trực tiếp" (không gửi tin).
- Lệch đối soát cộng phần ghi nhận tay vào số dịch vụ thanh toán báo.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD database/migrations/080-order-manual-payments.sql
- ADD database/scripts/147-verify-order-manual-payments.sql
- ADD database/scripts/148-rollback-order-manual-payments.sql
- MODIFY src/TACustomerPortal.Web/Services/PaymentStore.cs
- MODIFY src/TACustomerPortal.Web/Services/OrderPayments.cs
- MODIFY src/TACustomerPortal.Web/Controllers/OrdersController.cs
- MODIFY src/TACustomerPortal.Web/Models/PaymentModels.cs
- MODIFY src/TACustomerPortal.Web/Models/OrderTimeline.cs
- MODIFY src/TACustomerPortal.Web/Views/Orders/Details.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- ADD tests/TACustomerPortal.Tests/SafeOrderCompleteTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: database/migrations/080-order-manual-payments.sql
- Thứ tự chạy: sau 079; chạy migration trước khi deploy TACustomerPortal.Web (OrderSelect đọc bảng mới)
- Preflight / Verify / Rollback: 147-verify-order-manual-payments.sql / 148-rollback-order-manual-payments.sql
- Execution: EXECUTED 2026-12-01 03:35:58Z (dry-run PASS, gates PASS, VERIFY_STATUS=PASS)

## Test và kết quả
- SafeOrderCompleteTests (12) + SafeReleaseRegressionTests pass.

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
- Ghi nhận thiếu: đơn vẫn mở, QR động cũ vẫn yêu cầu số tiền lúc tạo; cần tạo lại QR cho phần còn lại nếu khách chuyển khoản tiếp.
- Ghi nhận tay không tự gửi tin báo khách nhận tiền.
