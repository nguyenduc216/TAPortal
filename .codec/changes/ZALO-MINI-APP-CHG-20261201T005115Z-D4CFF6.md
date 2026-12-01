# Change ZALO-MINI-APP-CHG-20261201T005115Z-D4CFF6

- Feature ID: `ZALO-MINI-APP`
- Change ID: `ZALO-MINI-APP-CHG-20261201T005115Z-D4CFF6`
- Created UTC: 2026-12-01T00:51:15+00:00
- Tiêu đề: Kiểm tra mẫu ZNS của doanh nghiệp với Zalo và tự ghép tham số
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-01: "Làm bước 2" của thiết kế liên thông mẫu ZNS. Bước 1 là change `ZALO-MINI-APP-CHG-20261201T001022Z-39673D`.

Trên thẻ Zalo OA của Hóa đơn tự động có thêm nút **"Kiểm tra mẫu với Zalo"**:
- Hệ thống đọc mẫu theo mã mẫu đang nhập, qua API `template/info/v2`, để lấy trạng thái duyệt và danh sách tham số (tên, loại, độ dài).
- Hệ thống tự ghép từng tham số với dữ liệu đơn hàng.
- Tham số không nhận ra thì doanh nghiệp chọn trong danh sách.
- Nút **"Điền mã mẫu và tham số vào kênh"** ghi mã mẫu và JSON vào form. Doanh nghiệp bấm Lưu kênh như thường lệ.

Ngoài phạm vi (bước 3): mã mẫu riêng cho tin QR thanh toán và tin đã xuất hóa đơn, và việc gửi hai loại tin này.

## Quyết định kỹ thuật
- **`INotificationTransport.ReadZaloTemplateAsync`** là phương thức mặc định của interface, nên các transport khác và transport giả trong test không phải sửa.
  - `NotificationTransport` dùng chung access token và refresh token với lúc gửi tin. Gặp lỗi -124 hoặc -216 thì làm mới token một lần.
  - Token mới được trả về để lưu.
- **`NotificationSettings.CheckZaloTemplateAsync`** đọc qua đúng OA sẽ gửi tin: OA của T.A nếu doanh nghiệp được dùng chung, ngược lại là OA của doanh nghiệp.
  - Token làm mới được lưu vào dòng của OA đó, có kiểm tra version.
  - Dùng chung bộ giới hạn với nút gửi thử.
  - Không ghi cấu hình kênh.
- **`ZnsTemplateMatcher`** ghép theo thứ tự ưu tiên:
  1. JSON đang lưu của doanh nghiệp.
  2. Tên chuẩn.
  3. Tên thông dụng, tiếng Anh hoặc tiếng Việt không dấu, ví dụ `so_tien`, `ma_don`, `ngay`.
  - Tham số NUMBER dùng số không kèm ₫. Tham số DATE dùng `{paid_time}`.
  - Báo lỗi khi mẫu chưa ở trạng thái ENABLE hoặc còn tham số chưa có dữ liệu.
- **`ZaloTemplateJson.Parse`** đọc `listParams` (hoặc `params`), `status`, `templateName` và `reason`. Thiếu trường nào thì bỏ qua, không lỗi.
- **Lỗi từ Zalo** hiển thị qua `PartnerText.Scrub`.
- **Không cần migration.**

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TAPortal.Integrations/Notifications/NotificationTransports.cs`: thêm `ReadZaloTemplateAsync`, `ZaloTemplateInfo`/`ZaloTemplateParam`/`ZaloTemplateRead` và `ZaloTemplateJson`.
- MODIFY `src/TAPortal.Integrations/Notifications/NotificationService.cs`: thêm `CheckZaloTemplateAsync`.
- MODIFY `src/TAPortal.Integrations/Notifications/ZnsStandardTemplates.cs`: thêm `ZnsTemplateMatcher`, `ZnsMatch` và `ZaloTemplateCheck`.
- MODIFY `src/TACustomerPortal.Web/Controllers/NotificationsController.cs`: thêm action POST `CheckTemplate` và `NotificationsVm.Check`.
- MODIFY `src/TACustomerPortal.Web/Views/Notifications/Index.cshtml`: thêm nút kiểm tra và khung kết quả (`data-cp-zns-check`).
- MODIFY `src/TACustomerPortal.Web/wwwroot/js/customer.js`: thêm xử lý `data-cp-zns-apply`.
- MODIFY `src/TACustomerPortal.Web/wwwroot/css/customer.css`: thêm style `.cp-zns-check`.
- MODIFY `tests/TACustomerPortal.Tests/SafeZnsStandardTemplatesTests.cs`: thêm 2 test.
- MODIFY `tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs`: thêm 1 test trang.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: không có
- Thứ tự chạy: NOT_APPLICABLE
- Preflight / Verify / Rollback: NOT_APPLICABLE
- Execution: NOT_APPLICABLE

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi.
- Safe tests: 951/951 pass.
- `git diff --check`: sạch.
- Chưa gọi API Zalo thật: chưa có doanh nghiệp nào có mẫu riêng được duyệt.

## Publish
- `TAPortal.Integrations` thay đổi, nên cần deploy `portal`, `invoice` và `webhooks`.
- Trạng thái: ghi sau khi deploy.

## Git
- Branch: `feature/zns-standard-templates` (tiếp nối bước 1, đã chứa origin/main).
- Commit SHA: ghi trong hand-off.
- Merge: theo OPERATOR STANDING AUTHORIZATION.

## Rủi ro, quyết định và việc còn lại
- **Định dạng trả lời của `template/info/v2`** được đọc theo tài liệu Zalo, gồm `listParams[].name/type/maxLength/require` và `status`. Phần đọc chịu được trường thiếu, nhưng chưa đối chiếu với câu trả lời thật.
  - Lần kiểm tra thật đầu tiên nên dùng mẫu 674675 hoặc 674687 trên OA T.A, qua tài khoản dùng chung tuvanta.
- **Bước 3:**
  - Mã mẫu cho tin QR và tin đã xuất hóa đơn.
  - Gửi hai loại tin đó (mẫu 674687 chờ Zalo duyệt).
