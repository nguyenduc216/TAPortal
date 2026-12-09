# Change ORDER-CANCEL-REASON-CHG-20261209T170522Z-5A7C05

- Feature ID: `ORDER-CANCEL-REASON`
- Change ID: `ORDER-CANCEL-REASON-CHG-20261209T170522Z-5A7C05`
- Created UTC: 2026-12-09T17:05:22Z
- Tiêu đề: Hủy đơn hàng bắt buộc nhập lý do
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-10: "hủy đơn sao không thấy yêu cầu nhập lý do hủy". Nút "Hủy đơn" trên trang chi tiết đơn mở hộp thoại bắt nhập lý do (3-500 ký tự); server từ chối hủy khi không có lý do. Lý do lưu vào CustomerOrderEvents.Content của sự kiện CANCELLED (không cần migration) và hiện trong Lịch sử đơn hàng ("Lý do: ..."). Hủy tự động của thu định kỳ (trùng đơn) giữ nguyên, không có lý do.

## File thay đổi
- MODIFY `src/TACustomerPortal.Web/Controllers/OrdersController.cs` (Cancel nhận reason, bắt buộc)
- MODIFY `src/TACustomerPortal.Web/Services/OrderPayments.cs` (CancelAsync ghi reason vào lịch sử)
- MODIFY `src/TACustomerPortal.Web/Models/OrderHistory.cs` (hiện lý do)
- MODIFY `src/TACustomerPortal.Web/Views/Orders/Details.cshtml` (hộp thoại cancelDialog thay confirm())
- MODIFY `tests/TACustomerPortal.Tests/SafeOrderHistoryTests.cs`, `SafeCustomerPaymentsTests.cs`

## Migration SQL
- Không có.

## Test và kết quả
- Build TACustomerPortal.Web: 0 lỗi. Safe tests: 1171 PASS, 0 FAIL.

## Publish
- Project: TACustomerPortal.Web (target invoice)

## Deploy
- invoice 03d096a DEPLOYED 2026-12-10, health app.hoadontudong.vn 200.
