# Feature: TAX-INVOICE-DOWNLOAD

- Feature ID: `TAX-INVOICE-DOWNLOAD`
- Tên: Hóa đơn cổng thuế — tải và kiểm tra hóa đơn mua vào/bán ra của từng khách hàng từ hoadondientu.gdt.gov.vn
- Mục tiêu: nhân viên T.A tải hóa đơn đầu vào/đầu ra của khách hàng từ cổng thuế, lưu theo khách hàng, có XML gốc và đánh dấu hóa đơn cần xem lại.
- Phạm vi: TAPortal.Web (Admin): tab "Hóa đơn cổng thuế" trong hồ sơ khách hàng, menu "Hóa đơn cổng thuế". Captcha do nhân viên nhập. Ngoài phạm vi: hóa đơn máy tính tiền, tải tự động theo lịch, Customer Portal.
- Kiến trúc / bảng: dbo.CustomerTaxInvoices, dbo.CustomerTaxInvoiceSyncs (migration 078); tài khoản đăng nhập lấy từ dbo.CustomerSystemAccounts (SystemType EINVOICE_PORTAL, migration 013, AES-GCM CustomerSecrets). Quyền TAXINVOICES.VIEW, TAXINVOICES.SYNC.
- Các phụ thuộc: API nội bộ của hoadondientu.gdt.gov.vn (`TaxInvoicePortal:BaseUrl`, mặc định https://hoadondientu.gdt.gov.vn/api); khóa `CustomerSecrets:Key`.
- Trạng thái: ACTIVE

## Change history

| Change ID | Ngày UTC | Nội dung | Commit SHA | Migration | Publish | Merge |
|---|---|---|---|---|---|---|
| `TAX-INVOICE-DOWNLOAD-CHG-20261130T165538Z-BB4857` | 2026-11-30 | Tab + menu Hóa đơn cổng thuế, migration 078 | 1d2eab6 | EXECUTED (078) | DEPLOYED portal | MERGED (fast-forward) |
| `TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC` | 2026-11-30 | Cash-register (SCO) invoices with per-page CAPTCHA, Excel and XML export | 4f06f90 | EXECUTED (079) | DEPLOYED portal | MERGED (fast-forward) |
