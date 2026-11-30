# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T134219Z-4702A1

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T134219Z-4702A1`
- Created UTC: 2026-11-30T13:42:19.767564+00:00
- Tiêu đề: Send the order QR as a picture
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: Zalo chỉ nhận diện QR để chuyển khoản từ ảnh, không từ link mở trong Zalo. Trang chi tiết đơn (QR còn hiệu lực) thêm khu "Gửi ảnh QR cho khách": Sao chép ảnh (clipboard PNG), Gửi ảnh (menu chia sẻ trên điện thoại), Tải ảnh, Sao chép link ảnh. Link ảnh mới: GET /pay/{token}/qr.png (ẩn danh, rate limit pay, chỉ trả khi đơn đang chờ/thanh toán một phần, 404 khi đã trả/hủy/hết hạn; ảnh QR trần). Ảnh QR (trang thanh toán và đơn hàng, vẽ ở trình duyệt, hàm dùng chung cpQrCanvas) thêm thứ tự: tên doanh nghiệp, Kính gửi: <khách>, YÊU CẦU THANH TOÁN, nội dung. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TAPortal.Integrations/QrImage.cs
- MODIFY src/TACustomerPortal.Web/Controllers/PayController.cs
- MODIFY src/TACustomerPortal.Web/Views/Orders/Details.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Pay/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Pay/Collection.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Pay/_PayScripts.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPayPageTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeReleaseRegressionTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 909 pass; endpoint ẩn danh mới Pay.QrPng:GET đã thêm vào danh sách được duyệt; ảnh mẫu vẽ đúng bố cục.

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
- Sao chép ảnh vào clipboard cần trình duyệt hỗ trợ ClipboardItem (Chrome/Edge/Safari mới); không hỗ trợ thì tự tải ảnh về.
- Link ảnh dán vào Zalo hiện như link; Zalo có nhận diện QR từ link ảnh hay không chưa kiểm.
