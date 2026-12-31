# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261231T132407Z-32AAEA

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261231T132407Z-32AAEA`
- Created UTC: 2026-12-31T13:24:07.792254+00:00
- Tiêu đề: Don hang va QR: tim kiem nang cao theo tung truong
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-12-31: trang Đơn hàng & QR có nút "Tìm kiếm nâng cao" cạnh ô tìm nhanh, mở popup tìm theo từng trường; khách hàng và trạng thái chọn được nhiều.
- Trường: mã đơn/nội dung, số hóa đơn, khách hàng, trạng thái, tình trạng hóa đơn (3 mục này chọn nhiều), khoảng số tiền, đã thu, ngày tạo, ngày hết hạn QR (ngày theo giờ Việt Nam).
- Điều kiện nằm trên địa chỉ trang (GET); thẻ tổng hợp phía trên vẫn dùng `?status=` như cũ. Lọc trên danh sách đơn của doanh nghiệp đang chọn, không đổi truy vấn SQL.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `src/TACustomerPortal.Web/Models/OrderSearch.cs`, `tests/TACustomerPortal.Tests/SafeOrderSearchTests.cs`
- MODIFY `src/TACustomerPortal.Web/Controllers/OrdersController.cs`, `Models/PaymentModels.cs`, `Views/Orders/Index.cshtml`, `wwwroot/js/customer.js`, `wwwroot/css/customer.css`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_REQUIRED

## Test và kết quả

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch: feature/order-advanced-search
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
