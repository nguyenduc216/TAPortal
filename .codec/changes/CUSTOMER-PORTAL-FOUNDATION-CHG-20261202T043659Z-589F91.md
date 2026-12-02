# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T043659Z-589F91

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T043659Z-589F91`
- Created UTC: 2026-12-02T04:36:59.880912+00:00
- Tiêu đề: Thu định kỳ: bảng lịch gửi QR hằng tháng qua Zalo, tab công nợ
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-02: đơn lặp lại hằng tháng (học phí, phí hội viên) cần một bảng xem lại hằng tháng; "cập nhật thẻ" là sửa
thông tin kế hoạch thu của từng khách (số tiền, nội dung); gửi qua Zalo và có trạng thái gửi; khách có công nợ nằm ở một thẻ
riêng, có thể chuyển về bảng tháng hiện tại để chỉ làm QR cho 1 tháng; nội dung tự đổi theo tháng. Tạm thời làm trên bảng,
tập trung chức năng này trước.

Đã làm (Customer Portal, menu Thanh toán → "Thu định kỳ", `/recurring`):
- Kế hoạch ("thẻ") mỗi khách: khách hàng, nội dung có `{thang}`/`{nam}`, số tiền đã gồm VAT, thuế suất, ngày gửi hằng tháng; thêm/sửa trong hộp thoại, tạm ngưng / thu trở lại.
- Ba thẻ: "Tháng MM/YYYY" (chọn tháng, trước/sau), "Công nợ" (khách còn đơn chưa trả, chưa tạo QR tháng này), "Tạm ngưng".
- Bảng tháng: tick nhiều dòng → "Tạo QR", "Gửi Zalo", "Tạo QR và gửi Zalo" (hiệu lực QR 1–30 ngày). Mỗi khách một đơn/tháng, tạo bằng đúng luồng đơn + QR hiện có (mô tả và dòng hàng = nội dung tháng); gửi bằng "Gửi QR qua Zalo" hiện có; trạng thái gửi (Chưa tạo QR / Chưa gửi / Đã gửi lúc… / Gửi lỗi + lý do) lưu theo khách và tháng; trạng thái Zalo của khách hiển thị ở từng dòng.
- Thẻ Công nợ: liệt kê đơn còn nợ, nút "Thu gộp công nợ" (mở phiếu thu gộp có sẵn) và "Chỉ thu tháng này" (chuyển sang bảng tháng, nợ cũ giữ nguyên; có nút "Về Công nợ").
- Sửa thẻ sau khi đã tạo QR không đổi đơn đã tạo (QR mang số tiền); áp dụng cho các tháng chưa tạo QR. Đơn đã hủy thì tạo lại được.
- Nội dung chuyển khoản trong QR vẫn là mã đơn để tiền về tự khớp.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/086-recurring-billing.sql`, `database/scripts/159-verify-recurring-billing.sql`, `database/scripts/160-rollback-recurring-billing.sql`
- ADD `src/TACustomerPortal.Web/Services/RecurringStore.cs`, `src/TACustomerPortal.Web/Services/RecurringBilling.cs`
- ADD `src/TACustomerPortal.Web/Models/RecurringModels.cs`, `src/TACustomerPortal.Web/Controllers/RecurringController.cs`, `src/TACustomerPortal.Web/Views/Recurring/Index.cshtml`
- MODIFY `src/TACustomerPortal.Web/Program.cs` (DI), `src/TACustomerPortal.Web/Views/Shared/_Layout.cshtml` (menu), `src/TACustomerPortal.Web/wwwroot/css/customer.css`
- ADD `tests/TACustomerPortal.Tests/SafeRecurringTests.cs`

## Migration SQL
- Database: TAPortalSys
- Script: `database/migrations/086-recurring-billing.sql` (sau 085). Tạo 2 bảng mới `dbo.CustomerRecurringPlans`, `dbo.CustomerRecurringRuns`; không đổi bảng/dòng cũ.
- Verify: `database/scripts/159-verify-recurring-billing.sql` (VERIFY_STATUS=PASS). Rollback: `database/scripts/160-rollback-recurring-billing.sql`.
- Execution: 086 EXECUTED 2026-12-02T05:03:48Z (dry-run PASS; backup TAPortalSys-predeploy-20261202T045846Z.bak). Lần chạy thử đầu DRY_RUN_FAILED vì trùng tên FK_CRP_Customer, đã đổi tên ràng buộc; DB không đổi.

## Test và kết quả
- `SafeRecurringTests` (3 test): nội dung theo tháng, ngày gửi tháng ngắn, luồng bảng tháng / công nợ / tạo QR / gửi Zalo / tạm ngưng, quyền MEMBER.
- Thử trên DemoHost (dữ liệu giả, 127.0.0.1): tạo QR + gửi Zalo cho 2 khách, chuyển khách công nợ sang tháng, hộp thoại sửa thẻ.

## Publish
- Project: TACustomerPortal.Web (target `invoice`)
- Trạng thái: DEPLOYED invoice 2026-12-02 05:15 UTC, source 9c8a614, artifact SHA256 5528e9d1f46c1015290ddf142c3b795d0abaef9edc77182795da9f82067f29a0, health 200. Backup server: `C:\TADeploy\backups\invoice-20261202-121521`.

## Git
- Branch: feature/recurring-orders (từ origin/main 5a6e135)
- Merge: main fast-forward tới f3892a5 (2026-12-02).

## Rủi ro, quyết định và việc còn lại
- Chưa tự nhắc theo lịch (ngày gửi chỉ để sắp xếp và đánh dấu "Đến hạn"); chưa nhập/xuất Excel; chưa gộp nợ cũ vào QR tháng (dùng "Thu gộp công nợ").
- Gửi Zalo chỉ tới khách đã kết nối Zalo OA và nhắn tin trong 7 ngày (giới hạn của Zalo), giống nút "Gửi QR qua Zalo" trên đơn.
