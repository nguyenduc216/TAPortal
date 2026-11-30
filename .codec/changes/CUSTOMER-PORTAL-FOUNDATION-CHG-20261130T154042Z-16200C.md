# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T154042Z-16200C

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T154042Z-16200C`
- Created UTC: 2026-11-30T15:40:42.155673+00:00
- Tiêu đề: Nút In standee: cách đều các nút, màu xanh nhạt riêng
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator (2026-11-30, ảnh chụp trang Tài khoản ngân hàng): nút "In standee" dính sát nút "Đặt mặc định" và lệch hàng; muốn màu khác.
- Cột thao tác bọc trong `.cp-row-actions` (flex, gap 8px, căn giữa dọc); nút In standee dùng biến thể mới `.cp-btn--soft` (nền xanh nhạt blue-50, viền blue-100, chữ blue-700).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TACustomerPortal.Web/Views/Banks/Index.cshtml`, `src/TACustomerPortal.Web/wwwroot/css/customer.css`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: không có
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_EXECUTED

## Test và kết quả

## Publish
- Project: TACustomerPortal.Web
- Destination (chỉ từ config): invoice (TA.Invoice)
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch: feature/bank-standee
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
