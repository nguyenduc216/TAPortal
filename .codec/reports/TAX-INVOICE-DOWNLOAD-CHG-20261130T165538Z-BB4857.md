# CODEC DELIVERY REPORT — TAX-INVOICE-DOWNLOAD-CHG-20261130T165538Z-BB4857

Feature ID: `TAX-INVOICE-DOWNLOAD`
Change ID: `TAX-INVOICE-DOWNLOAD-CHG-20261130T165538Z-BB4857`

1. Mục tiêu và kết quả thực tế: tab "Hóa đơn cổng thuế" theo từng khách hàng và menu tổng hợp trong TAPortal.Web. Đăng nhập hoadondientu.gdt.gov.vn bằng tài khoản EINVOICE_PORTAL của khách, captcha do nhân viên nhập. Tải danh sách mua vào/bán ra, XML gốc, ZIP XML, kiểm tra trạng thái hóa đơn.
2. Danh sách file cập nhật: xem `.codec/changes/TAX-INVOICE-DOWNLOAD-CHG-20261130T165538Z-BB4857.md`.
3. Database `TAPortalSys`: `database/migrations/078-customer-tax-invoices.sql` (verify 143, rollback 144), chạy sau 077: EXECUTED 2026-11-30T17:16:18Z (dry-run PASS, verify PASS).
4. Build/test: restore OK; Release build 0 lỗi; Safe tests 936/936 PASS; codec unittest OK; codec validate: lỗi publish path có sẵn trên main (không do change này); git diff --check OK.
5. Publish: TAPortal.Web → portal: DEPLOYED 2026-11-30T17:18:25Z, source 1d2eab6, artifact d4431bd51095102558aec9bbe99b19e9c97a5a97f451cbd7d3df8b0519fbdb4e, package 32C896BB9B4003983EF1AB205F77AA771F17D126B327AF68ADEDF8509E68F743, health HTTP 200.
6. Git: feature/tax-invoice-download, source 1d2eab6; merge fast-forward vào main.
7. Rủi ro/rollback: API GDT không chính thức; rollback DB bằng 144 (mất hóa đơn đã tải, tải lại được); rollback site bằng Deploy-TARemote -Rollback.
8. Bằng chứng kiểm tra: SafeAdminTaxInvoiceTests (fake GDT, fake store); máy chủ production gọi được /api/captcha của GDT (HTTP 200); chưa đăng nhập thử với tài khoản khách hàng thật.
