# Change SELLER-CONSENT-OTP-CHG-20261214T154532Z-4E7B41

- Feature ID: `SELLER-CONSENT-OTP`
- Change ID: `SELLER-CONSENT-OTP-CHG-20261214T154532Z-4E7B41`
- Created UTC: 2026-12-14T15:45:32.806285+00:00
- Tiêu đề: Nguoi ban xac nhan uy quyen va xu ly du lieu bang ma OTP Zalo
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-14: bổ sung giấy tờ và quy trình pháp lý cho Hóa đơn tự động; "các thông tin quan trọng cần sự xác nhận của người bán bổ sung chức năng gửi OTP tới Zalo khách để xác nhận, thay vì tick, và lưu lại thời gian xác nhận khi thành công".
- Trang "Xác nhận pháp lý" (/consents): 3 văn bản (ủy quyền kết nối và ký số hóa đơn; đồng ý liên kết ngân hàng nhận biến động số dư; thỏa thuận xử lý dữ liệu cá nhân), xác nhận bằng mã OTP ZNS gửi tới số của tài khoản đang đăng nhập (OWNER/ADMIN). Lưu phiên bản, SHA-256 nội dung, người, số điện thoại, thời điểm, IP, trình duyệt.
- Chặn: kết nối phần mềm hóa đơn, bật tự động xuất hóa đơn hoặc chuyển sang tự ký, liên kết ngân hàng (form và popup) khi chưa xác nhận. Cấu hình đang chạy không bị tắt; trang Hóa đơn điện tử và Ngân hàng hiện nhắc "Xác nhận ngay".
- Bản nháp chờ người mua quá 2 ngày (InvoiceBuyerChecks.Deadline) được tự ký phát hành (trạng thái AUTO, lịch sử đơn INVOICE_BUYER_LATE); bản nháp người mua báo sai không tự ký; nhà cung cấp qua đối tác để người bán ký. Tin Zalo và trang thanh toán báo trước.
- Trang thanh toán: dòng tiền vào thẳng tài khoản người bán, cách gửi hóa đơn, link Điều khoản và Chính sách bảo mật.
- Văn bản giấy (ngoài repo): D:\T.A\hoa-don-tu-dong\phap-ly\ (danh mục việc, hợp đồng mẫu, phụ lục xử lý dữ liệu, giấy ủy quyền, quy trình khiếu nại, khung đánh giá tác động, quy trình an toàn thông tin).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD database/migrations/112-seller-consent-otp.sql, database/scripts/209-verify-seller-consent-otp.sql, database/scripts/210-rollback-seller-consent-otp.sql
- ADD src/TACustomerPortal.Web/Services/SellerConsents.cs, Controllers/ConsentsController.cs, Models/ConsentModels.cs, Views/Consents/Index.cshtml, Views/Shared/_ConsentNeeded.cshtml
- MODIFY src/TACustomerPortal.Web/Controllers/CustomerAreaController.cs, EInvoiceController.cs, BanksController.cs, Program.cs, Views/EInvoice/Index.cshtml, Views/Banks/Index.cshtml, Views/Shared/_Layout.cshtml, Views/Pay/Index.cshtml, Views/Orders/Details.cshtml, Models/OrderHistory.cs, Services/PayInvoiceView.cs, wwwroot/css/customer.css, wwwroot/js/customer.js
- MODIFY src/TAPortal.Integrations/ZaloMiniApp/PhoneVerification.cs, ZaloMiniApp.cs, SqlMiniAppStore.cs (mã OTP theo mục đích)
- MODIFY src/TAPortal.Integrations/Tingee/OrderInvoices.cs, SqlOrderInvoiceStore.cs, OrderEventLog.cs, Notifications/ZaloOaChat.cs (tự ký bản nháp quá hạn)
- ADD tests/TACustomerPortal.Tests/SafeSellerConsentTests.cs; MODIFY SafeInvoiceDraftConfirmTests.cs, SafeCustomerEInvoiceTests.cs, SafeCustomerPaymentsTests.cs, SafeZaloMiniAppTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: database/migrations/112-seller-consent-otp.sql (mở rộng CK_POC_Purpose thêm SELLER_CONSENT; bảng mới dbo.CustomerConsents)
- Thứ tự chạy: sau 111
- Preflight / Verify / Rollback: database/scripts/209-verify-seller-consent-otp.sql / database/scripts/210-rollback-seller-consent-otp.sql
- Execution: EXECUTED 2026-12-14T16:09:35Z qua Invoke-TAMigrations.ps1 (precheck NOT_APPLIED; dry-run PASS, rollback NOT_APPLIED, trancount 0; gates 1191 PASS; VERIFY_STATUS=PASS)

## Test và kết quả
- dotnet build TAPortal.sln -c Release: 0 lỗi.
- Safe tests: 1191/1191 PASS (SafeSellerConsentTests 6 test mới; SafeInvoiceDraftConfirmTests thêm test tự ký quá hạn).
- codec unittest OK; codec validate chỉ báo đường dẫn publish của máy khác (có sẵn); git diff --check OK.

