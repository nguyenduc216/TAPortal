# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T150657Z-6BF733

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T150657Z-6BF733`
- Created UTC: 2026-12-02T15:06:57+00:00
- Tiêu đề: Đơn hàng: lịch sử (ai tạo, QR, hủy, hóa đơn, tin Zalo/email và nội dung)
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-02: mỗi đơn có phần lịch sử (ẩn, bấm mới hiện): ai tạo đơn, tạo khi nào; Zalo OA đã gửi tin cho khách chưa, nội dung là gì.

- Trang chi tiết đơn: khối "Lịch sử đơn hàng" (thẻ `<details>`), mới nhất trước: tạo đơn (người tạo), tạo mã QR / lỗi tạo QR (người bấm hoặc
  hệ thống tự tạo lại), nhận chuyển khoản, ghi nhận tay (người ghi), tin báo khách (email/ZNS, kèm nội dung), tin Zalo OA gửi mã QR / hóa đơn
  (người gửi hoặc tự động, số nhận, nội dung đúng như đã gửi; gửi không được thì ghi lý do), xuất hóa đơn, gửi hóa đơn qua email, hủy đơn.
- Bảng mới `dbo.CustomerOrderEvents` ghi từ 2026-12-02; tin Zalo gửi trước đó chỉ hiện thời gian (nội dung không được lưu).
- Ghi lịch sử không bao giờ làm hỏng thao tác chính (lỗi ghi được bỏ qua).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/088-customer-order-events.sql`, `database/scripts/163-verify-customer-order-events.sql`, `database/scripts/164-rollback-customer-order-events.sql`
- ADD `src/TAPortal.Integrations/OrderEventLog.cs`, `src/TACustomerPortal.Web/Models/OrderHistory.cs`, `src/TACustomerPortal.Web/Views/Orders/_OrderHistory.cshtml`
- MODIFY `src/TAPortal.Integrations/Notifications/ZaloOaChat.cs`, `src/TACustomerPortal.Web/Services/PaymentStore.cs`, `src/TACustomerPortal.Web/Services/OrderPayments.cs`,
  `src/TACustomerPortal.Web/Services/RecurringBilling.cs`, `src/TACustomerPortal.Web/Controllers/OrdersController.cs`, `src/TACustomerPortal.Web/Views/Orders/Details.cshtml`
- ADD `tests/TACustomerPortal.Tests/SafeOrderHistoryTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script: `database/migrations/088-customer-order-events.sql` (sau 087). Tạo bảng mới; không đổi bảng/dòng cũ.
- Verify: `database/scripts/163-verify-customer-order-events.sql`. Rollback: `database/scripts/164-rollback-customer-order-events.sql`.
- Execution: 088 EXECUTED 2026-12-02T15:15:48Z (dry-run PASS, VERIFY_STATUS=PASS)

## Test và kết quả
- `SafeOrderHistoryTests` (2 test). Safe tests 1004/1004.

## Publish
- Project: TACustomerPortal.Web (`invoice`), TAPortal.Webhooks (`webhooks`)
- Trạng thái: DEPLOYED invoice + webhooks 2026-12-02 15:18 UTC, source c91d8f6, artifact invoice f981bb36d08599aa3d6710fadcc3518c555603580558dd7b2b3e4c57ed1f9687, webhooks 0152f9aa116b85cf2ce1ebedc840545196465bfc58828d7275766e199f36abe6, health 200.

## Git
- Branch: feature/oa-popup-steps (từ origin/main), đẩy thẳng main.

## Bổ sung 2026-12-02 (operator: cách thanh toán, hóa đơn trong lịch sử)
- Thanh toán: cách khớp (QR riêng của đơn / QR tĩnh - chuyển khoản khớp theo nội dung / phiếu thu gộp / đối soát tay bởi ai), ngân hàng, mã giao dịch, nội dung chuyển khoản, ghi chú đối soát.
- Mã QR: ghi rõ QR động riêng của đơn hay QR tĩnh.
- Hóa đơn: mọi kết quả từ SqlOrderInvoiceStore ghi vào lịch sử (đã xuất + số + mã tra cứu, nháp, lỗi / tự thử lại, email).
- Safe tests 1005/1005. DEPLOYED invoice + webhooks + portal 2026-12-02 16:33 UTC, source 8cf42ca, artifacts invoice e4c4c0e8fb807fc3ea914388f7b8696dcd3d5efb6c5902f3a9d22fd77f187a19, webhooks 78987f8909ac8762f68572f2d430045786d4b590285bf7bd7c09804cc2723b30, portal 7fb036118fa2b2643d05afc3c1c0f5bcb95963a17d194eaea728612664fe398b, health 200.

## Rủi ro, quyết định và việc còn lại
- Chưa ghi: sửa đơn nháp, đổi thông tin xuất hóa đơn của người mua (đã hiện ở mục riêng), phiếu thu gộp.
