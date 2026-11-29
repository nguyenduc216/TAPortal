# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261129T170834Z-B6C719

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261129T170834Z-B6C719`
- Created UTC: 2026-11-29T17:08:34.418726+00:00
- Tiêu đề: Danh sach chon co o tim kiem tu dong
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: mọi combobox/listbox trên app hóa đơn tự có ô tìm kiếm (danh sách khách hàng dài). Mọi <select> chọn một giá trị mở danh sách có ô tìm, bỏ dấu khi so; <select> gốc vẫn giữ giá trị. Màn hình cảm ứng giữ picker của điện thoại. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- Trang mẫu tĩnh: tìm 'ninh van' ra đúng khách, Enter chọn, sự kiện change chạy; select trong dialog showModal chạy.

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
