# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T021827Z-8D97D1

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T021827Z-8D97D1`
- Created UTC: 2026-11-30T02:18:27.544991+00:00
- Tiêu đề: Sua loi luu don hang bi tu choi 400
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: lưu đơn hàng xong thì mất thông tin, đơn không được lưu. Nguyên nhân: form tạo/sửa đơn dùng chung (A60944) đổi sang action="..." thô nên form tag helper không thêm antiforgery token; POST /Orders/Create bị 400 trống, ta-shell không swap được nên tải lại trang trống. IIS log 2026-11-30 00:50-00:51 có 2 POST 400. Sửa: dùng asp-action/asp-route-id. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Orders/Create.cshtml
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- Test mới kiểm token nằm trong form đơn (tạo và sửa): đỏ khi bỏ bản sửa, xanh khi có. Safe 876/876 pass.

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
