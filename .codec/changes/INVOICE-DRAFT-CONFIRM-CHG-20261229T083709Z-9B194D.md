# Change INVOICE-DRAFT-CONFIRM-CHG-20261229T083709Z-9B194D

- Feature ID: `INVOICE-DRAFT-CONFIRM`
- Change ID: `INVOICE-DRAFT-CONFIRM-CHG-20261229T083709Z-9B194D`
- Created UTC: 2026-12-29T08:37:09.022643+00:00
- Tiêu đề: Xuat hoa don nhap truoc khi thanh toan va sao chep link gui khach
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-29: trang chi tiết đơn thêm nút "Xuất hóa đơn nháp" và nút sao chép link hóa đơn nháp gửi khách xem.
- Bản nháp xem trước (InvoiceBuyerCheck = PREVIEW): tạo được khi đơn chưa thanh toán, hoặc đã thanh toán nhưng đặt không xuất hóa đơn. Chưa ký, không gửi cơ quan thuế, không gửi Zalo/email, không có hạn 2 ngày.
- Operator 2026-12-29 (lần 2): chỉ một nút trên trang đơn; bấm là tạo/cập nhật bản nháp rồi mở trang xem ở tab mới, trang đó có nút tải PDF và sao chép link.
- Operator 2026-12-29 (lần 3): trang xem nháp /pay/<token>/invoice chỉ có hóa đơn, không QR/tài khoản/nút chuyển khoản, ảnh xem trước link cũng không dùng thẻ QR; việc chuyển khoản đi qua QR gửi Zalo (trang /pay/<token> giữ nguyên).
- Bấm lại thì cập nhật cùng bản nháp; sửa đơn hoặc người mua đổi MST cũng cập nhật theo; hủy đơn thì hủy bản nháp.
- Link /pay/<token>/invoice mở không cần đăng nhập, người mua chỉ xem (không có nút xác nhận).
- Thanh toán đủ: worker xuất hóa đơn theo lựa chọn của đơn, dùng cùng khóa nên bản nháp thành hóa đơn, không sinh hóa đơn thứ hai.
- Chỉ SoftDreams EasyInvoice; nhà cung cấp qua đối tác không ký đè được bản nháp nên nút bị mờ kèm lý do.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TAPortal.Integrations/Tingee/OrderInvoices.cs`, `SqlOrderInvoiceStore.cs`
- MODIFY `src/TACustomerPortal.Web/Controllers/OrdersController.cs`, `PayController.cs`, `Services/PayInvoiceView.cs`, `Services/OrderPageStore.cs`, `Models/OrderTimeline.cs`, `Views/Orders/Details.cshtml`, `Views/Pay/Index.cshtml`, `wwwroot/js/customer.js`
- MODIFY `tests/TACustomerPortal.Tests/SafeInvoiceDraftConfirmTests.cs`, `SafeCustomerEInvoiceTests.cs`, `SafeCustomerPayPageTests.cs`

- Lần 3: ADD `Views/Pay/Draft.cshtml`, `Views/Pay/_InvoiceViewer.cshtml`; MODIFY `Views/Pay/Index.cshtml`, `PayController.cs`, `OrdersController.cs`, `wwwroot/css/customer.css`, `SafeInvoiceDraftConfirmTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Không có migration: InvoiceBuyerCheck varchar(10) không có CHECK constraint.
- Execution: NOT_REQUIRED

## Test và kết quả
- Build Release 0 lỗi; Safe tests 1206/1206 PASS (4 test mới); test_codec OK.
- SQL mới của SqlOrderInvoiceStore chạy trên LocalDB tạm (đã xóa): giữ chỗ, tiền về giữa lúc tạo nháp, worker nhận lại, hủy nháp đều đúng.
- Chưa tạo bản nháp thật trên EasyInvoice (NOT_VERIFIED).

## Publish
- Project: TAPortal.Webhooks, TACustomerPortal.Web, TAPortal.Web
- Trạng thái: DEPLOYED 2026-12-29 ~09:02Z, source 5d977a3f (operator đồng ý 2026-12-29)
- Artifact SHA256: webhooks cd74baf475de8fe4c78773713e410a5166a814b2d126669c31fdbef042d58d41; invoice 1849181e2944a4a09192e63b0452b379849e361dd0fe4f00528c0223a83c8e73; portal 70bdaf1e3631bc5fd17fec007367399df7bdf6fda813090ef29442d3cbe16748
- Smoke test: health HTTP 200 cả 3
- Lần 3: invoice DEPLOYED 2026-12-29 09:24Z, source 37aaee46 (operator đồng ý), artifact f417c63cbf16ce79ea1c697048e1ab6d41238ffa6ab7ee2c7a81b7971055418d, backup invoice-20261229-162450, health HTTP 200

## Git
- Branch: feature/draft-invoice-link
- Commit SHA: bede5f6c, 5d977a3f, 37aaee46
- PR:
- Merge: MERGED vào main (fast-forward, operator đồng ý 2026-12-29)
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