## Publish
- Project: TACustomerPortal.Web, TAPortal.Webhooks, TAPortal.Web (Integrations đổi)
- Destination (chỉ từ config):
- Trạng thái: DEPLOYED 2026-12-14 ~16:12Z, source 429ebb91; invoice artifact 74bf21154a0aab2462d3aaad02dcb24ec8c66f5d743865318f9366c343df8880, portal 68d9eb170bf659e612e6fcecae62393a84e54a9dacdc90acca5bb335a556b5e5, webhooks adcddabc58927f85d07d4fc096fc51443d36b406c44c632ba4726108304e488a; health 200 cả 3; customer.css mới đã phục vụ; /consents 302 về đăng nhập; webhook version 429ebb91, database ok
- Artifact SHA256:
- Smoke test:

## Git
- Branch: feature/legal-compliance
- Commit SHA:
- PR:
- Merge: vào main (fast-forward)
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Ảnh hưởng mọi doanh nghiệp: kết nối hóa đơn, bật tự động, liên kết ngân hàng mới phải xác nhận OTP; bản nháp chờ người mua quá 2 ngày tự ký. Cần operator đồng ý trước khi chạy migration và deploy.
- Brand rule: văn bản trên app không ghi "T.A", chỉ dẫn Điều 16 Điều khoản sử dụng và MST.
- Chưa có màn hình TA Portal xem danh sách xác nhận (dbo.CustomerConsents).
- Trang hoadontudong.vn (quy trình khiếu nại, chân trang đủ thông tin) không nằm trong repo này.

## Bổ sung 2026-12-14 (operator): bước đầu dashboard và tab trạng thái
- Cài đặt ban đầu trên Tổng quan: bước 1 mới "Xác nhận pháp lý" (mở /consents), mỗi văn bản là một mục kiểm; ẩn khi dịch vụ xác nhận chưa đăng ký (MODIFY Models/SetupProgress.cs, Controllers/DashboardController.cs).
- Trang Xác nhận pháp lý: dòng tổng "Đã hoàn thành x/3", 3 tab (xanh lá = đã xác nhận, đỏ = chưa), mở tab đầu tiên còn thiếu hoặc tab của bước đang cần; ô đồng ý ở tab ẩn vẫn được gửi (MODIFY Views/Consents/Index.cshtml, wwwroot/css/customer.css, wwwroot/js/customer.js).
- Test: SafeSellerConsentTests kiểm tab đỏ/xanh, dòng tổng và bước legal đứng trước company; Safe tests 1191/1191 PASS. Không có migration. Chỉ deploy invoice.
- DEPLOYED invoice 3842f3d8 lúc 2026-12-14 16:26Z, artifact 94a727687e344bb345fd213244a68182086a242d8b4bef6157ced83ca50f12f8, health 200; customer.css có cp-consent-tab, customer.js có data-cp-consent-tab.

## Bổ sung 2026-12-14 (operator): ZNS "Hoàn tất xác nhận pháp lý"
- Mẫu ZNS 683520 "TA - Hoan tat xac nhan phap ly" đăng ký trên ZBS 14/12/2026 (Đang duyệt): customer_name, shop_name, tax_code, status ("Đã xác nhận pháp lý thành công"), confirmed_time (HH:mm:ss dd/MM/yyyy giờ VN); nút "Xem xác nhận" → https://app.hoadontudong.vn/consents.
- Khi lần xác nhận làm đủ 3 văn bản (trước đó còn thiếu), gửi 1 tin tới số nhận mã OTP qua kênh Zalo OA hệ thống. Lỗi gửi (mẫu chưa duyệt, kênh tắt) chỉ ghi log SELLER_CONSENT_ZNS_FAILED, không chặn xác nhận.
- Admin Cài đặt thông báo → Zalo OA hệ thống: ô mới "Mã mẫu ZNS hoàn tất xác nhận pháp lý" (consentTemplateId); để trống dùng 683520.
- File: Integrations Notifications.cs, NotificationService.cs (SystemConsentTemplateIdAsync), ZaloOaChat.cs (ConsentDoneZns); Web Services/SellerConsents.cs (ISellerConsentNotice, ZnsSellerConsentNotice), ConsentsController.cs, Program.cs; test ConfirmingTheLastDocumentSendsTheDoneMessageOnce. Safe tests 1192/1192 PASS. Deploy invoice, portal, webhooks.
- DEPLOYED 4087ab56 lúc 2026-12-14 16:57Z: invoice 5d4cb1b4fafd85fb8a102154deae4a69a3520164573bac9ed6a9c6c6b436d220, portal 82d11a9e731029045bb12a084436c295d6a22baa0183c1fb87c0e28e80b819d3, webhooks 0dec37c7994351495a6d8ad642a1a2628a4e7406ae922dc50b92fbcb2d5c2f11; health 200 cả 3.
