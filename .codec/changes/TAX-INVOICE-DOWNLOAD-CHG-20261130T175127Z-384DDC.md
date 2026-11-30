# Change TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC

- Feature ID: `TAX-INVOICE-DOWNLOAD`
- Change ID: `TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC`
- Created UTC: 2026-11-30T17:51:27Z
- Tiêu đề: Cash-register (SCO) invoices with per-page CAPTCHA, Excel and XML export
- Trạng thái: IMPLEMENTED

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
- Execution: NOT_EXECUTED

## Test và kết quả
- restore OK; Release build 0 Error(s); Safe tests 941/941 PASS (15 SafeAdminTaxInvoiceTests); codec unittest OK; git diff --check OK; codec validate: lỗi publish path có sẵn trên main (không do change này).

## Publish
- Project: TAPortal.Web (target `portal`)
- Trạng thái: NOT_PUBLISHED

## Git
- Branch: feature/tax-invoice-download
- Merge: PENDING

## Rủi ro, quyết định và việc còn lại
- Hóa đơn máy tính tiền cần 1 captcha cho mỗi 50 hóa đơn và mỗi kỳ ≤ 10 ngày: khách nhiều hóa đơn máy tính tiền sẽ tốn nhiều lượt nhập.
- Excel giới hạn 50 000 dòng tổng hợp và 3 000 file XML cho sheet chi tiết mỗi lần xuất.
