# Change TINGEE-INTEGRATION-CHG-20261207T142719Z-E02EF5

- Feature ID: `TINGEE-INTEGRATION`
- Change ID: `TINGEE-INTEGRATION-CHG-20261207T142719Z-E02EF5`
- Created UTC: 2026-12-07T14:27:19.609747+00:00
- Tiêu đề: Hủy đơn bắt buộc lý do; QR chỉ gửi Zalo khi bấm nút, nút xanh khi đã gửi; tìm kiếm lịch sử đơn
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-07 (trang chi tiết đơn hàng, Hóa đơn tự động):
1. "Hủy đơn hàng phải nhập lý do": nút Hủy đơn mở hộp thoại, lý do bắt buộc (tối đa 500 ký tự), server từ chối nếu trống; lý do lưu vào lịch sử đơn (`CustomerOrderEvents.Content` của CANCELLED, hiện "Lý do: …").
2. "tạo QR là đã gửi zalo OA rồi, tôi cần gửi khi bấm gửi zalo": bỏ bước tự gửi QR đơn mới trong vòng lặp nền `ZaloOaChat.ProcessAsync` (`SendNewOrdersAsync`, kể cả khi khách nhắn lại mở cửa sổ 7 ngày). Vẫn giữ: khách tự nhắn mã đơn thì OA trả QR; khách vừa liên kết số điện thoại thì nhận QR các đơn đang chờ (nhãn mới "Tự động gửi khi khách liên kết Zalo"); trang bán hàng /sp do khách tự đặt; thu định kỳ do người bán bấm.
3. "bấm gửi thì button ra màu xanh lá, các lần sau có thể bấm gửi lại": nút "Gửi QR qua Zalo" thành xanh lá "Đã gửi Zalo · Gửi lại" kèm giờ gửi khi QR hiện tại đã gửi thành công (OA chat hoặc ZNS); bấm lại hỏi xác nhận rồi gửi lại. Tạo QR mới thì nút về lại màu xanh dương (QR mới chưa gửi).
4. Lịch sử đơn hàng: cách khung bên dưới 14px; thêm ô tìm theo nội dung (tiêu đề, người làm, chi tiết, nội dung tin đã gửi; bỏ dấu, không phân biệt hoa thường; khớp trong nội dung tin thì tự mở nội dung đó).
- Ngoài phạm vi: hủy phiếu thu gộp, hủy yêu cầu mua gói (vẫn confirm như cũ).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TAPortal.Integrations/Notifications/ZaloOaChat.cs` (bỏ SendNewOrdersAsync khỏi ProcessAsync; đổi nhãn gửi khi liên kết)
- MODIFY `src/TACustomerPortal.Web/Controllers/OrdersController.cs` (Cancel nhận và kiểm lý do; Details tính ZaloSentAt)
- MODIFY `src/TACustomerPortal.Web/Services/OrderPayments.cs` (CancelAsync ghi lý do vào lịch sử)
- MODIFY `src/TACustomerPortal.Web/Models/OrderHistory.cs` (hiện lý do hủy; `ZaloQrSentAt`)
- MODIFY `src/TACustomerPortal.Web/Views/Orders/Details.cshtml`, `Views/Orders/_OrderHistory.cshtml`, `wwwroot/css/customer.css`, `wwwroot/js/customer.js`
- ADD `tests/TACustomerPortal.Tests/SafeOrderZaloSendAndCancelTests.cs`
- MODIFY `tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs` (hủy đơn qua HTTP: thiếu lý do bị chặn, lý do được lưu), `tests/TACustomerPortal.Tests/SafeZaloOaChatTests.cs` (đơn mới không tự gửi)

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE (không có migration; lý do dùng cột Content sẵn có)

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi
- Safe tests: 1160/1160 PASS
- Kiểm tra giao diện bằng trang mẫu dùng customer.css/js thật (Edge headless): khoảng cách lịch sử 14px, tìm kiếm bỏ dấu đúng, nút đã gửi màu xanh lá, khổ 360px không tràn ngang.

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch: feature/order-zalo-send
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Từ bản này người bán phải tự bấm "Gửi QR qua Zalo"; đơn tạo trước khi deploy mà chưa gửi cũng không còn tự gửi.
- Gửi khi khách liên kết số điện thoại vẫn tự động (khách chủ động); nếu operator muốn bỏ luôn thì bỏ lời gọi SendOrdersAsync trong PortalLinkAsync/VerifyCheckAsync.
