# Change TAX-INVOICE-DOWNLOAD-CHG-20261130T165538Z-BB4857

- Feature ID: `TAX-INVOICE-DOWNLOAD`
- Change ID: `TAX-INVOICE-DOWNLOAD-CHG-20261130T165538Z-BB4857`
- Created UTC: 2026-11-30T16:55:38.785855+00:00
- Tiêu đề: Per-customer download and check of input/output e-invoices from the GDT portal
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
- Operator 2026-11-30: tải hóa đơn đầu vào/đầu ra từ hoadondientu.gdt.gov.vn cho công việc nội bộ; "chỉ làm trong TA portal", "ở TA Portal sẽ đi theo từng khách hàng", "phân hệ kiểm tra và tải riêng".
- Quyết định: captcha do nhân viên tự nhập. Operator đề nghị dùng OCR; agent không làm phần tự giải captcha, operator đồng ý dùng captcha nhập tay.
- Trong phạm vi: tab "Hóa đơn cổng thuế" trong hồ sơ khách hàng (đăng nhập bằng tài khoản EINVOICE_PORTAL của khách ở Tài khoản hệ thống, tải danh sách mua vào/bán ra theo kỳ tối đa 93 ngày, chia theo tháng, phân trang 50, lưu theo khách hàng, tải XML gốc, ZIP XML theo kỳ, kiểm tra trạng thái); menu "Hóa đơn cổng thuế" tổng hợp khách hàng.
- Ngoài phạm vi: hóa đơn máy tính tiền (sco-query cần captcha mỗi trang), xuất Excel, tải tự động theo lịch.
- API cổng thuế là API nội bộ của trang web GDT (không công bố): `/captcha`, `/security-taxpayer/authenticate`, `/query/invoices/{sold|purchase}`, `/query/invoices/export-xml`. Luồng tham khảo từ repo công khai dieutx/hddt-downloader-windows (docs/HAR_ANALYSIS.md); code C# tự viết.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `src/TAPortal.Web/Services/TaxInvoices/GdtInvoicePortal.cs` (HTTP client GDT, không log HTTP)
- ADD `src/TAPortal.Web/Services/TaxInvoices/TaxInvoiceModels.cs` (mapping JSON, nhãn trạng thái, quy tắc kiểm tra, chia kỳ)
- ADD `src/TAPortal.Web/Services/TaxInvoices/TaxInvoiceStore.cs` (ADO.NET; audit bền vững TAX_INVOICE_PORTAL_LOGIN trước khi dùng mật khẩu)
- ADD `src/TAPortal.Web/Services/TaxInvoices/TaxInvoiceSync.cs` (phiên GDT trong bộ nhớ theo nhân viên + khách hàng, 30 phút)
- ADD `src/TAPortal.Web/Controllers/CustomerTaxInvoiceActions.cs`, `src/TAPortal.Web/Controllers/TaxInvoicesController.cs`
- ADD `src/TAPortal.Web/Models/TaxInvoiceViewModels.cs`, `src/TAPortal.Web/Views/Customers/TaxInvoices.cshtml`, `src/TAPortal.Web/Views/TaxInvoices/Index.cshtml`, `src/TAPortal.Web/wwwroot/js/ta-taxinvoice.js`
- MODIFY `src/TAPortal.Web/Program.cs`, `src/TAPortal.Web/Security/AdminPermissions.cs` (TAXINVOICES.VIEW/SYNC, module, landing), `src/TAPortal.Web/Models/CustomerWorkspaceModels.cs` (tab), `src/TAPortal.Web/Views/Customers/_Workspace.cshtml`, `src/TAPortal.Web/Views/Shared/_Layout.cshtml` (menu, script), `src/TAPortal.Web/wwwroot/css/ta-admin.css`
- ADD `database/migrations/078-customer-tax-invoices.sql`, `database/scripts/143-verify-customer-tax-invoices.sql`, `database/scripts/144-rollback-customer-tax-invoices.sql`
- ADD `tests/TACustomerPortal.Tests/SafeAdminTaxInvoiceTests.cs` (10 test, không SQL, không mạng)

