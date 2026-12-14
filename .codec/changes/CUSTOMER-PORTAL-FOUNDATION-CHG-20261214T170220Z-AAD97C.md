# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261214T170220Z-AAD97C

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261214T170220Z-AAD97C`
- Created UTC: 2026-12-14T17:02:20.497267+00:00
- Tiêu đề: Thu gon the Hieu qua kinh doanh tren Tong quan
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-15: các thẻ Hiệu quả kinh doanh trên Tổng quan chiếm quá nhiều diện tích, làm nhỏ gọn lại. 10 thẻ gộp vào một lưới thẻ nhỏ (5 thẻ/hàng trên màn hình rộng, tự xuống hàng trên màn hình vừa, 2 thẻ/hàng trên điện thoại), chữ và icon nhỏ hơn, gợi ý 1 dòng (đầy đủ khi rê chuột). Không đổi số liệu.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Dashboard/_BusinessStats.cshtml, wwwroot/css/customer.css, wwwroot/js/customer.js

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_EXECUTED

## Test và kết quả
- Release build 0 lỗi; Safe tests 1192/1192 PASS. Không có migration. Deploy invoice.

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch: feature/legal-compliance
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại

## Deploy
- DEPLOYED invoice 4068970d lúc 2026-12-14 17:04Z, artifact d68d4169fcd5156ecd1dffd431e789311c14beac57ed77bd4dcb8fadcf240aee, health 200; customer.css có cp-biz-kpis.
