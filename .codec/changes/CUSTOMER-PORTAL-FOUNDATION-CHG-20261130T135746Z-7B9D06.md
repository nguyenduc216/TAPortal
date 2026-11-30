# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T135746Z-7B9D06

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T135746Z-7B9D06`
- Created UTC: 2026-11-30T13:57:46.480091+00:00
- Tiêu đề: SoftDreams: nút Kiểm tra mẫu (chỉ đọc) trên trang Hóa đơn điện tử
- Trạng thái: DEPLOYED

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
- Trạng thái: DEPLOYED 2026-11-30 14:04Z, source commit 7747efc, `Deploy-TARemote.ps1 -Target invoice`, backup `C:\TADeploy\backups\invoice-20261130-210440`
- Artifact SHA256: f3f746368ee77a69ef340b038065d99b5206344b7f419fb7d8bfd25cf9b29e92 (80 files); package E7798407FB71DAB5A964ACB752C2715472053AC472F17B33EFC5BD77B2AECB79
- Smoke test: health HTTP 200.
- Redeploy 2026-11-30 ~14:10Z, commit 980474e (merge origin/main 7ae1ebd), artifact 26e355a5a8099d7eac0c19663768f1202f502f31a27bf49116affb433f758c0f, package F29E04EAAF4BD40803F37F525D91EF9C6C90E7E39BBCDCB3FD62829A27462CB3, DEPLOYED. Lý do: lần deploy 7747efc (14:04Z) đã thay bản 7ae1ebd (QR picture link) của phiên khác deploy lúc 14:03Z; bản 980474e chứa cả hai.

## Git
- Branch: feature/einvoice-template-check (cắt từ origin/main ff327b6)
- Commit SHA: 7747efc (code)
- PR:
- Merge: fast-forward vào main
- Merge SHA: 980474e (merge origin/main vào nhánh), main fast-forward tới commit record

## Rủi ro, quyết định và việc còn lại
- Không có migration, không đổi Integrations/Webhooks: chỉ deploy `invoice`.
- Việc còn lại: operator bấm nút trên trang Hóa đơn điện tử (môi trường chính thức) để xác nhận mẫu 1C26TAA.
