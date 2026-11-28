# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T144417Z-7472ED

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T144417Z-7472ED`
- Created UTC: 2026-11-28T14:44:17.186938+00:00
- Tiêu đề: One-off data: copy T.A Portal customers into the TVGPTA invoice-app customer list
- Trạng thái: EXECUTED

## Yêu cầu và phạm vi
Operator (2026-11-28): chép danh sách khách hàng T.A Portal (dbo.Customers) sang danh sách khách hàng của doanh nghiệp "Tư vấn giải pháp T.A" (mã TVGPTA) trên app Hóa đơn tự động (dbo.CustomerBuyers); khách đã có thì không thêm.
- Nguồn: 50 khách T.A Portal, bỏ TVGPTA và TA (chính công ty T.A), bỏ TODOX và SUNSHINE (đã có, trùng mã số thuế). Đã thêm 46.
- Cách chép: giữ mã khách của Portal (VD AGRISEA); tên và tên đơn vị = tên Portal; MST, email, điện thoại, địa chỉ chép nguyên; ghi chú "Chép từ T.A Portal (mã X) ngày 28/11/2026".
- Loại khách: MST 10 số (hoặc chi nhánh 10-3) là Doanh nghiệp (39); còn lại là Hộ kinh doanh (7: 6 dùng số CCCD 12 số làm MST, LYCHUOTBACH chưa có MST).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- Không có file code. Script dữ liệu chạy một lần, đã xóa, không commit (quy tắc không đưa migration dữ liệu vào git).

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: 072-ta-portal-customers-to-tvgpta.sql (verify 131, rollback 132), số 072/131/132 giữ chỗ, file đã xóa
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: EXECUTED 2026-11-28 14:50:58Z qua `Invoke-TAMigrations.ps1 -Plan "072:131:132"` tại HEAD 98bfa58. Pre-check NOT_APPLIED; dry-run thêm 46 rồi hoàn tác 46, afterMigration=PASS, afterRollback=NOT_APPLIED; backup mới `TAPortalSys-predeploy-20261128T144431Z.bak` (đã verify); gates PASS; real run VERIFY_STATUS=PASS. Log: `.codec/reports/CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T144417Z-7472ED-migrations-20261128T144431Z.log`.

## Test và kết quả
- Kiểm sau khi chạy (chỉ đọc): TVGPTA có 50 khách đang dùng, 46 dòng chép (39 doanh nghiệp, 7 hộ kinh doanh), không trùng MST, không có T.A.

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
- Khách mới thêm vào T.A Portal sau này không tự chép sang; cần chạy lại hoặc nhập tay.
- Dữ liệu chưa mở trên giao diện app.
