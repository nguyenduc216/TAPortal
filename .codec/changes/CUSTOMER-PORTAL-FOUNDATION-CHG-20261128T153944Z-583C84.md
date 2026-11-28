# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T153944Z-583C84

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T153944Z-583C84`
- Created UTC: 2026-11-28T15:39:44.324134+00:00
- Tiêu đề: Paged lists without a pager bar get one: customers, orders, products, collections
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator (2026-11-28): danh sách Khách hàng không có phân trang (sau khi thêm 46 khách chỉ thấy 10 dòng đầu).
- Nguyên nhân: bảng có data-ta-pager="10" nên ta-shell.js ẩn mọi dòng sau dòng 10, nhưng trang không có thanh [data-ta-pager-for] nên không chuyển trang được. Cùng lỗi ở Đơn hàng, Sản phẩm, Thu gộp công nợ.
- Sửa: ta-shell.js tự tạo thanh phân trang ngay sau khung bảng khi trang chưa có; bảng ghi đơn vị đếm (data-ta-unit). Thanh có viền trên trong thẻ.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TACustomerPortal.Web/wwwroot/js/ta-shell.js` và bản giống hệt `src/TAPortal.Web/wwwroot/js/ta-shell.js` (test yêu cầu hai app dùng chung một file), `src/TACustomerPortal.Web/wwwroot/css/customer.css`
- MODIFY `src/TACustomerPortal.Web/Views/Contacts/Index.cshtml`, `Views/Orders/Index.cshtml`, `Views/Products/Index.cshtml`, `Views/Collections/Index.cshtml`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: không có
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_EXECUTED

## Test và kết quả
- Thử trang tĩnh 46 dòng trong trình duyệt: thanh hiện "Hiển thị 1–10 / 46 khách hàng", bấm trang 5 hiện dòng 41–46.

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
