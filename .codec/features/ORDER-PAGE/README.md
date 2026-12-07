# Feature: ORDER-PAGE

- Feature ID: `ORDER-PAGE`
- Tên: Lịch sử đơn: khoảng cách + tìm kiếm; phiếu đề nghị: số tài khoản gốc và số VA
- Mục tiêu: các chỉnh sửa nhỏ trang chi tiết đơn hàng và phiếu đề nghị thanh toán (app Hóa đơn tự động) theo yêu cầu operator.
- Phạm vi / ngoài phạm vi: `Views/Orders/*`, `Services/PaymentRequests.cs`, CSS/JS khách; không đổi schema.
- Kiến trúc / bảng liên quan: lịch sử từ `dbo.CustomerOrderEvents` (OrderHistory.Build); phiếu từ `PaymentRequestData`.
- Các phụ thuộc: SERVICE-PACKAGES (GĐ7 mẫu phiếu đề nghị).
- Trạng thái: ACTIVE

## Change history

| Change ID | Ngày UTC | Nội dung | Commit SHA | Migration | Publish | Merge |
|---|---|---|---|---|---|---|
| `ORDER-PAGE-CHG-20261207T142035Z-E918EA` | 2026-12-07 | Lịch sử đơn: khoảng cách + tìm kiếm; phiếu đề nghị: số tài khoản gốc và số VA | 1ef1e26 | NOT_APPLICABLE | DEPLOYED invoice | MERGED |
