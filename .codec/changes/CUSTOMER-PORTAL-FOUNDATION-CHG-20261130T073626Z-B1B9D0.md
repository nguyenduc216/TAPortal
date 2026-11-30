# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T073626Z-B1B9D0

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T073626Z-B1B9D0`
- Created UTC: 2026-11-30T07:36:26.884310+00:00
- Tiêu đề: Timeline cai dat ban dau tren Tong quan va tour cho tung buoc
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: trên Tổng quan có timeline hướng dẫn khi chưa xong cài đặt đầu: thông tin doanh nghiệp (tên, logo, MST, mật khẩu lần đầu) → tài khoản ngân hàng → tài khoản hóa đơn → đơn hàng đầu tiên; bấm bước mở trang thực hiện; mỗi trang có tour tự bật lần đầu. Gộp nhánh feature/customer-tour (CHG-20261128T162525Z-DC1C92, chưa deploy trước đây) theo yêu cầu operator. Thêm tour company/password/banks, tour dashboard v2 có bước Cài đặt ban đầu. Chỉ OWNER/ADMIN thấy timeline; ẩn khi xong hết. Không migration (trạng thái đã đọc tour lưu localStorage).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD src/TACustomerPortal.Web/Models/SetupProgress.cs
- MODIFY src/TACustomerPortal.Web/Controllers/DashboardController.cs
- MODIFY src/TACustomerPortal.Web/Views/Dashboard/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Profile/Company.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Banks/Index.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Account/ChangePassword.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/js/cp-tour.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerTourTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- SafeCustomer 197/197 pass (test mới OverviewShowsTheFirstSetupUntilEveryStepIsDone, tour company/password/banks). Trang mẫu xem 1280px và 375px.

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
