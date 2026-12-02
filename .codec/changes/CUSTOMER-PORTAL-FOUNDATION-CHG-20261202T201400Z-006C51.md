# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T201400Z-006C51

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T201400Z-006C51`
- Created UTC: 2026-12-02T20:14:00.447783+00:00
- Tiêu đề: Sản phẩm: mô tả, QR nội bộ, trang bán hàng tự tạo đơn; khách hàng không giới hạn lượt giao dịch
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-03: (1) "không giới hạn" lượt giao dịch phải cài được cho từng khách trong T.A Portal (T.A và khách có yêu cầu);
(2) phần A của kế hoạch tự trải nghiệm: sản phẩm có mô tả, QR nội bộ không trùng, trang bán hàng; khách mở trang, nhập thông tin
người mua (bắt buộc số Zalo), bấm "Tiến hành mua hàng" → tạo khách hàng của doanh nghiệp (theo số điện thoại), tạo đơn, mã QR,
gửi ảnh QR vào Zalo, mở trang thanh toán. Không giới hạn theo hạng gói (operator: "không phải cho gói tiêu chuẩn trở lên").

- dbo.Customers.UnlimitedTransactions; IServicePackageStore.IsUnlimitedAsync/SetUnlimitedAsync (có audit); T.A Portal → Khách hàng →
  Gói dịch vụ: nút Bật/Tắt không giới hạn (quyền PurchasesManage). Hóa đơn tự động: "Không giới hạn lượt GD" dưới tên tài khoản.
- Sản phẩm: Mô tả; mục "QR và trang bán hàng" (ảnh QR, tải ảnh, sao chép link, mở trang) với link https://app.hoadontudong.vn/sp/{token}.
- Trang /sp/{token} (công khai, token 32 ký tự, giới hạn tần suất): tên, giá gồm VAT, mô tả, ảnh; form người mua; một đơn mở cho cùng
  người mua + sản phẩm trong 30 phút; lịch sử đơn ghi "Khách tự đặt mua qua trang bán hàng".

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/090-product-sale-page.sql`, `database/scripts/167-verify-product-sale-page.sql`, `database/scripts/168-rollback-product-sale-page.sql`
- ADD `src/TACustomerPortal.Web/Controllers/SaleController.cs`, `Services/ProductSales.cs`, `Views/Sale/Index.cshtml`
- MODIFY Shared `ServicePackages.cs`; Integrations `OrderEventLog.cs`; Customer Portal products (store, model, controller, Edit view), layout,
  ServicePackages page/controller, OrderPayments, OrderHistory, Program.cs, customer.css; Admin `CustomerServicePackageActions.cs`, `Views/Customers/ServicePackages.cshtml`
- Tests: `SafeCustomerProductsTests` (trang bán hàng), `SafeUnlimitedAccountTests`, `SafeReleaseRegressionTests`. Safe tests 1012/1012.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: database/migrations/090-product-sale-page.sql (verify 167, rollback 168)
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: 090 EXECUTED 2026-12-02T20:35:29Z (dry-run PASS, VERIFY_STATUS=PASS).
- Dữ liệu một lần (không commit, số 091/169/170 giữ chỗ): bật UnlimitedTransactions cho T.A (MST 4020032682), EXECUTED 2026-12-02T20:41:17Z, VERIFY PASS.

## Test và kết quả

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: DEPLOYED invoice + webhooks + portal 2026-12-02 20:54 UTC, source 9a8e89d, health 200.
- Artifact SHA256:
- Smoke test:

## Git
- Branch:
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
