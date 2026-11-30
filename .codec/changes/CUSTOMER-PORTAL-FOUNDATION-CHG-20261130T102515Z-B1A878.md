# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T102515Z-B1A878

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T102515Z-B1A878`
- Created UTC: 2026-11-30T10:25:15.030508+00:00
- Tiêu đề: Trang thanh toan co huong dan su dung cac buoc chuyen khoan
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: trang thanh toán (đơn và phiếu thu) có chữ Hướng dẫn sử dụng; bấm vào hiện các bước chuyển khoản theo kiểu tour như app: mở danh sách ngân hàng, (ngân hàng điền sẵn), tải ảnh mã QR, chọn ngân hàng, quét QR từ ảnh, kiểm tra và xác nhận. Tour pay-transfer chỉ bật khi bấm; vẽ bên trong dialog đang mở. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Pay/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Pay/Collection.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/js/cp-tour.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerTourTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- Tour + PayPage + Collection 26/26 pass; trang mẫu 375px: link mở dialog và tour, Enter qua bước, Esc chỉ đóng tour.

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
