# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T184644Z-9042F4

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T184644Z-9042F4`
- Tiêu đề: Trang bán hàng: dấu tích Xuất hóa đơn điện tử (tích = xuất, không tích = nháp + ghi chú, lịch sử)
- Trạng thái: IN_PROGRESS

## Yêu cầu và phạm vi
Operator 2026-12-04: trên trang bán hàng (/sp/{token}) thêm dấu tích "có xuất hóa đơn"; khi tạo đơn dựa vào dấu tích: tích thì
xuất luôn hóa đơn, không tích thì xuất hóa đơn nháp; đơn ghi chú rõ người dùng chọn không xuất hóa đơn, lịch sử đơn cũng ghi rõ.
- Ô "Xuất hóa đơn điện tử" mặc định đã tích. Đơn tạo từ trang bán hàng luôn AutoIssueInvoice=1 với InvoiceIssueMode
  SIGNED (tích) hoặc DRAFT (không tích); bộ xuất hóa đơn sẵn có làm theo InvoiceIssueMode của đơn.
- Lịch sử đơn: sự kiện BUYER_INVOICE / BUYER_NO_INVOICE ("Người mua chọn (không) xuất hóa đơn") kèm ghi chú; trang chi tiết đơn
  hiện ghi chú đó ở dòng Hóa đơn điện tử.
- Đơn mở dùng lại trong 30 phút chỉ khi cùng lựa chọn; khác lựa chọn thì tạo đơn mới.
- Bán gói: người mua chọn không xuất hóa đơn thì tin Zalo kích hoạt gói không có dòng/nút "Xem hóa đơn".
- Không migration (dùng cột InvoiceIssueMode - migration 082, dbo.CustomerOrderEvents - migration 088).

## File thay đổi
- MODIFY src/TACustomerPortal.Web/Views/Sale/Index.cshtml, Controllers/SaleController.cs, Services/ProductSales.cs,
  Models/OrderHistory.cs, Controllers/OrdersController.cs, Views/Orders/Details.cshtml
- MODIFY src/TAPortal.Integrations/OrderEventLog.cs (BuyerWantsInvoice, BuyerNoInvoice)
- MODIFY src/TAPortal.Webhooks/PackageSales.cs (BuyerNoInvoice: không gửi link hóa đơn)
- MODIFY tests SafeCustomerProductsTests.cs, SafeCustomerPaymentsTests.cs (MemoryPaymentStore ghi sự kiện)

## Migration SQL
- NOT_APPLICABLE.

## Test và kết quả
- Build 0 lỗi; Safe* 1118/1118 đạt (thêm kiểm tra tích/không tích trong APackageSalePageAsksForTheSignInNameAndKeepsItWithTheOrder).

## Publish
- Integrations đổi ⇒ portal, invoice, webhooks qua Deploy-TARemote.ps1. Kết quả ghi bên dưới.

## Git
- Branch: feature/service-packages-accounts; merge main theo OPERATOR STANDING AUTHORIZATION.

## Rủi ro, quyết định và việc còn lại
- Chọn "xuất" mà doanh nghiệp bán chưa ký số tự động được thì hệ thống tạo nháp như trước (cơ chế sẵn có).
