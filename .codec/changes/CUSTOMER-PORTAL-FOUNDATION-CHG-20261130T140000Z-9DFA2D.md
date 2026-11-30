# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T140000Z-9DFA2D

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T140000Z-9DFA2D`
- Created UTC: 2026-11-30T14:00:00.658945+00:00
- Tiêu đề: QR image link serves the full picture
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-11-30: ảnh mở từ link /pay/{token}/qr.png chỉ có mã QR trần; cần đủ nội dung như ảnh tải xuống. Server vẽ ảnh bằng SkiaSharp 3.116.1 (MIT, gói NuGet mới cho TACustomerPortal.Web): tên doanh nghiệp, Kính gửi, YÊU CẦU THANH TOÁN, nội dung, QR, số tiền, bảng chuyển khoản; bố cục giống cpQrCanvas. Dữ liệu ảnh dùng chung QrPictureInfo.From(PayPageVm) cho trang thanh toán và link ảnh. Không migration.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD src/TACustomerPortal.Web/Services/QrPicture.cs
- MODIFY src/TACustomerPortal.Web/TACustomerPortal.Web.csproj
- MODIFY src/TACustomerPortal.Web/Controllers/PayController.cs
- MODIFY src/TACustomerPortal.Web/Views/Pay/Index.cshtml
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPayPageTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 909 pass; ảnh mẫu vẽ trên máy đúng bố cục, tiếng Việt hiển thị đủ dấu.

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
- Font Segoe UI (dự phòng Arial) phải có trên server Windows; thư viện native libSkiaSharp đi kèm bản publish.
