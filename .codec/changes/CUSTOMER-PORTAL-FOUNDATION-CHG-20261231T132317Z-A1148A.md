# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261231T132317Z-A1148A

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261231T132317Z-A1148A`
- Created UTC: 2026-12-31T13:23:17.463520+00:00
- Tiêu đề: Invoice retry on temporary refusals and Telegram alert
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi

Operator (2026-12-31): sửa mã 193 của EasyInvoice bị coi là lỗi vĩnh viễn; các mã từ chối khác thử lại 3 lần rồi mới báo kết quả; báo lỗi xuất hóa đơn về Telegram của operator.

- 193 "đang được xử lý": chờ và tra lại theo Ikey như lỗi kết nối (lần đầu + 5 lần thử lại, khoảng 30 phút).
- Từ chối khác (Status 4) không rõ nguyên nhân: thử lại 3 lần (1, 2, 4 phút) rồi FAILED. Sai dữ liệu hóa đơn (có chi tiết theo Ikey), sai đăng nhập (HTTP 4xx), mẫu không khả dụng (111): FAILED ngay.
- Thời gian chờ tính từ lúc lần gửi kết thúc, không phải lúc bắt đầu.
- Kênh SYSTEM "Telegram nhóm" có thêm sự kiện INVOICE_FAILED (chat riêng cũng được): mỗi đơn và mỗi lý do báo một lần, chỉ lỗi trong 24 giờ.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)

MODIFY: src/TAPortal.Integrations (SoftDreams/EasyInvoice.cs, Tingee/OrderInvoices.cs, Notifications/*), src/TAPortal.Web/Views/NotificationSettings/Index.cshtml, tests.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: không có migration

## Test và kết quả

Build Release 0 lỗi; 1210 test Safe đạt. Câu truy vấn đơn lỗi đã chạy thử chỉ đọc trên production.

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: DEPLOYED webhooks, invoice, portal; commit 3c36c132; 2026-12-31 13:29 UTC; health 200 cả ba
- Artifact SHA256: xem .codec/reports/*A1148A-*.sha256
- Smoke test:

## Git
- Branch:
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại

- Operator tự nhập bot token và chat ID tại Portal, Cài đặt thông báo, tab Portal; chưa nhập thì chưa có tin Telegram.
