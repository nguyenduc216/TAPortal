# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T143322Z-B40538

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T143322Z-B40538`
- Created UTC: 2026-11-30T14:33:22.560265+00:00
- Tiêu đề: Installable app and web push notifications
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: thêm "Tải ứng dụng" ở app.hoadontudong.vn bên ngoài form đăng nhập và trong cài đặt (Chrome/Android: lời mời cài của trình duyệt; iOS: hướng dẫn Safari → Chia sẻ → Thêm vào MH chính), và thông báo đẩy của hệ thống khi có tiền về / có giao dịch cần xử lý.
- PWA: wwwroot/manifest.webmanifest, wwwroot/sw.js (không cache trang; chỉ push + notificationclick), icon 192/512/maskable; _Layout thêm link manifest; customer.js đăng ký /sw.js.
- _AppInstall.cshtml: trang đăng nhập (dưới thẻ đăng nhập) và cài đặt (Thông tin cá nhân, Cài đặt thông báo): Tải ứng dụng, Bật/Tắt thông báo đẩy, Gửi thử.
- AppController: PushKey, Subscribe, Unsubscribe, TestPush (mọi thành viên, theo doanh nghiệp đang đăng nhập, có antiforgery).
- TAPortal.Integrations/Notifications/CustomerPush.cs: mã hóa RFC 8291 + VAPID RFC 8292 tự viết bằng .NET, chỉ gọi máy chủ đẩy của trình duyệt (danh sách giống T.A Portal), dùng chung cặp khóa VAPID dbo.WebPushKeys (059).
- NotificationDispatcher (site webhook) gửi push khi lập kế hoạch giao dịch (cùng sự kiện PAYMENT/ATTENTION), lỗi push không chặn outbox.
- Operator bổ sung: dải gợi ý "Bật thông báo khi có tiền về?" trên Chrome khi đã đăng nhập (không cần cài app; "Để sau" ẩn 7 ngày); công tắc theo tài khoản "Nhận thông báo đẩy cho tài khoản này" (tắt = không gửi tới mọi thiết bị của tài khoản), AppController.AccountPush.
- Migration 076: bảng dbo.CustomerPushSubscriptions và dbo.CustomerPushPreferences (verify 139, rollback 140).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD database/migrations/076-web-push.sql
- ADD database/scripts/139-verify-web-push.sql
- ADD database/scripts/140-rollback-web-push.sql
- ADD src/TAPortal.Integrations/Notifications/CustomerPush.cs
- MODIFY src/TAPortal.Integrations/Notifications/NotificationService.cs
- ADD src/TACustomerPortal.Web/Controllers/AppController.cs
- ADD src/TACustomerPortal.Web/Views/Shared/_AppInstall.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Shared/_Layout.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Account/Login.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Profile/Personal.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Notifications/Index.cshtml
- ADD src/TACustomerPortal.Web/wwwroot/manifest.webmanifest
- ADD src/TACustomerPortal.Web/wwwroot/sw.js
- ADD src/TACustomerPortal.Web/wwwroot/images/app-192.png, app-512.png, app-maskable-512.png
- MODIFY src/TACustomerPortal.Web/wwwroot/js/customer.js
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- ADD tests/TACustomerPortal.Tests/SafeCustomerPushTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: database/migrations/076-web-push.sql
- Thứ tự chạy: 076:139:140 (sau 075, cần 059)
- Preflight / Verify / Rollback: scripts/139-verify-web-push.sql / scripts/140-rollback-web-push.sql
- Execution: NOT_EXECUTED

## Test và kết quả
- TACustomerPortal.Tests 921 pass; SafeCustomerPushTests: giải mã lại payload theo RFC 8291, kiểm chữ ký VAPID, từ chối endpoint lạ, site phục vụ manifest/sw.js/icon và khung Tải ứng dụng sau form đăng nhập.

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
- Deploy cả invoice và webhooks (site webhook gửi push).
- iOS chỉ nhận push khi đã thêm app vào màn hình chính (iOS 16.4+).
- Thiết bị bật thông báo khi đang ở doanh nghiệp nào thì nhận tin của doanh nghiệp đó.
