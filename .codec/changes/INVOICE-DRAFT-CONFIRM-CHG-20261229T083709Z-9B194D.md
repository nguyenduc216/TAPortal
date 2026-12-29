# Change INVOICE-DRAFT-CONFIRM-CHG-20261229T083709Z-9B194D

- Feature ID: `INVOICE-DRAFT-CONFIRM`
- Change ID: `INVOICE-DRAFT-CONFIRM-CHG-20261229T083709Z-9B194D`
- Created UTC: 2026-12-29T08:37:09.022643+00:00
- Tiêu đề: Xuat hoa don nhap truoc khi thanh toan va sao chep link gui khach
- Trạng thái: TESTED

## Yêu cầu và phạm vi
Operator 2026-12-29: trang chi tiết đơn thêm nút "Xuất hóa đơn nháp" và nút sao chép link hóa đơn nháp gửi khách xem.
- Bản nháp xem trước (InvoiceBuyerCheck = PREVIEW): tạo được khi đơn chưa thanh toán, hoặc đã thanh toán nhưng đặt không xuất hóa đơn. Chưa ký, không gửi cơ quan thuế, không gửi Zalo/email, không có hạn 2 ngày.
- Operator 2026-12-29 (lần 2): chỉ một nút trên trang đơn; bấm là tạo/cập nhật bản nháp rồi mở trang xem ở tab mới, trang đó có nút tải PDF và sao chép link.
- Bấm lại thì cập nhật cùng bản nháp; sửa đơn hoặc người mua đổi MST cũng cập nhật theo; hủy đơn thì hủy bản nháp.
- Link /pay/<token>/invoice mở không cần đăng nhập, người mua chỉ xem (không có nút xác nhận).
- Thanh toán đủ: worker xuất hóa đơn theo lựa chọn của đơn, dùng cùng khóa nên bản nháp thành hóa đơn, không sinh hóa đơn thứ hai.
- Chỉ SoftDreams EasyInvoice; nhà cung cấp qua đối tác không ký đè được bản nháp nên nút bị mờ kèm lý do.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TAPortal.Integrations/Tingee/OrderInvoices.cs`, `SqlOrderInvoiceStore.cs`
- MODIFY `src/TACustomerPortal.Web/Controllers/OrdersController.cs`, `PayController.cs`, `Services/PayInvoiceView.cs`, `Services/OrderPageStore.cs`, `Models/OrderTimeline.cs`, `Views/Orders/Details.cshtml`, `Views/Pay/Index.cshtml`, `wwwroot/js/customer.js`
- MODIFY `tests/TACustomerPortal.Tests/SafeInvoiceDraftConfirmTests.cs`, `SafeCustomerEInvoiceTests.cs`, `SafeCustomerPayPageTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Không có migration: InvoiceBuyerCheck varchar(10) không có CHECK constraint.
- Execution: NOT_REQUIRED

## Test và kết quả
- Build Release 0 lỗi; Safe tests 1206/1206 PASS (4 test mới); test_codec OK.
- SQL mới của SqlOrderInvoiceStore chạy trên LocalDB tạm (đã xóa): giữ chỗ, tiền về giữa lúc tạo nháp, worker nhận lại, hủy nháp đều đúng.
- Chưa tạo bản nháp thật trên EasyInvoice (NOT_VERIFIED).

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch: feature/draft-invoice-link
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
