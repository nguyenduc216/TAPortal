# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T071022Z-472381

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T071022Z-472381`
- Created UTC: 2026-11-30T07:10:22.201947+00:00
- Tiêu đề: Tong quan bo the Sap ra mat, liet ke dich vu dang chay
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: trang Tổng quan còn 3 thẻ Sắp ra mắt (Đối soát, Hóa đơn điện tử, Zalo OA) trong khi các tính năng đã chạy. Thay bằng 8 thẻ dịch vụ đang chạy, mỗi thẻ mở trang tương ứng. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Dashboard/Index.cshtml
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- Test mới OverviewLinksEveryLiveServiceAndNothingIsComingSoon; payments 50/50 pass.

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
