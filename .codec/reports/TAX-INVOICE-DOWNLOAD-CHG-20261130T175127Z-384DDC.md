# CODEC DELIVERY REPORT — TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC

Feature ID: `TAX-INVOICE-DOWNLOAD`
Change ID: `TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC`

1. Mục tiêu và kết quả thực tế: hóa đơn máy tính tiền (captcha từng lượt do nhân viên nhập), xuất Excel (Mua vào, Bán ra, Chi tiết hàng hóa từ XML), ZIP XML chia thư mục.
2. Danh sách file cập nhật: xem `.codec/changes/TAX-INVOICE-DOWNLOAD-CHG-20261130T175127Z-384DDC.md`.
3. Database `TAPortalSys`: `database/migrations/079-tax-invoice-source.sql` (verify 145, rollback 146), sau 078: EXECUTED 2026-11-30T18:11:36Z.
4. Build/test: restore OK; Release build 0 lỗi; Safe tests 941/941 trước merge main, 943/943 sau merge; codec unittest OK; git diff --check OK.
5. Publish: TAPortal.Web → portal: DEPLOYED 2026-11-30T18:18:07Z, source 4f06f90, artifact 0d9199c04bd0bef1758e1d6000b2a2ab0d06330fb2351db9e0316b2ab5ef9344, package 83CE97971551C1912DD465303B401B16AA41BEAECB2D9B631746FC7FA3707120, health HTTP 200.
6. Git: feature/tax-invoice-download; merge fast-forward vào main.
7. Rủi ro/rollback: rollback DB bằng 146; rollback site bằng Deploy-TARemote -Rollback.
8. Bằng chứng kiểm tra: SafeAdminTaxInvoiceTests (15 test: SCO từng lượt với captcha sai/đúng, chia kỳ, giới hạn ngày, Excel, XML chống DTD, ZIP thư mục); chưa thử với tài khoản khách hàng thật.
