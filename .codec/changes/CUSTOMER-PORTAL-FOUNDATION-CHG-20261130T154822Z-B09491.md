# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T154822Z-B09491

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T154822Z-B09491`
- Created UTC: 2026-11-30T15:48:22.440497+00:00
- Tiêu đề: Push offer remembered per account and standee editor polish
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30:
- "sao cứ hỏi lại liên tục, có thể lưu vào cookie hoặc tài khoản": lời mời bật thông báo đẩy chỉ hiện khi tài khoản chưa trả lời (chưa có dòng CustomerPushPreferences và chưa bật trên thiết bị nào); "Để sau" ghi vào tài khoản (AppController.PushAsked) và localStorage. Không migration (dùng bảng 076).
- Trang In standee: form giãn ra, khung tải ảnh bìa có biểu tượng thay nút chọn tệp, ô chọn màu dạng ô màu + mã, bộ màu đang chọn được đánh dấu; xem trước đổi màu ngay cả khi vào trang bằng điều hướng nhanh (sự kiện gắn trên document); ghi rõ "Số tài khoản VA" và "Số tài khoản ngân hàng".

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TAPortal.Integrations/Notifications/CustomerPush.cs
- MODIFY src/TACustomerPortal.Web/Controllers/AppController.cs
- MODIFY src/TACustomerPortal.Web/Views/Shared/_Layout.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Banks/Standee.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPushTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeBankStandeeTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 927 pass; trang mẫu form standee hiển thị đúng.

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
