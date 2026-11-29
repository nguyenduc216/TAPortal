# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261129T060915Z-A60944

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261129T060915Z-A60944`
- Created UTC: 2026-11-29T06:09:15.497108+00:00
- Tiêu đề: Orders: save first then Create QR as its own step; prices before or including VAT per order with a company default
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator (2026-11-29), app Hóa đơn tự động:
1. Tạo đơn hàng chỉ tạo và lưu đơn; tạo QR là nút riêng. Sau khi có QR thì không sửa đơn nữa (QR mang số tiền).
2. Đơn giá: hiện luôn coi là đã gồm VAT. Cần ô tích trên từng đơn (đầu danh sách hàng hóa), mặc định CHƯA gồm VAT; và cài đặt mặc định cho từng doanh nghiệp, đơn vẫn đổi riêng được.

Quyết định:
- POST Orders/Create chỉ lưu đơn DRAFT, không gọi QR. Trang đơn đã có sẵn ô "Tạo QR thanh toán" cho đơn nháp (IssueQr).
- Sửa đơn (GET/POST Orders/Edit) chỉ khi đơn DRAFT, chưa có QR, chưa nhận tiền và không nằm trong phiếu thu đang mở. SQL UpdateDraftOrderAsync kiểm lại điều kiện trong cùng câu UPDATE.
- Ô "Đơn giá đã gồm VAT" trên form đơn; tiêu đề cột và tổng tiền tính lại khi đổi; dòng lấy từ sản phẩm (giá danh mục gồm VAT) đổi theo giá trước VAT khi bỏ tích (OrderMath.ShownBeforeTax).
- Cài đặt thanh toán: "Đơn giá trên đơn hàng mới" Chưa gồm VAT (mặc định) / Đã gồm VAT.
- Migration 073: CustomerPaymentSettings.PricesIncludeTaxDefault (bit, mặc định 0) và CustomerOrders.PricesIncludeTax (bit NULL; NULL = đơn cũ, nhập gồm VAT) để sửa đơn hiện lại đúng cách nhập.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/073-order-prices-include-tax.sql`, `database/scripts/133-verify-order-prices-include-tax.sql`, `database/scripts/134-rollback-order-prices-include-tax.sql`
- MODIFY `src/TACustomerPortal.Web/Services/PaymentStore.cs` (PricesIncludeTax, UpdateDraftOrderAsync, ProductId của dòng), `Services/OrderPayments.cs` (ShownBeforeTax)
- MODIFY `src/TACustomerPortal.Web/Controllers/OrdersController.cs` (Create chỉ lưu, Edit), `Controllers/PaymentSettingsController.cs`, `Models/PaymentModels.cs`
- MODIFY `src/TACustomerPortal.Web/Views/Orders/Create.cshtml`, `Views/Orders/Details.cshtml`, `Views/PaymentSettings/Index.cshtml`, `wwwroot/js/customer.js`, `wwwroot/css/customer.css`
- MODIFY `tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs`, `SafeCustomerProductsTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: `database/migrations/073-order-prices-include-tax.sql`
- Thứ tự chạy: sau 071 (072 là script dữ liệu một lần, không có trong git)
- Preflight / Verify / Rollback: `133-verify-order-prices-include-tax.sql` / `134-rollback-order-prices-include-tax.sql`. Thêm 2 cột, không đổi dòng nào.
- Execution: EXECUTED 2026-11-29 06:28:57Z qua `Invoke-TAMigrations.ps1 -Plan "073:133:134"` tại HEAD 4d79c0d. Pre-check NOT_APPLIED; dry-run afterMigration=PASS, afterRollback=NOT_APPLIED, trancount 0; backup: dùng bản full gần nhất (942 phút); gates PASS; real run VERIFY_STATUS=PASS. Log: `.codec/reports/CUSTOMER-PORTAL-FOUNDATION-CHG-20261129T060915Z-A60944-migrations-20261129T062601Z.log`.

## Test và kết quả
- Safe tests 876 PASS. Test mới: ADraftOrderIsEditedUntilItsQrIsCreated, PricesAreBeforeVatByDefaultAndTheCompanyDefaultCanIncludeVat. 5 test cũ đổi sang luồng lưu đơn rồi bấm Tạo QR.
- Thử JS trên trang mẫu: 2.000.000 ₫ VAT 10% chưa gồm VAT → 2.200.000 ₫, tích gồm VAT → 2.000.000 ₫; dòng sản phẩm giá danh mục 2.200.000 ₫ hiện 2.000.000 ₫ khi bỏ tích.

## Publish
- Project: TACustomerPortal.Web
- Destination (chỉ từ config): invoice (TA.Invoice)
- Trạng thái: DEPLOYED 2026-11-29 06:31Z, source commit 4d79c0d, `Deploy-TARemote.ps1 -Target invoice -MigrationsApplied`, backup `C:\TADeploy\backups\invoice-20261129-133146`
- Artifact SHA256: 34364a8b15339c9fc8b48b18e5cb34bf296e6dd3ece9614a5651f691b59f6458
- Smoke test: health HTTP 200

## Git
- Branch: feature/order-details-popups
- Commit SHA: 4d79c0d
- PR:
- Merge: fast-forward vào main
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Mặc định mới là chưa gồm VAT cho mọi doanh nghiệp; doanh nghiệp quen nhập giá gồm VAT cần đổi trong Cài đặt thanh toán.
- Đơn cũ (trước 073) được coi là nhập gồm VAT khi sửa (chỉ đơn nháp sửa được).
- Chưa bấm thử trên giao diện thật.
