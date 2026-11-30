# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T164207Z-92CCB8

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T164207Z-92CCB8`
- Created UTC: 2026-11-30T16:42:07.262999+00:00
- Tiêu đề: Standee account box and Tien ve push
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: khối thông tin tài khoản trên standee gọn đẹp hơn (khung bo góc, nhãn trái - giá trị phải, VA nổi bật); thông báo đẩy khi có tiền về: mọi giao dịch tiền vào (cả không ghi mã đơn, ví dụ quét standee) có tiêu đề "Tiền về +X ₫". Deploy invoice + webhooks. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Banks/Standee.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY src/TAPortal.Integrations/Notifications/CustomerPush.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPushTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeBankStandeeTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 927 pass; trang mẫu khối tài khoản hiển thị đúng.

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
