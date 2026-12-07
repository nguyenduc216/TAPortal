# Change LOGIN-CAPTCHA-CHG-20261207T110701Z-E9DCC1

- Feature ID: `LOGIN-CAPTCHA`
- Change ID: `LOGIN-CAPTCHA-CHG-20261207T110701Z-E9DCC1`
- Created UTC: 2026-12-07T11:07:01.091984+00:00
- Tiêu đề: Captcha ảnh khi đăng nhập T.A Portal và Hóa đơn tự động
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-07: "sửa trên cả cái TA Portal đến cả cái hóa đơn tự động, đó là thêm cái captcha, nhập captcha vào cho lúc đăng nhập".
- Trong phạm vi: form đăng nhập `TAPortal.Web` (/Account/Login) và `TACustomerPortal.Web` (/account/login).
- Ngoài phạm vi: đăng ký, quên mật khẩu, đăng nhập Zalo Mini App / API key (không qua form này).
- Cách làm: dùng lại captcha ảnh tự vẽ của /pay (SkiaSharp, không dịch vụ ngoài); gom vào `TAPortal.Shared.ImageCaptcha`. 5 ký tự, sống 10 phút, đáp án nằm trong cookie được bảo vệ (DataProtection, purpose riêng từng app), chỉ gửi kèm đường dẫn đăng nhập, mỗi ảnh chỉ dùng 1 lần dù đúng hay sai. Kiểm tra captcha trước khi tra tài khoản / băm mật khẩu; sau bộ đếm số lần thử nên nhập sai captcha vẫn bị tính.
- Công tắc `LoginCaptcha:Required` (mặc định bật, production không cần cấu hình). Test project tắt cho các test đăng nhập cũ (`TestDefaults` ModuleInitializer); operator có thể tắt khẩn cấp trên server nếu ảnh không vẽ được.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `src/TAPortal.Shared/ImageCaptcha.cs` (engine captcha + `LoginCaptchaRules`)
- MODIFY `src/TAPortal.Shared/TAPortal.Shared.csproj` (SkiaSharp chuyển từ Customer sang Shared)
- MODIFY `src/TACustomerPortal.Web/TACustomerPortal.Web.csproj` (bỏ SkiaSharp, nhận gián tiếp qua Shared)
- MODIFY `src/TACustomerPortal.Web/Services/PayCaptcha.cs` (PayCaptcha kế thừa ImageCaptcha, giữ purpose/cookie cũ; thêm LoginCaptcha)
- MODIFY `src/TACustomerPortal.Web/Program.cs`, `Controllers/AccountController.cs`, `Views/Account/Login.cshtml`, `wwwroot/js/customer.js`
- ADD `src/TAPortal.Web/Security/AdminLoginCaptcha.cs`
- MODIFY `src/TAPortal.Web/Program.cs`, `Controllers/AccountController.cs`, `Views/Account/Login.cshtml`, `wwwroot/css/ta-admin.css`, `wwwroot/js/ta-portal.js`
- ADD `tests/TACustomerPortal.Tests/SafeLoginCaptchaTests.cs`, `tests/TACustomerPortal.Tests/TestDefaults.cs`
- MODIFY `tests/TACustomerPortal.Tests/SafeReleaseRegressionTests.cs` (endpoint ẩn danh mới `Account.Captcha:GET` ở cả 2 app, đã duyệt)

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE (không có migration)

## Test và kết quả
- `dotnet restore TAPortal.sln`: OK
- `dotnet build TAPortal.sln -c Release --no-restore`: 0 lỗi
- Safe tests: 1157/1157 PASS (có 11 test mới trong `SafeLoginCaptchaTests`; `SafePayLookupTests` vẫn PASS sau khi gom code)
- `test_codec.py`: OK
- `codec.py validate`: 2 lỗi có sẵn trên main (đường dẫn publish TAPortal.Webhooks / TAWebsite.Web trong `.codec/config.json`), không do change này; config.json không đổi
- `git diff --check`: OK
- Chạy thử local (2026-12-07): cả 2 trang đăng nhập hiện ảnh captcha, `/account/captcha.png` và `/Account/Captcha` trả PNG + cookie `ta_login_captcha` (HttpOnly, path đăng nhập), "Đổi mã khác" ra ảnh mới, nhập sai mã bị chặn với thông báo.

## Publish
- Operator 2026-12-07: "Merge main deploy lên 2 trang nhá." Trước deploy: server portal/invoice chạy f030c49, là tổ tiên của HEAD.
- `Deploy-TARemote.ps1 -Target portal,invoice` (audit PASS), 2026-12-07 12:00-12:01 UTC, source commit 6656bb5b3d60ac86be74b664979d7395e52c047e
- portal (TAPortal.Web): DEPLOYED, artifact SHA256 e2350e5ff6efafb57dd7cb5ce46b343adfca50c5ca9621c35471abedf85c9c89, package SHA256 50B92A68C491BDF35DFE60271C139EC3DC8676BF9910F6E3031C024888B5A5F5, health HTTP 200
- invoice (TACustomerPortal.Web): DEPLOYED, artifact SHA256 74828b6029519265e3a4745326327a02b4b5f8052b0ec8665d466ade1b68b288, package SHA256 EAAE1A9AA87752332055D2AA5E3D386557C44FCFE9FCD9EED73B747F587D3E57, health HTTP 200
- Smoke test production: /Account/Captcha và /account/captcha.png trả PNG + cookie ta_login_captcha; cả 2 trang đăng nhập có ô captchaAnswer.
- Webhooks/Website: chưa deploy lại (chỉ nhận thêm SkiaSharp, không dùng captcha).

## Git
- Branch: feature/login-captcha
- Commit SHA: 6656bb5b3d60ac86be74b664979d7395e52c047e
- PR: không có
- Merge: MERGED (fast-forward vào main)
- Merge SHA: 6656bb5b3d60ac86be74b664979d7395e52c047e

## Rủi ro, quyết định và việc còn lại
- Shared đổi ⇒ khi deploy cần publish lại `portal` và `invoice` (Webhooks/Website chỉ nhận thêm SkiaSharp, không dùng; deploy lại khi tiện).
- Admin `/Account/Captcha` không gắn rate limiter riêng (admin không có AddRateLimiter); vẽ ảnh rẻ, đáp án không lộ.
- Tài khoản mỗi ảnh dùng 1 lần lưu trong IMemoryCache: app pool tái khởi động thì ảnh đã dùng trong ≤10 phút có thể dùng lại 1 lần nữa (giống /pay) - chấp nhận.
- Operator đã đồng ý merge main và deploy portal + invoice (2026-12-07).
