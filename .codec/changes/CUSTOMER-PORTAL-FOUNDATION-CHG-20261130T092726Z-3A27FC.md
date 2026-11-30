# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T092726Z-3A27FC

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T092726Z-3A27FC`
- Created UTC: 2026-11-30T09:27:26.343003+00:00
- Tiêu đề: Trang thanh toan bo sao chep so tai khoan goc khi tra vao VA
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: bỏ nút sao chép ở số tài khoản gốc vì muốn khách chuyển khoản qua tài khoản VA. Khi QR trả vào VA, số tài khoản gốc chỉ hiển thị; số VA có nút sao chép. Tài khoản thường (không VA) giữ nguyên. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Pay/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Pay/Collection.cshtml
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPayPageTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- PayPage + Collection 14/14 pass.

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
- Ngày 2026-11-12 đã ghi nhận ngân hàng từ chối chuyển khoản gõ tay vào VA (không tìm thấy tài khoản); cần operator thử chuyển tay vào VA.
