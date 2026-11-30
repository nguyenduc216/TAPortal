# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T045516Z-21DC97

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T045516Z-21DC97`
- Created UTC: 2026-11-30T04:55:16.865540+00:00
- Tiêu đề: Buoc tao don chi xong khi da tao QR
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: bước Tạo đơn hàng trên tiến độ chỉ xanh khi đã tạo QR / link thanh toán; đơn đã lưu chưa có QR là xám (Đã lưu, chưa tạo QR), đơn hủy trước khi tạo QR là vàng. Không migration.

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
- Payments + EInvoice 79/79 pass, thêm kiểm tra đơn nháp.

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
