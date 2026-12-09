# Feature: INVOICE-DRAFT-CONFIRM

- Feature ID: `INVOICE-DRAFT-CONFIRM`
- Tên: Hoa don nhap cho khach xac nhan truoc khi ky phat hanh
- Mục tiêu: hóa đơn nháp (tạo có chủ đích) được gửi người mua qua cùng link trang thanh toán; người mua xác nhận chính xác thì hệ thống ký phát hành và gửi lại hóa đơn chính, hoặc báo thông tin chưa đúng cho người bán.
- Phạm vi / ngoài phạm vi: trang /pay (TACustomerPortal.Web), OrderInvoicer, gửi Zalo OA/ZNS; ngoài phạm vi: tự ký sau X ngày, ký tự động với nhà cung cấp qua đối tác thanh toán.
- Kiến trúc / bảng liên quan: dbo.CustomerOrders.InvoiceBuyerCheck/InvoiceBuyerCheckAt/InvoiceBuyerNote, dbo.ZaloOaInvoiceDraftSends (migration 107), dbo.CustomerOrderEvents.
- Các phụ thuộc: chế độ xuất hóa đơn nháp (CUSTOMER-PORTAL-FOUNDATION), Zalo OA/ZNS hóa đơn (ZALO-MINI-APP), SoftDreams EasyInvoice.
- Trạng thái: ACTIVE

## Change history

| Change ID | Ngày UTC | Nội dung | Commit SHA | Migration | Publish | Merge |
|---|---|---|---|---|---|---|
| `INVOICE-DRAFT-CONFIRM-CHG-20261209T160453Z-EE4A36` | 2026-12-09 | Hoa don nhap cho khach xac nhan truoc khi ky phat hanh | 0f4e55bf | EXECUTED (107) | NOT_PUBLISHED | PENDING_APPROVAL |
