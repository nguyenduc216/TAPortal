# Feature: ZALO-MINI-APP

- Feature ID: `ZALO-MINI-APP`
- Tên: Zalo Mini App: đăng nhập bằng số điện thoại Zalo, QR một lần, OTP ZNS xác minh số
- Mục tiêu: Zalo Mini App của T.A: đăng nhập bằng SĐT Zalo trùng SĐT tài khoản TA Portal / Hóa đơn tự động; sau đó thông báo giao dịch ngân hàng, tra cứu giao dịch, xem/xuất hóa đơn.
- Phạm vi / ngoài phạm vi: quy tắc nghiệp vụ (operator 2026-11-13): QR một lần 5 phút từ web, hoặc tên đăng nhập + mật khẩu; luôn phải trùng SĐT; nhiều tài khoản thì chọn; SĐT xác minh bằng OTP ZNS.
- Kiến trúc / bảng liên quan: `TAPortal.Integrations/ZaloMiniApp`, API `TACustomerPortal.Web` `/api/zalo-mini-app/*`; dbo.UserVerifiedPhones, dbo.PhoneOtpChallenges, dbo.ZaloMiniAppQrTokens, dbo.ZaloMiniAppLinks (migration 038); dbo.Users (đọc).
- Các phụ thuộc: kênh Zalo OA hệ thống (gói OA Tăng trưởng), cấu hình `ZaloMiniApp:*` trên server, Mini App trên mini.zalo.me.
- Trạng thái: ACTIVE

## Change history

| Change ID | Ngày UTC | Nội dung | Commit SHA | Migration | Publish | Merge |
|---|---|---|---|---|---|---|
| `ZALO-MINI-APP-CHG-20261113T053124Z-A0CC3C` | 2026-11-13 | Zalo Mini App: đăng nhập bằng số điện thoại Zalo, QR một lần, OTP ZNS xác minh số | 39dfc6f | EXECUTED (038) | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261113T063523Z-6DBAB9` | 2026-11-13 | Zalo Mini App: trang Zalo trên TA Portal và Hóa đơn tự động (đổi SĐT, OTP, QR, hủy liên kết), cổng xác minh SĐT | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261115T220147Z-0C0F47` | 2026-11-15 | Zalo Mini App GĐ1: project TAPortal.ZaloMiniApp, đăng nhập QR/mật khẩu, chọn tài khoản, trang chủ, tài khoản | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261117T142043Z-C7BB65` | 2026-11-17 | Mẫu tin OTP Zalo OA: mã mẫu OTP cấu hình trong Admin, gửi thử, bật kênh không cần mẫu thanh toán | 2dad1a7 | NOT_APPLICABLE | DEPLOYED 4289fad | MERGED |
| `ZALO-MINI-APP-CHG-20261130T024114Z-F5D363` | 2026-11-30 | Mẫu ZNS mật khẩu tạm của T.A: cấu hình trong Admin, gửi khi đăng ký và khi T.A đặt lại mật khẩu, nút gửi thử | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261130T054041Z-98108B` | 2026-11-30 | Doanh nghiệp dùng chung Zalo OA của T.A để gửi ZNS cho khách mua hàng (tài khoản T.A trên Hóa đơn tự động) | 6eabf36 | NOT_APPLICABLE | DEPLOYED 6eabf36 | MERGED |
| `ZALO-MINI-APP-CHG-20261130T071412Z-A62A82` | 2026-11-30 | Admin chọn doanh nghiệp dùng chung Zalo OA bằng ô gõ gợi ý (danh sách chip) | 8aaf8dc | NOT_APPLICABLE | DEPLOYED 8aaf8dc | MERGED |
| `ZALO-MINI-APP-CHG-20261201T001022Z-39673D` | 2026-12-01 | Bộ tham số và mẫu ZNS chuẩn cho doanh nghiệp tự đăng ký trên Zalo OA của mình | 9a98176 | NOT_APPLICABLE | DEPLOYED 9a98176 | MERGED |
| `ZALO-MINI-APP-CHG-20261201T005115Z-D4CFF6` | 2026-12-01 | Kiểm tra mẫu ZNS của doanh nghiệp với Zalo và tự ghép tham số | c80eda8 | NOT_APPLICABLE | DEPLOYED c80eda8 | MERGED |
| `ZALO-MINI-APP-CHG-20261201T071504Z-3CC83D` | 2026-12-01 | Mẫu ZNS mật khẩu tạm thêm tham số số điện thoại (Zalo CT_13) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261201T084654Z-2CC3A1` | 2026-12-01 | Zalo OA nhắn tin với khách mua: gửi ảnh mã QR đơn hàng qua chat | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261202T005506Z-CB80BC` | 2026-12-02 | Liên kết Zalo OA bằng mã từ Hóa đơn tự động (1 tin nhắn) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261202T011553Z-A88404` | 2026-12-02 | Nút Gửi QR qua Zalo trên đơn hàng | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261202T053701Z-0BDAE0` | 2026-12-02 | Gửi QR qua Zalo bằng OA của chính đơn vị: tin chat trước, ZNS sau | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261205T112322Z-490638` | 2026-12-05 | ZNS Yeu cau chuyen khoan (mau 676990) cho don cua doanh nghiep dung chung OA | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261206T092804Z-159613` | 2026-12-06 | ZNS transfer request: template account defaults to the OA owner's default account; template 676990 configured | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261210T035049Z-14414D` | 2026-12-10 | Tao QR khong tu gui Zalo, hop xac nhan dung thoi han | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261210T065640Z-5E8597` | 2026-12-10 | ZNS so tien chi gom chu so, sua loi -1124 price invalid format | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261210T081830Z-C55781` | 2026-12-10 | Chi gui qua ZNS (mac dinh bat), fallback tin nhan OA khi ZNS loi | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261214T180313Z-B31294` | 2026-12-14 | Mau ZNS yeu cau chuyen khoan co dong Noi dung | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261215T085239Z-9C5E63` | 2026-12-15 | Rut gon ten khach qua 30 ky tu trong tin ZNS | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `ZALO-MINI-APP-CHG-20261215T092026Z-7C540F` | 2026-12-15 | Bo mau ZNS yeu cau chuyen khoan cu 676990 | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
