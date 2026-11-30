# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T083220Z-F38EAF

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T083220Z-F38EAF`
- Created UTC: 2026-11-30T08:32:20.062116+00:00
- Tiêu đề: Trang thanh toan va anh QR them so tai khoan VA
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: ảnh mã QR (và trang thanh toán) bổ sung số tài khoản VA dưới tài khoản gốc. Áp dụng cho trang đơn và trang phiếu thu khi QR trả vào VA (QrOnly). Không migration.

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
- SafeCustomerPayPageTests + Collection 14/14 pass.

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
