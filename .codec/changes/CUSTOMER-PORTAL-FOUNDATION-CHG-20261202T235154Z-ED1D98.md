# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T235154Z-ED1D98

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T235154Z-ED1D98`
- Created UTC: 2026-12-02T23:51:54.955453+00:00
- Tiêu đề: Sản phẩm: ô bật trang bán hàng trên tiêu đề QR; Zalo OA của T.A lấy sản phẩm đã bật trang bán
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-03: ô "Hiện trong lựa chọn của Zalo OA" trên form sản phẩm không hợp lý vì hệ thống dùng cho nhiều đơn vị.
- Ô tích đặt ngay trên tiêu đề "QR và trang bán hàng": chỉ khi tích, sản phẩm mới có link trang bán hàng và QR nội bộ; không tích thì không có (trang /sp/{token} trả 404).
- Lựa chọn bước 2 của Zalo OA của T.A = sản phẩm của tài khoản T.A trên Hóa đơn tự động (mã số thuế dùng chung OA) có tích trang bán hàng.
- Bỏ tích giữ nguyên token: tích lại mở lại đúng link cũ.
- One-off dữ liệu "093-ta-package-products" (verify 173, rollback 174, chạy từ working tree rồi xóa): tạo 3 sản phẩm gói của T.A, EXECUTED 2026-12-02T23:41Z, không commit. Cùng lúc phiên SERVICE-PACKAGES đã commit migration 093/173/174 (sổ sử dụng) trên main; không trùng file vì one-off không vào git.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD database/migrations/094-product-sale-page-switch.sql, database/scripts/175-verify-product-sale-page-switch.sql, database/scripts/176-rollback-product-sale-page-switch.sql
- MODIFY src/TACustomerPortal.Web/{Controllers/ProductsController.cs, Models/ProductModels.cs, Services/ProductStore.cs, Views/Products/Edit.cshtml, wwwroot/css/customer.css, wwwroot/js/customer.js}
- MODIFY src/TAPortal.Integrations/Notifications/ZaloOaChat.cs (menu lọc SalePageOn)
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerProductsTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script: database/migrations/094-product-sale-page-switch.sql (thêm cột CustomerProducts.SalePageOn bit NOT NULL default 0)
- Thứ tự chạy: sau 092 (093 giữ chỗ)
- Preflight / Verify / Rollback: 175 / 175 / 176. Cột ShowOnZaloOa (092) không còn được đọc.
- Execution: EXECUTED 2026-12-03T00:00:32Z (pre-check NOT_APPLIED, dry-run PASS/NOT_APPLIED, gates PASS 1012 Safe, real run PASS)

## Test và kết quả
- dotnet test TACustomerPortal.Tests Release: 1013 passed, 0 failed.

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
- One-off dữ liệu 095 (verify 177, rollback 178): bật trang bán hàng cho 3 sản phẩm gói của T.A; EXECUTED 2026-12-03T00:10:12Z, không commit, số giữ chỗ.
- Deploy 5474ebc: invoice, webhooks, portal DEPLOYED 2026-12-03T00:08Z, health 200 (artifact invoice f2b29d45…, webhooks 18aaf038…, portal f5c599a5…).
- Cột ShowOnZaloOa (092) không còn được đọc; có thể xóa ở migration sau.
