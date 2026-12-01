# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T055238Z-833574

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T055238Z-833574`
- Created UTC: 2026-12-01T05:52:38.876724+00:00
- Tiêu đề: Product price VAT flag, thousands dots, typed lines become products
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-12-01:
- Ô đơn giá sản phẩm chưa có dấu phần nghìn: hiện 200.000, gửi số thuần (như dòng hàng của đơn).
- Gõ tay tên ở dòng hàng: gợi ý sản phẩm (datalist); trùng tên (bỏ khoảng trắng thừa, không phân biệt hoa thường) thì điền ĐVT, giá, thuế; không có thì khi lưu đơn tạo sản phẩm mới. Các dòng cùng tên trong một đơn dùng chung một sản phẩm (chỉ tạo một lần).
- Sản phẩm có lựa chọn "Đơn giá đã gồm VAT", mặc định theo Cài đặt thanh toán; sản phẩm cũ giữ gồm VAT.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD database/migrations/081-product-price-includes-tax.sql
- ADD database/scripts/149-verify-product-price-includes-tax.sql
- ADD database/scripts/150-rollback-product-price-includes-tax.sql
- MODIFY src/TACustomerPortal.Web/Services/ProductStore.cs
- MODIFY src/TACustomerPortal.Web/Models/ProductModels.cs
- MODIFY src/TACustomerPortal.Web/Controllers/ProductsController.cs
- MODIFY src/TACustomerPortal.Web/Controllers/OrdersController.cs
- MODIFY src/TACustomerPortal.Web/Views/Products/Edit.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Products/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Orders/Create.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerProductsTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: database/migrations/081-product-price-includes-tax.sql
- Thứ tự chạy: sau 080; chạy trước khi deploy TACustomerPortal.Web (ProductStore đọc cột mới)
- Preflight / Verify / Rollback: 149-verify-product-price-includes-tax.sql / 150-rollback-product-price-includes-tax.sql
- Execution: EXECUTED 2026-12-01 05:55:23Z (dry-run PASS, gates PASS, VERIFY_STATUS=PASS)

## Test và kết quả
- TACustomerPortal.Tests: 967 pass.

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
- Sản phẩm tạo tự động lấy tên, ĐVT, giá, thuế và kiểu giá (gồm/chưa VAT) của dòng đầu tiên mang tên đó.
- Không gộp các dòng trùng tên trong một đơn (có thể cố ý khác giá); chỉ dùng chung sản phẩm.
