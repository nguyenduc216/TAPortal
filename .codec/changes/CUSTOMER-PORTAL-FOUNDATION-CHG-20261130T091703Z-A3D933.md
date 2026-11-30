# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T091703Z-A3D933

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T091703Z-A3D933`
- Created UTC: 2026-11-30T09:17:03.192197+00:00
- Tiêu đề: Trang thanh toan sao chep ma don va so VA, noi dung khong rot dong
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: trang thanh toán thêm nút sao chép cho mã đơn hàng (mã phiếu thu) và số tài khoản VA; nội dung chuyển khoản bị rớt dòng: giá trị có nút sao chép giữ trên một dòng. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Pay/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Pay/Collection.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPayPageTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- PayPage + Collection 14/14 pass; trang mẫu 360px: mọi giá trị có nút sao chép trên một dòng.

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
