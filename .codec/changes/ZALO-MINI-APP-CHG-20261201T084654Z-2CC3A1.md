# Change ZALO-MINI-APP-CHG-20261201T084654Z-2CC3A1

- Feature ID: `ZALO-MINI-APP`
- Change ID: `ZALO-MINI-APP-CHG-20261201T084654Z-2CC3A1`
- Created UTC: 2026-12-01T08:46:54+00:00
- Tiêu đề: Zalo OA nhắn tin với khách mua: gửi ảnh mã QR đơn hàng qua chat
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-01: "Làm luồng này". Khi khách đã tương tác với OA T.A, OA gửi tin chat kèm ảnh mã QR thanh toán của đơn hàng. Mẫu ZBS không có tham số ảnh, và Zalo chỉ cho OA chat với người đã tương tác trong 7 ngày.

Luồng:
1. Khách nhắn mã đơn vào OA (ví dụ `DH261201-0002`, hoặc dạng nội dung chuyển khoản `DH2612010002`).
   - Chưa liên kết: OA gửi thẻ "chia sẻ thông tin" của Zalo (`request_user_info`) để khách chia sẻ số điện thoại Zalo.
   - Đã liên kết: OA trả ảnh QR của đơn, chỉ khi người mua trên đơn có đúng số đã liên kết.
2. Zalo báo số điện thoại khách chia sẻ (sự kiện `user_submit_info`). Hệ thống liên kết user Zalo với số đó, rồi gửi ảnh QR các đơn đang chờ thanh toán của số đó trong 7 ngày gần nhất.
3. Đơn mới (có QR) của doanh nghiệp dùng chung OA, có người mua trùng số đã liên kết, được gửi ảnh QR vào chat. Mỗi đơn gửi một lần, chỉ khi khách tương tác với OA trong 7 ngày gần nhất.
4. Các tin khác (khách hỏi tư vấn T.A) không được tự động trả lời. Nhân viên OA trả lời như cũ.

Ảnh: `https://hoadon.tuvangiaiphapta.vn/pay/<token>/qr.png`, là ảnh QR có sẵn của trang thanh toán. Chú thích ảnh gồm mã đơn, tên doanh nghiệp, số tiền còn phải trả và link trang thanh toán.

## Quyết định kỹ thuật
- **Bảo mật:** mã đơn là số tuần tự nên đoán được. Vì vậy không bao giờ liên kết user Zalo với số điện thoại trên đơn mà khách nêu. Chỉ liên kết với số do Zalo xác nhận qua `user_submit_info`.
  - Khách đoán mã đơn của người khác chỉ nhận được lời mời chia sẻ số, hoặc câu "không tìm thấy".
- **Webhook `POST /zalo/oa`** trên site webhooks:
  - Kiểm `X-ZEvent-Signature` = `mac=` + sha256(appId + body + timestamp + OA Secret Key), so sánh thời gian hằng.
  - App ID phải khớp với kênh Zalo OA hệ thống. Body tối đa 64 KB.
  - Lưu sự kiện vào `dbo.ZaloOaEvents`; trùng `msg_id` thì bỏ qua, vì Zalo gửi lại khi không nhận 200.
  - Trả 200 ngay. `ZaloOaChatWorker` xử lý mỗi 5 giây.
  - Chưa có OA Secret Key thì trả 503, Zalo gửi lại sau.
- **Xác thực domain Zalo:** mã nhập ở Admin (trường `zaloVerifier`) được phục vụ qua `GET /zalo_verifier<mã>.html`, và thẻ meta `zalo-platform-site-verification` ở trang gốc. Mã khác cấu hình trả 404.
- **Admin → Zalo OA hệ thống** có thêm hai trường:
  - `oaSecretKey` (bí mật, mã hóa như các khóa khác).
  - `zaloVerifier`: chỉ gồm chữ, số, `-` và `_`, tối đa 100 ký tự.
- **Transport:** thêm `SendZaloChatAsync` (văn bản, hoặc ảnh theo URL kèm chú thích) và `RequestZaloUserInfoAsync`, cùng gọi `openapi.zalo.me/v3.0/oa/message/cs`.
  - Làm mới token khi gặp lỗi -124 hoặc -216. Token mới lưu vào dòng SYSTEM, có kiểm version.
- **Doanh nghiệp áp dụng:** các mã số thuế trong "Doanh nghiệp dùng chung OA".
  - Đơn ở trạng thái AWAITING_PAYMENT hoặc PARTIALLY_PAID.
  - Đơn chưa có token trang thanh toán thì token được tạo như portal vẫn làm.
- **Chống gửi trùng:** `dbo.ZaloOaOrderSends` (khóa OrderId) được ghi trước khi gửi.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/083-zalo-oa-chat.sql`
- ADD `database/scripts/153-verify-zalo-oa-chat.sql`
- ADD `database/scripts/154-rollback-zalo-oa-chat.sql`
- ADD `src/TAPortal.Integrations/Notifications/ZaloOaChat.cs`
- MODIFY `src/TAPortal.Integrations/Notifications/NotificationTransports.cs`
- MODIFY `src/TAPortal.Integrations/Notifications/Notifications.cs`
- MODIFY `src/TAPortal.Webhooks/Program.cs`
- ADD `tests/TACustomerPortal.Tests/SafeZaloOaChatTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script: `database/migrations/083-zalo-oa-chat.sql`, chạy sau 082.
- Tạo 3 bảng mới (`ZaloOaEvents`, `ZaloOaUsers`, `ZaloOaOrderSends`), không đổi dữ liệu có sẵn.
- Verify: `database/scripts/153-verify-zalo-oa-chat.sql`
- Rollback: `database/scripts/154-rollback-zalo-oa-chat.sql`
- Execution: ghi trong hand-off.

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi.
- Safe tests: 980/980 pass, gồm 9 test mới trong `SafeZaloOaChatTests`.
- `git diff --check`: sạch.

## Publish
- `TAPortal.Integrations` thay đổi, nên cần deploy `portal`, `invoice` và `webhooks`. Kết quả ghi ở hand-off.

## Git
- Branch: `feature/zns-password-phone`, gộp cùng change `ZALO-MINI-APP-CHG-20261201T071504Z-3CC83D`.
- Merge: theo OPERATOR STANDING AUTHORIZATION.

## Rủi ro, quyết định và việc còn lại
- **Chưa đối chiếu với Zalo thật:**
  - định dạng gửi ảnh và thẻ `request_user_info`;
  - sự kiện `user_submit_info` (`info.phone`);
  - chữ ký webhook.
  Mọi thứ viết theo tài liệu Zalo. Cần thử thật sau khi operator đặt webhook và OA Secret Key.
- **Operator cần làm trên developers.zalo.me:**
  - xác thực domain `webhook.hoadontudong.vn`;
  - đặt Webhook URL `https://webhook.hoadontudong.vn/zalo/oa`;
  - bật các sự kiện "người dùng gửi tin nhắn", "người dùng chia sẻ thông tin", "quan tâm";
  - nhập OA Secret Key vào Admin.
- Bảng `ZaloOaEvents` chưa có việc dọn dữ liệu cũ. Lượng nhỏ, để sau.
