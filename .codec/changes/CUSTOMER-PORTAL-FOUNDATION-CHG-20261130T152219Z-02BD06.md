# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T152219Z-02BD06

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T152219Z-02BD06`
- Created UTC: 2026-11-30T15:22:19.816757+00:00
- Tiêu đề: In standee QR tĩnh cho từng tài khoản nhận tiền (migration 077)
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator (2026-11-30): QR theo đơn là QR động (MB xóa sau ~1 giờ) nên không in đặt quầy được; mỗi tài khoản nhận tiền cần trang "In standee": ảnh bìa (header, có gợi ý kích thước), không có ảnh thì hiện tên doanh nghiệp; logo tròn đè lên ảnh bìa như Facebook; tên, địa chỉ, hotline; chọn màu chủ đạo / màu nền; QR, ngân hàng, số tài khoản, tên người nhận; dòng nhỏ cuối "Thiết kế bởi hệ thống hoadontudong.vn".
- QR của standee: VietQR tĩnh (NAPAS 247, không số tiền, không nội dung) tạo tại máy chủ (`VietQr.Static`, CRC-16/CCITT-FALSE, đối chiếu với payload thật) vào `ReceiveAccount` (VA gốc của tài khoản, không hết hạn, giao dịch được báo về và khớp theo VA; không có mã đơn thì vào "cần xử lý"). Chỉ tài khoản ACTIVE có số nhận tiền mới có QR.
- `/Banks/Standee/{id}` (GET mọi thành viên, POST chủ/quản trị), `/Banks/StandeeBanner/{id}`; nút "In standee" ở danh sách tài khoản; xem trước trực tiếp (customer.js), in khổ A5/A4 chỉ phần standee (print CSS).
- Lưu theo (doanh nghiệp, tài khoản) trong dbo.CustomerBankStandees (migration 077); ảnh bìa PNG/JPG/WEBP theo nội dung, tối đa 2 MB, đề nghị 1200 × 400; logo lấy từ Hồ sơ doanh nghiệp; chữ để trống lấy từ hồ sơ.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/077-bank-standees.sql`, `database/scripts/141-verify-bank-standees.sql`, `database/scripts/142-rollback-bank-standees.sql`
- ADD `src/TACustomerPortal.Web/Services/StandeeStore.cs`, `src/TACustomerPortal.Web/Controllers/BanksController.Standee.cs`, `src/TACustomerPortal.Web/Views/Banks/Standee.cshtml`
- MODIFY `src/TACustomerPortal.Web/Program.cs`, `Models/PaymentModels.cs`, `Views/Banks/Index.cshtml`, `wwwroot/css/customer.css`, `wwwroot/js/customer.js`
- ADD `tests/TACustomerPortal.Tests/SafeBankStandeeTests.cs`; MODIFY `tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs` (fake store)

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: database/migrations/077-bank-standees.sql
- Thứ tự chạy: sau 076
- Preflight / Verify / Rollback: database/scripts/141-verify-bank-standees.sql / database/scripts/142-rollback-bank-standees.sql
- Execution: EXECUTED 2026-11-30 15:26Z qua `Invoke-TAMigrations.ps1 -Plan 077:141:142`. Lần 1 (15:23Z) DRY_RUN_FAILED: tên FK_CBS_Customer đã có (dbo.CustomerBranchShares), không có gì được ghi (pre-check lại NOT_APPLIED); đổi tiền tố ràng buộc sang CBSTD (commit 0eeef28). Lần 2: pre-check NOT_APPLIED, dry-run PASS/NOT_APPLIED/trancount 0, gates 926 Safe PASS, real run VERIFY_STATUS=PASS. Log: .codec/reports/CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T152219Z-02BD06-migrations-20261130T152356Z.log

## Test và kết quả
- 5 test mới `SafeBankStandeeTests`; Release build 0 lỗi; Safe tests chạy lại trước deploy.

## Publish
- Project: TACustomerPortal.Web
- Destination (chỉ từ config): invoice (TA.Invoice)
- Trạng thái: DEPLOYED 2026-11-30, source commit 6b57aea (gồm merge origin/main 2b7e31c đang chạy trên server), `Deploy-TARemote.ps1 -Target invoice -MigrationsApplied`
- Artifact SHA256: fa0c69f90a9e45507d7d35dffc6b306c544b470f19859dad27ad745d6dc0589c; package DBE2EC3BC86BFA377D51737F78256A75CDDD89F7A33F8F229E0276F472D6FB5F
- Smoke test: health HTTP 200.
- Redeploy d64c46c (QR 42%/40% khi in, khung tự cao theo nội dung; kiểm tra trên production: khung 624px không tràn, có địa chỉ + dòng giới thiệu thì cao 664px, xem trước trực tiếp đổi tên/màu đúng), artifact 28b501a9288fa4b46ab894e5d0dc3940888c7b2c742c9c76e4a383da5d27e9e7, package 67E3B581BB61FB67F4020FB00E67A304BBB57BE55D4390C98032AFE1BFB65FE6, DEPLOYED.

## Git
- Branch: feature/bank-standee (cắt từ origin/main 9d32087)
- Commit SHA: 2f2568a (code), 0eeef28 (constraint names), 6b57aea (merge)
- PR:
- Merge: fast-forward vào main
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Chưa xác nhận bằng giao dịch thật: app MB nhận chuyển khoản vào VA gốc; trang khuyên chuyển thử một khoản nhỏ trước khi in.
- Câu operator "hoadontudong.vn Gmail" hiểu là dòng "Thiết kế bởi hệ thống hoadontudong.vn".
