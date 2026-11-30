# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T135746Z-7B9D06

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T135746Z-7B9D06`
- Created UTC: 2026-11-30T13:57:46.480091+00:00
- Tiêu đề: SoftDreams: nút Kiểm tra mẫu (chỉ đọc) trên trang Hóa đơn điện tử
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator (2026-11-30), sau audit cấu hình hóa đơn của chính T.A: mẫu 1C26TAA trên SoftDreams môi trường chính thức chưa từng được gọi thử (hóa đơn duy nhất đã xuất là ở demo), nên cần nút "Kiểm tra mẫu" chỉ đọc trước khi khách thanh toán đơn đầu tiên.
- `EInvoiceController.CheckTemplate` (POST, chỉ người quản lý): với SoftDreams đã kết nối và có mẫu, gọi `getInvoicesByIkeys` với mẫu đang dùng cho một Ikey `KIEMTRA-...` không tồn tại, đúng bước tra cứu đầu tiên của luồng xuất. Trả rỗng/128: đăng nhập và mẫu hợp lệ; 111: mẫu không khả dụng; lỗi khác: hiện lý do. Không tạo, không ký, không gửi hóa đơn; không lưu gì.
- Nút "Kiểm tra mẫu <mẫu> trên EasyInvoice" ở chân thẻ cài đặt khi `IsReady && !ViaPartner`.
- Giới hạn: chữ ký số trên server SoftDreams chỉ được thử bằng hóa đơn thật đầu tiên.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TACustomerPortal.Web/Controllers/EInvoiceController.cs`, `src/TACustomerPortal.Web/Views/EInvoice/Index.cshtml`
- MODIFY `tests/TACustomerPortal.Tests/SafeEasyInvoiceTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: không có
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_EXECUTED

## Test và kết quả
- Test mới `TheTemplateIsCheckedOnTheConnectedSystemWithoutIssuingAnything`. Release build 0 lỗi; Safe tests 909 PASS; codec unittest OK; `git diff --check` OK.

## Publish
- Project: TACustomerPortal.Web
- Destination (chỉ từ config): invoice (TA.Invoice)
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch: feature/einvoice-template-check (cắt từ origin/main ff327b6)
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Không có migration, không đổi Integrations/Webhooks: chỉ deploy `invoice`.
- Việc còn lại: operator bấm nút trên trang Hóa đơn điện tử (môi trường chính thức) để xác nhận mẫu 1C26TAA.