## Migration SQL
- Database: TAPortalSys
- Script: `database/migrations/078-customer-tax-invoices.sql` (bảng dbo.CustomerTaxInvoices, dbo.CustomerTaxInvoiceSyncs; quyền TAXINVOICES.VIEW, TAXINVOICES.SYNC cấp cho SYS_ADMIN; marker A0000078-0000-4000-8000-000000000078)
- Thứ tự chạy: sau 077
- Verify: `database/scripts/143-verify-customer-tax-invoices.sql`; Rollback: `database/scripts/144-rollback-customer-tax-invoices.sql`
- Execution: **EXECUTED** 2026-11-30T17:16:18Z qua `deploy/windows/Invoke-TAMigrations.ps1 -Plan "078:143:144"`. Pre-check NOT_APPLIED → dry-run (migration PASS, rollback NOT_APPLIED, @@TRANCOUNT=0) → pre-check lại NOT_APPLIED → backup đầy đủ gần nhất 1409 phút (trong 24 giờ) → gates 936/936 → chạy thật VERIFY_STATUS=PASS. Log: `.codec/reports/TAX-INVOICE-DOWNLOAD-CHG-20261130T165538Z-BB4857-migrations-20261130T171448Z.log`.

## Test và kết quả
- `dotnet restore TAPortal.sln`: OK
- `dotnet build TAPortal.sln -c Release --no-restore`: 0 Error(s)
- Safe tests `FullyQualifiedName~TACustomerPortal.Tests.Safe`: 936/936 PASS (gồm 10 test mới SafeAdminTaxInvoiceTests)
- `python -m unittest discover -s .codec/tools -p test_codec.py`: OK
- `python .codec/tools/codec.py validate`: exit 1 vì "Publish path violates fixed convention: TAPortal.Webhooks / TAWebsite.Web"; lỗi có sẵn trên main, `.codec/config.json` không đổi; Deploy-TARemote coi là cảnh báo.
- `git diff --check`: OK
- Chưa thử với cổng thuế thật (cần tài khoản khách hàng và captcha do người nhập).

## Publish
- Project: TAPortal.Web (target `portal`, https://portal.tuvangiaiphapta.vn/)
- Trạng thái: **DEPLOYED** 2026-11-30T17:18:25Z qua `deploy/windows/Deploy-TARemote.ps1 -Target portal -MigrationsApplied` (audit PASSED, Safe tests 936/936)
- Source commit: 1d2eab602be2aaaf9e35564cfaae05665b625e3a
- Artifact manifest SHA256: d4431bd51095102558aec9bbe99b19e9c97a5a97f451cbd7d3df8b0519fbdb4e (131 files)
- Package SHA256: 32C896BB9B4003983EF1AB205F77AA771F17D126B327AF68ADEDF8509E68F743
- Server: backup `C:\TADeploy\backups\portal-20261201-001820`, health HTTP 200
- Smoke: từ máy chủ production gọi https://hoadondientu.gdt.gov.vn/api/captcha → HTTP 200, có key và SVG (không đăng nhập).

## Git
- Branch: feature/tax-invoice-download (cắt từ origin/main 363c1ee)
- Source commit: 1d2eab6
- Merge: fast-forward vào main sau commit hồ sơ này (SHA trong lời bàn giao)

## Rủi ro, quyết định và việc còn lại
- API GDT không chính thức, có thể đổi bất cứ lúc nào: lỗi báo bằng thông báo tiếng Việt, dữ liệu đã nhận được giữ lại, mỗi lần tải ghi ở dbo.CustomerTaxInvoiceSyncs.
- Mật khẩu khách hàng chỉ giải mã trong bộ nhớ khi đăng nhập, sau audit bền vững; token GDT chỉ nằm trong IMemoryCache (khóa theo nhân viên + khách hàng), không ghi DB/log. HttpClient GDT dùng RemoveAllLoggers.
- Ảnh captcha (SVG của GDT) chỉ hiển thị qua `<img src="data:image/svg+xml;base64,...">` nên script trong SVG không chạy.
- Một lần tải tối đa 93 ngày; XML tối đa 80 file/75 giây mỗi lần, phần còn lại tải bằng nút "Tải XML còn thiếu".
- Việc còn lại: hóa đơn máy tính tiền, xuất Excel, kiểm tra trạng thái hoạt động của MST người bán.
