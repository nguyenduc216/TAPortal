# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T182804Z-EA3599

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T182804Z-EA3599`
- Created UTC: 2026-11-30T18:28:04.862780+00:00
- Tiêu đề: QR card link preview for Zalo with expiry state
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-12-01: Zalo hiện nút "Chuyển khoản" cho ảnh có VietQR; QR xuất hiện trên Zalo phải là QR mới nhất, QR hết hạn phải báo hết hạn.
- og:image của trang thanh toán = thẻ QR 1200 × 630 vẽ trên server (/pay/{token}/card.png?v=): QR bên trái, doanh nghiệp, Kính gửi, YÊU CẦU THANH TOÁN, nội dung, số tiền, nội dung CK, hạn QR bên phải.
- ?v= = mã ngắn theo QR + trạng thái: link chia sẻ trong chi tiết đơn có ?v=, mỗi QR mới là link mới, Zalo lấy ảnh mới thay ảnh lưu tạm.
- QR hết hạn / đơn đã thanh toán / đã hủy / chưa có QR: card.png và qr.png trả thẻ báo trạng thái (không có mã) thay vì 404; og:description ghi hạn QR hoặc trạng thái.
Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Services/QrPicture.cs
- MODIFY src/TACustomerPortal.Web/Controllers/PayController.cs
- MODIFY src/TACustomerPortal.Web/Controllers/OrdersController.cs
- MODIFY src/TACustomerPortal.Web/Views/Pay/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Orders/Details.cshtml
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPayPageTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeReleaseRegressionTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 939 pass; thẻ mẫu còn hạn / hết hạn vẽ đúng.

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch:
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Chưa xác nhận Zalo hiện nút Chuyển khoản trên ảnh xem trước của link (chỉ chắc với ảnh gửi trực tiếp); cần thử trên điện thoại.
- Link cũ (không có ?v=) đã gửi trước đó vẫn có thể hiện ảnh xem trước cũ do Zalo lưu tạm.
