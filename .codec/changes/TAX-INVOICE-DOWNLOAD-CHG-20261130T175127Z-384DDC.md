# Change TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC

- Feature ID: `TAX-INVOICE-DOWNLOAD`
- Change ID: `TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC`
- Created UTC: 2026-11-30T17:51:27Z
- Tiêu đề: Cash-register (SCO) invoices with per-page CAPTCHA, Excel and XML export
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
- Operator 2026-12-01: "Làm luôn cả hóa đơn máy tính tiền và xuất excel / xml".
- Hóa đơn máy tính tiền (`/sco-query`): cổng thuế bắt captcha mới cho mỗi trang và mỗi truy vấn tối đa 10 ngày (có lúc ít hơn). Làm theo từng lượt: nhân viên gõ captcha, hệ thống tải 1 trang (50 hóa đơn), hiện ngay captcha kế tiếp (fetch JSON), cho tới khi hết kỳ/chiều. Kỳ chia ≤ 10 ngày trong từng tháng; khi GDT báo "không được lớn hơn N ngày" thì chia lại kỳ còn lại theo N. Tiến độ giữ trong bộ nhớ cùng phiên GDT (theo nhân viên + khách hàng). Captcha vẫn do người nhập.
- XML của hóa đơn máy tính tiền lấy từ `/sco-query/invoices/export-xml`.
- Excel (`TaxInvoiceExcel`): sheet "Mua vào", "Bán ra" (tiền là số, loại hóa đơn, trạng thái, kiểm tra) và "Chi tiết hàng hóa" đọc từ XML đã lưu (HHDVu: tên hàng, ĐVT, SL, đơn giá, chiết khấu, thành tiền, thuế suất). Không dùng gói ngoài; chữ luôn là inline string, không thành công thức. XML đọc với DtdProcessing.Prohibit.
- ZIP XML chia thư mục MuaVao/ BanRa/ (máy tính tiền trong MayTinhTien/).
- Form tải: nút "Tải hóa đơn điện tử", "Tải hóa đơn máy tính tiền", "Chỉ đăng nhập".

## File thay đổi
- ADD `database/migrations/079-tax-invoice-source.sql`, `database/scripts/145-verify-tax-invoice-source.sql`, `database/scripts/146-rollback-tax-invoice-source.sql`
- ADD `src/TAPortal.Web/Services/TaxInvoices/TaxInvoiceExport.cs`
- MODIFY `src/TAPortal.Web/Services/TaxInvoices/GdtInvoicePortal.cs` (GdtInvoiceSource, captcha trang SCO, đọc giới hạn ngày), `TaxInvoiceModels.cs` (Source, Chunks), `TaxInvoiceStore.cs` (cột Source, chống trùng khi chạy song song), `TaxInvoiceSync.cs` (ScoJob), `src/TAPortal.Web/Controllers/CustomerTaxInvoiceActions.cs` (mode, TaxInvoiceScoStep, TaxInvoiceScoCancel, TaxInvoiceExcel, ZIP thư mục), `src/TAPortal.Web/Models/TaxInvoiceViewModels.cs`, `src/TAPortal.Web/Views/Customers/TaxInvoices.cshtml`, `src/TAPortal.Web/wwwroot/js/ta-taxinvoice.js`
- MODIFY `tests/TACustomerPortal.Tests/SafeAdminTaxInvoiceTests.cs` (15 test)

## Migration SQL
- Database: TAPortalSys
- Script: `database/migrations/079-tax-invoice-source.sql` (cột dbo.CustomerTaxInvoices.Source varchar(10) NOT NULL DEFAULT 'QUERY', CK_CTI_Source QUERY/SCO), chạy sau 078
- Verify: `database/scripts/145-verify-tax-invoice-source.sql`; Rollback: `database/scripts/146-rollback-tax-invoice-source.sql`
- Execution: **EXECUTED** 2026-11-30T18:11:36Z qua `deploy/windows/Invoke-TAMigrations.ps1 -Plan "079:145:146"`. Pre-check NOT_APPLIED → dry-run (migration PASS, rollback NOT_APPLIED, @@TRANCOUNT=0) → pre-check lại NOT_APPLIED → backup gần nhất 1461 phút (quá 24 giờ) nên đã tạo `TAPortalSys-predeploy-20261130T180649Z.bak` (COPY_ONLY, CHECKSUM, VERIFYONLY OK) → gates 943/943 → chạy thật VERIFY_STATUS=PASS. Log: `.codec/reports/TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC-migrations-20261130T180649Z.log`.

## Test và kết quả
- restore OK; Release build 0 Error(s); Safe tests 941/941 PASS (15 SafeAdminTaxInvoiceTests); codec unittest OK; git diff --check OK; codec validate: lỗi publish path có sẵn trên main (không do change này).

## Publish
- Project: TAPortal.Web (target `portal`)
- Trạng thái: **DEPLOYED** 2026-11-30T18:18:07Z qua `deploy/windows/Deploy-TARemote.ps1 -Target portal -MigrationsApplied`
- Source commit: 4f06f90ba360bcc72386c13b5953974aa57a1499 (47c7728 + merge origin/main b3d0040)
- Artifact manifest SHA256: 0d9199c04bd0bef1758e1d6000b2a2ab0d06330fb2351db9e0316b2ab5ef9344
- Package SHA256: 83CE97971551C1912DD465303B401B16AA41BEAECB2D9B631746FC7FA3707120
- Server: backup `C:\TADeploy\backups\portal-20261201-011801`, health HTTP 200

## Git
- Branch: feature/tax-invoice-download
- Merge: origin/main (b3d0040) merged vào nhánh tại 4f06f90; main fast-forward tới commit hồ sơ này (SHA trong lời bàn giao)

## Rủi ro, quyết định và việc còn lại
- Hóa đơn máy tính tiền cần 1 captcha cho mỗi 50 hóa đơn và mỗi kỳ ≤ 10 ngày: khách nhiều hóa đơn máy tính tiền sẽ tốn nhiều lượt nhập.
- Excel giới hạn 50 000 dòng tổng hợp và 3 000 file XML cho sheet chi tiết mỗi lần xuất.

## Sửa lỗi sau deploy (2026-12-01)
- Operator: "Không thấy mã capcha" (ảnh: khung captcha đứng ở "Đang lấy mã captcha…").
- Nguyên nhân: shell admin (ta-shell.js) thay nội dung trang tại chỗ rồi phát `ta:load`; ta-taxinvoice.js chỉ chạy một lần khi tải trang đầu nên mở tab từ trang khác thì không gắn khung captcha. IIS log xác nhận không có request /Customers/TaxInvoiceCaptcha; máy chủ gọi GDT /api/captcha vẫn HTTP 200.
- Sửa: khởi tạo lại sau mỗi `ta:load` (mỗi phần tử một lần, data-ta-bound); test SafeAdminTaxInvoiceTests.ScriptSetsUpAgainAfterEveryShellSwap. Safe tests 944/944.
- Deploy portal: commit ec06963 (+ merge origin/main f62665b tại 02b4ee1), artifact 01bd40d471ae088a11325c65f8c3440b7f1ba0872b5586bd286346287f7fdf1d, package 768B9E6A4CAFEDE7FF5A965FB2542682BA1122B35B8090CAA68088CB2B65DCA8, DEPLOYED, không có migration.
