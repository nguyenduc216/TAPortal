# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T144746Z-74D207

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T144746Z-74D207`
- Created UTC: 2026-11-30T14:47:46.047978+00:00
- Tiêu đề: Link ảnh QR luôn kiểm tra mã còn sống mỗi lần mở
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator (2026-11-30): ảnh QR gửi khách quét ra số VA nhưng app ngân hàng không tìm thấy tài khoản, còn QR trên web quét được; yêu cầu link ảnh cập nhật mỗi lần mở.
- Nguyên nhân (TingeeApiLogs, đơn DH261130-0001): MB xóa bill QR động khoảng 1 giờ sau khi tạo (get-status-dynamic-qr trả 1076 "Bill không tồn tại" dù còn ~18 giờ hạn); hệ thống tạo QR mới với số VA mới 5 lần trong ngày. Ảnh đã gửi mang số VA đã bị xóa.
- `/pay/{token}/qr.png` đã vẽ ảnh mới mỗi lần mở (no-store) nhưng kiểm tra mã còn sống bị giới hạn 5 phút/đơn. Sửa: `OrderPayments.EnsureLiveQrAsync(..., always: true)` cho link ảnh, kiểm tra ngân hàng mỗi lần mở; trang web giữ nhịp 5 phút.
- Giới hạn: ảnh đã tải/dán vào chat (hoặc ảnh xem trước Zalo cache) vẫn là bản chụp, sẽ chết khi MB xóa bill. Chỉ mở link mới lấy mã mới.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TACustomerPortal.Web/Services/OrderPayments.cs`, `src/TACustomerPortal.Web/Controllers/PayController.cs`
- MODIFY `tests/TACustomerPortal.Tests/SafeQrLivenessTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: không có
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_EXECUTED

## Test và kết quả
- Test mới `ThePictureLinkChecksTheQrEveryTimeWhilePagesWaitFiveMinutes`.

## Publish
- Project: TACustomerPortal.Web
- Destination (chỉ từ config): invoice (TA.Invoice)
- Trạng thái: DEPLOYED 2026-11-30, source commit 3b2f8fb, `Deploy-TARemote.ps1 -Target invoice` (state server trước đó 56391aa nằm trong HEAD)
- Artifact SHA256: 53b588bfa8690f44ae1fb6d7cdea1ababbd251af5c738a0fb1fd04ea7cd93e56; package 4A11554FF9BA2A05798E469E03A97EBE032C15D8DA1713D5B02C034D5280C3F5
- Smoke test: health HTTP 200 (audit Safe tests PASS).

## Git
- Branch: fix/qr-image-live-check (cắt từ origin/main 56391aa)
- Commit SHA: 3b2f8fb (code)
- PR:
- Merge: fast-forward vào main
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Mỗi lần mở link ảnh thêm một lệnh get-status-dynamic-qr (endpoint /pay có rate limit).
- Còn mở: báo MB/Tingee việc bill bị xóa sớm; cân nhắc QR tĩnh vào VA gốc cho ảnh (chờ operator quyết định).
