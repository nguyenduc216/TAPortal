# Change INVOICE-DRAFT-CONFIRM-CHG-20261209T160453Z-EE4A36

- Feature ID: `INVOICE-DRAFT-CONFIRM`
- Change ID: `INVOICE-DRAFT-CONFIRM-CHG-20261209T160453Z-EE4A36`
- Created UTC: 2026-12-09T16:04:53.747961+00:00
- Tiêu đề: Hoa don nhap cho khach xac nhan truoc khi ky phat hanh
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-09: đơn chọn "xuất hóa đơn nháp" → sau khi chuyển khoản, người mua nhận link hóa đơn (cùng link trang thanh toán `/pay/<token>#invoice`), trang hiện HÓA ĐƠN NHÁP và nút "Xác nhận hóa đơn chính xác" (có hộp xác nhận "Đồng ý"). Đồng ý → hệ thống ký phát hành bản nháp và gửi lại link (cùng link, giờ hiện hóa đơn chính). Dùng chung mẫu ZNS hóa đơn, gửi 2 lần (nháp, rồi hóa đơn chính).
Mặc định đã chốt với operator: có nút "Thông tin chưa đúng" (ghi lý do, báo người bán); nhắc người mua 1 lần sau 1 ngày; không ký được (không có chữ ký số từ xa, hoặc nhà cung cấp qua đối tác) thì đơn giữ bản nháp "đã xác nhận" để người bán ký. Chỉ bản nháp tạo có chủ đích mới chờ người mua; bản nháp do ký lỗi vẫn chỉ người bán thấy.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/107-invoice-draft-confirm.sql`, `database/scripts/199-verify-invoice-draft-confirm.sql`, `database/scripts/200-rollback-invoice-draft-confirm.sql`
- MODIFY `src/TAPortal.Integrations/Tingee/OrderInvoices.cs` (InvoiceBuyerChecks, IOrderInvoiceStore.AwaitBuyerCheckAsync/BuyerCheckAsync, OrderInvoicer.BuyerConfirmAsync, ManualDraft)
- MODIFY `src/TAPortal.Integrations/Tingee/SqlOrderInvoiceStore.cs` (WAITING khi tạo nháp, câu trả lời người mua, xóa trạng thái khi hủy nháp)
- MODIFY `src/TAPortal.Integrations/OrderEventLog.cs` (INVOICE_BUYER_OK, INVOICE_BUYER_WRONG, ZALO_INVOICE_DRAFT)
- MODIFY `src/TAPortal.Integrations/Notifications/ZaloOaChat.cs` (DraftCaption, InvoiceIssuedZns.DraftData, ZaloOaDraftInvoice, DraftInvoicesAsync/MarkDraftSentAsync, SendDraftInvoicesAsync + nhắc 1 ngày)
- MODIFY `src/TACustomerPortal.Web/Services/PaymentStore.cs` (Order.InvoiceBuyerCheck/At/Note)
- ADD `src/TACustomerPortal.Web/Services/PayInvoiceView.cs`
- MODIFY `src/TACustomerPortal.Web/Controllers/PayController.cs` (invoice.pdf cho bản nháp của người mua; POST invoice/confirm, invoice/wrong)
- MODIFY `src/TACustomerPortal.Web/Views/Pay/Index.cshtml`, `wwwroot/css/customer.css` (khung HÓA ĐƠN NHÁP, dấu chìm BẢN NHÁP, nút xác nhận + hộp Đồng ý, form báo sai)
- MODIFY `src/TACustomerPortal.Web/Views/Orders/Details.cshtml`, `Models/OrderHistory.cs` (người bán thấy trạng thái xác nhận, lịch sử đơn)
- ADD `tests/TACustomerPortal.Tests/SafeInvoiceDraftConfirmTests.cs`; MODIFY `SafeCustomerEInvoiceTests.cs` (memory store), `SafeReleaseRegressionTests.cs` (2 action ẩn danh mới đã review)

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script: `database/migrations/107-invoice-draft-confirm.sql` (sau 106). Thêm 3 cột nullable vào dbo.CustomerOrders và bảng mới dbo.ZaloOaInvoiceDraftSends; không đổi dòng nào.
- Verify: `database/scripts/199-verify-invoice-draft-confirm.sql`; Rollback: `database/scripts/200-rollback-invoice-draft-confirm.sql`
- Execution: EXECUTED 2026-12-09T16:28:20Z qua Invoke-TAMigrations.ps1 (precheck NOT_APPLIED; dry-run exit 0, afterMigration PASS, afterRollback NOT_APPLIED, trancount 0; gates 1169 Safe PASS; real run VERIFY_STATUS=PASS). Log: .codec/reports/INVOICE-DRAFT-CONFIRM-CHG-20261209T160453Z-EE4A36-migrations-20261209T162714Z.log

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi.
- Safe tests: 1169/1169 PASS (7 test mới trong SafeInvoiceDraftConfirmTests).
- `python -m unittest discover -s .codec/tools -p test_codec.py`: OK.
- `python .codec/tools/codec.py validate`: FAIL do đường dẫn publish trong config (`D:\T.A\TAPortal\TAPortal\src\publish`) khác thư mục repo trên máy này; lỗi có sẵn, main cũng FAIL giống hệt. Không thuộc thay đổi này.
- `git diff --check`: OK.

## Publish
- Project: TACustomerPortal.Web, TAPortal.Web, TAPortal.Webhooks (Integrations đổi)
- Trạng thái: DEPLOYED 2026-12-09 ~16:34Z, source ee98b5e1; invoice artifact 5996dfda2dd1c6f5c4bcdd9eb48187ef4bffacf056ebcc1e21b9f2c0f4f0e0e9, portal 2979ab3fb9856c140ed1fd715227991faf0955552deed063e63d8aed7cbdd38c, webhooks 2249391037909b43c89a24dffe2aea5e4a279ea875a381163d0c5b2ba96a30d9; health HTTP 200 cả 3
- Smoke test: app.hoadontudong.vn 302 (đăng nhập), /pay token sai 404, portal 302, webhook 200

## Git
- Branch: feature/invoice-draft-confirm
- Merge: PENDING_APPROVAL

## Rủi ro, quyết định và việc còn lại
- Ảnh hưởng mọi doanh nghiệp đang dùng chế độ nháp: người mua của họ sẽ bắt đầu nhận tin ZNS/OA bản nháp. Cần operator đồng ý trước khi chạy migration và deploy.
- Mẫu ZNS hóa đơn được dùng chung cho bản nháp (operator chọn); tham số invoice_no = "Bản nháp - chờ xác nhận". Nội dung cố định của mẫu do Zalo duyệt: operator kiểm tra lại câu chữ.
- Đọc PDF bản nháp chưa ký từ EasyInvoice: dùng cùng API người bán đang dùng để xem bản nháp; chưa thử trên production (NOT_VERIFIED).
- Không tự ký sau X ngày (chưa có quyết định); chỉ nhắc 1 lần.
