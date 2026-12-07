# Feature: LOGIN-CAPTCHA

- Feature ID: `LOGIN-CAPTCHA`
- Tên: Captcha ảnh khi đăng nhập T.A Portal và Hóa đơn tự động
- Mục tiêu: chặn bot dò mật khẩu ở form đăng nhập của cả 2 portal bằng captcha ảnh tự vẽ (operator 2026-12-07).
- Phạm vi / ngoài phạm vi: form đăng nhập Admin và Hóa đơn tự động / không gồm đăng ký, quên mật khẩu, Zalo Mini App, API.
- Kiến trúc / bảng liên quan: `TAPortal.Shared.ImageCaptcha` (dùng chung với /pay), `LoginCaptchaRules`, cấu hình `LoginCaptcha:Required` (mặc định bật). Không bảng DB.
- Các phụ thuộc: SkiaSharp 3.116.1, ASP.NET DataProtection, IMemoryCache.
- Trạng thái: ACTIVE

## Change history

| Change ID | Ngày UTC | Nội dung | Commit SHA | Migration | Publish | Merge |
|---|---|---|---|---|---|---|
| `LOGIN-CAPTCHA-CHG-20261207T110701Z-E9DCC1` | 2026-12-07 | Captcha ảnh khi đăng nhập T.A Portal và Hóa đơn tự động | 6656bb5b | NOT_APPLICABLE | DEPLOYED portal+invoice | MERGED |
