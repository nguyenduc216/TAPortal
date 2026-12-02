# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T141207Z-C3F05D

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T141207Z-C3F05D`
- Created UTC: 2026-12-02T14:12:07.300808+00:00
- Tiêu đề: Hóa đơn điện tử: gửi Zalo OA kèm link xem hóa đơn sau khi xuất
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-02: kiểm tra khi xuất hóa đơn có gửi Zalo link xem hóa đơn chưa → chưa có; "Làm luôn".

- Webhooks (Zalo OA hệ thống): hóa đơn của đơn hàng xuất trong 2 giờ gần nhất được gửi một lần vào chat Zalo của người mua
  (số điện thoại đã liên kết OA, còn trong 7 ngày tương tác): số hóa đơn, ngày xuất, tổng tiền, mã tra cứu, "Xem hóa đơn" (trang /pay/… #invoice).
  Ghi nhận trong `dbo.ZaloOaInvoiceSends` (một lần mỗi đơn).
- Trang thanh toán `/pay/{token}`: khi hóa đơn đã xuất hiện số hóa đơn, ngày xuất, mã tra cứu và nút "Xem hóa đơn" (`/pay/{token}/invoice.pdf`,
  chỉ hóa đơn đã xuất của đúng đơn; lỗi báo chung cho người mua, không nêu nhà cung cấp).
- Đọc PDF gom vào `Services/InvoicePdfs.cs`, dùng chung cho trang đơn hàng của người bán.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/087-zalo-oa-invoice-sends.sql`, `database/scripts/161-verify-zalo-oa-invoice-sends.sql`, `database/scripts/162-rollback-zalo-oa-invoice-sends.sql`
- ADD `src/TACustomerPortal.Web/Services/InvoicePdfs.cs`
- MODIFY `src/TAPortal.Integrations/Notifications/ZaloOaChat.cs`, `src/TACustomerPortal.Web/Services/PaymentStore.cs` (InvoiceLookupCode),
  `src/TACustomerPortal.Web/Controllers/PayController.cs`, `src/TACustomerPortal.Web/Controllers/OrdersController.cs`, `src/TACustomerPortal.Web/Views/Pay/Index.cshtml`
- MODIFY `tests/TACustomerPortal.Tests/SafeZaloOaChatTests.cs`, `tests/TACustomerPortal.Tests/SafeReleaseRegressionTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script: `database/migrations/087-zalo-oa-invoice-sends.sql` (sau 086). Tạo bảng mới `dbo.ZaloOaInvoiceSends`; không đổi bảng/dòng cũ.
- Verify: `database/scripts/161-verify-zalo-oa-invoice-sends.sql`. Rollback: `database/scripts/162-rollback-zalo-oa-invoice-sends.sql`.
- Execution: 087 EXECUTED 2026-12-02T14:20:52Z (dry-run PASS, VERIFY_STATUS=PASS)

## Test và kết quả
- `SafeZaloOaChatTests.AnIssuedInvoiceIsSentOnceToTheBuyersChatWithTheViewLink`: gửi đúng chat đã liên kết, không gửi ngoài 7 ngày / chưa liên kết, chỉ một lần.
- Safe tests 999/999.

## Publish
- Project: TACustomerPortal.Web (`invoice`), TAPortal.Webhooks (`webhooks`)
- Trạng thái: DEPLOYED invoice + webhooks 2026-12-02 14:24 UTC, source 1c7a624, artifact invoice 0384553dd8f6b9d4e23fa1e664254105dbc275c3141e49dc0955bd40f9b24b47, webhooks d93d7d5842c6285afde2a0cc6f0295d99359e5f43a82747bd5e85088f01cdc96, health 200.

## Git
- Branch: feature/oa-popup-steps (từ origin/main)
- Merge: main (push trực tiếp)

## Bổ sung 2026-12-02 (operator: link app.hoadontudong.vn, /pay tra cứu có captcha)
- Link /pay gửi khách (Zalo, nút sao chép, phiếu thu) luôn là https://app.hoadontudong.vn (TAPortal.Integrations/Notifications/PublicPayLinks.cs; CustomerPortal:PublicBaseUrl ghi đè).
- `/pay`: trang tra cứu hóa đơn công khai: mã tra cứu + mã xác nhận (ảnh captcha tự vẽ, dùng 1 lần, 10 phút) → tải PDF; giới hạn 20 lần/phút/IP. ADD `Controllers/PayLookupController.cs`, `Services/PayCaptcha.cs`, `Views/PayLookup/Index.cshtml`, `tests/.../SafePayLookupTests.cs`.
- Safe tests 1002/1002. DEPLOYED invoice + webhooks 2026-12-02 14:55 UTC, source efbd24b, artifact invoice beb2f0a7e59c133079ab63e77be92b98cef29585e2fa094344eb5b35f86bd786, webhooks c09759d83d51a893864e0116dad58cc5446c69f52880365cef7140e1506d8538, health 200; /pay và /pay/captcha.png 200 khi chưa đăng nhập.

## Rủi ro, quyết định và việc còn lại
- Chỉ gửi qua chat OA (giới hạn 7 ngày của Zalo); tin ZNS "Thông báo đã xuất hóa đơn điện tử" gửi sau khi mẫu được Zalo duyệt.
- Hóa đơn xuất trước lần deploy này (quá 2 giờ) không được gửi bù.
