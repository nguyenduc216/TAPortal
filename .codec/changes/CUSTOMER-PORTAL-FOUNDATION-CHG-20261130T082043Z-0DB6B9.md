# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T082043Z-0DB6B9

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T082043Z-0DB6B9`
- Created UTC: 2026-11-30T08:20:43.867984+00:00
- Tiêu đề: Tien do don: dong trang thai truoc, bo so tien
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: bước Tạo đơn hàng trên tiến độ đơn: dòng trạng thái lên trước dòng thời gian, bỏ số tiền. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Models/OrderTimeline.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerEInvoiceTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- Payments + EInvoice 81/81 pass.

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
