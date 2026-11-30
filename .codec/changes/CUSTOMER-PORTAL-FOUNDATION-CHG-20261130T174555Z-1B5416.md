# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T174555Z-1B5416

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T174555Z-1B5416`
- Created UTC: 2026-11-30T17:45:55.066973+00:00
- Tiêu đề: Bank link guide per bank and account type
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-12-01: trang Liên kết tài khoản có phần đầu bấm mở xem hướng dẫn: ngân hàng nào tự liên kết ngay, ngân hàng nào cần cấu hình trước (doanh nghiệp / hộ kinh doanh), đăng ký trước tại ngân hàng, nhận trên tài khoản gốc, VA, QR động. Dữ liệu theo tài liệu đối tác v1.2.4 (Lưu ý quan trọng, create-va, đọc 2026-12-01). Sửa bảng ngân hàng theo tài liệu: VPBank tài khoản gốc chỉ cho doanh nghiệp, QR động cho hộ kinh doanh + doanh nghiệp; TPBank cá nhân/hộ không có VA. Nội dung hiển thị không nhắc tên đối tác, không ghi "T.A" (quy tắc thương hiệu). Không migration. Chỉ deploy invoice (TAPortal.Web chỉ dùng bảng ở trang sandbox).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD src/TACustomerPortal.Web/Models/BankLinkGuide.cs
- ADD src/TACustomerPortal.Web/Views/Banks/_BankLinkGuide.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Banks/Add.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/css/customer.css
- MODIFY src/TAPortal.Integrations/Tingee/TingeeBankCatalog.cs
- ADD tests/TACustomerPortal.Tests/SafeBankLinkGuideTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_APPLICABLE

## Test và kết quả
- TACustomerPortal.Tests 939 pass; HTML trang thật xem trên trình duyệt hiển thị đúng.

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
