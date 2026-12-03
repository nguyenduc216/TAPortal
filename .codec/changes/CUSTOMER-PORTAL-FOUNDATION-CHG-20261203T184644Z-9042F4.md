# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T184644Z-9042F4

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T184644Z-9042F4`
- Tiêu đề: Trang bán hàng: dấu tích Xuất hóa đơn điện tử (tích = xuất, không tích = nháp + ghi chú, lịch sử)
- Trạng thái: DONE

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

## Deploy (2026-12-04, source commit f2b1cf4)
| Target | Artifact SHA256 | Package SHA256 | Kết quả |
|---|---|---|---|
| portal | f832c34c2b82c6c1f4b684e8e16450308350d1e818e6df7840137d6d2f7da71b | AFEFFA25A8F82918FB2521CBAB11E408F9BDE00FE61F41679860B0C63FAEBF1E | DEPLOYED |
| invoice | 5b3c70b29edd06f88981393afc6deb0686874331b0b11c8a85d6bd80935f512c | 1CC780F5D53B8538FCA7A8DEB2AF6149346D6523B4395C6EEE828918145A4953 | DEPLOYED |
| webhooks | 47407a9a9849edfee669f1b62f32b00a31c0e49f7c02c66071a6f50dacb678b6 | B299B2627751180C559DD5AA4E58131FDF8B8E13D9B429D4AFC9F8D2CE81C465 | DEPLOYED |
- Trang bán hàng thật: ô "Xuất hóa đơn điện tử" có, mặc định đã tích, nằm trong form. Chưa đặt đơn thật (tránh tạo đơn).
