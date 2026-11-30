# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T154042Z-16200C

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T154042Z-16200C`
- Created UTC: 2026-11-30T15:40:42.155673+00:00
- Tiêu đề: Nút In standee: cách đều các nút, màu xanh nhạt riêng
- Trạng thái: DEPLOYED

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
- Audit deploy: Release build 0 lỗi, Safe tests PASS. Xem trước trên production (CSS chèn tạm): các nút cách đều 8px, thẳng hàng.

## Publish
- Project: TACustomerPortal.Web
- Destination (chỉ từ config): invoice (TA.Invoice)
- Trạng thái: DEPLOYED 2026-11-30, source commit 1a59053
- Artifact SHA256: 977d80a494e9e5f69bdb024d8b714942fda70a9f384c2a74ac6014c37f0cc1e9; package AA340343C4147FA8B6555E4988671AF59E7AA8D8F79D50C0782FFE77317AE33D
- Smoke test: health HTTP 200.

## Git
- Branch: feature/bank-standee
- Commit SHA: 1a59053
- PR:
- Merge: fast-forward vào main
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
