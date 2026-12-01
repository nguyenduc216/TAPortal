# Change ZALO-MINI-APP-CHG-20261201T071504Z-3CC83D

- Feature ID: `ZALO-MINI-APP`
- Change ID: `ZALO-MINI-APP-CHG-20261201T071504Z-3CC83D`
- Created UTC: 2026-12-01T07:15:04.176655+00:00
- Tiêu đề: Mẫu ZNS mật khẩu tạm thêm tham số số điện thoại (Zalo CT_13)
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-01: "sửa lại hai mẫu đi".

Zalo đã từ chối mẫu 674673 "TA - Thong tin dang nhap tai khoan" với lý do [CT_13]: nội dung phải có cặp tham số định danh khách hàng, gồm tên khách hàng kèm số điện thoại hoặc mã khách hàng, và mỗi tham số phải có tiền tố mô tả.

Mẫu đã được sửa và nộp lại trên ZBS ngày 01/12/2026, đang chờ duyệt 2–3 ngày làm việc:
- Câu mở đầu đổi thành "Quý khách <customer_name>, tài khoản của bạn ...".
- Hàng bảng "Khách hàng <customer_name>" đổi thành "Số điện thoại <phone>". Tham số `phone` có kiểu "Số điện thoại (15)".
- Logo sáng và tối được tải lại.
- Ghi chú kiểm duyệt nêu rõ khách được định danh bằng tên và số điện thoại.
- Công cụ tự kiểm của ZBS cho kết quả "Khả năng được duyệt: Cao", mọi tiêu chí Đạt.

Code gửi tin mật khẩu tạm phải gửi thêm tham số `phone`. Nếu thiếu, tin sẽ bị Zalo từ chối khi mẫu mới được duyệt.

## Quyết định kỹ thuật
- `TemporaryPasswordZns.Data(name, phone, password, nowUtc)` nhận số đã chuẩn hóa (`84912345678`, chính là người nhận) và gửi dạng `0912345678` qua `LocalPhone`.
- Khi gửi thật, số trong tin trùng với số nhận tin. Khi gửi thử từ Admin, dùng số nhận thử.
- Không cần migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TAPortal.Integrations/Notifications/NotificationService.cs`: thêm tham số `phone` và `LocalPhone`.
- MODIFY `src/TAPortal.Integrations/Notifications/Notifications.cs`: cập nhật `PasswordTemplateHelp`.
- MODIFY `tests/TACustomerPortal.Tests/SafeZaloPasswordTemplateTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: không có
- Thứ tự chạy: NOT_APPLICABLE
- Preflight / Verify / Rollback: NOT_APPLICABLE
- Execution: NOT_APPLICABLE

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi.
- Safe tests: 969/969 pass.
- `git diff --check`: sạch.

## Publish
- `TAPortal.Integrations` thay đổi, nên cần deploy `portal`, `invoice` và `webhooks`.
- Kết quả deploy ghi ở hand-off.

## Git
- Branch: `feature/zns-password-phone` (cắt từ origin/main d55fa7c).
- Commit SHA: ghi trong hand-off.
- Merge: theo OPERATOR STANDING AUTHORIZATION.

## Rủi ro, quyết định và việc còn lại
- Từ khi deploy đến khi Zalo duyệt mẫu 674673 mới: mẫu cũ đang ở trạng thái bị từ chối nên không gửi được tin nào. Việc gửi thêm `phone` không làm hỏng gì.
- Mẫu 674687 (QR thanh toán đơn hàng) bị từ chối với lý do [NOTE_2], cần link demo của nút thao tác.
  - Đơn mới nhất của tài khoản T.A là đơn của khách thật, nên không dùng được làm demo.
  - Cần một đơn mẫu trên tài khoản T.A, rồi sửa và nộp lại mẫu.
