# CODEC DELIVERY REPORT — INVOICE-DRAFT-CONFIRM-CHG-20261209T160453Z-EE4A36

Feature ID: `INVOICE-DRAFT-CONFIRM`
Change ID: `INVOICE-DRAFT-CONFIRM-CHG-20261209T160453Z-EE4A36`

A. Identification: branch `feature/invoice-draft-confirm` từ origin/main 56ce4085; máy LF (worktree TAPortal-draftconfirm-wt).
B. Audit Summary:

| ID | Project | Module | Severity | Problem | Root Cause | Fix | Files | Test | Status |
|---|---|---|---|---|---|---|---|---|---|
| F1 | TACustomerPortal.Web / Integrations | Hóa đơn nháp | MEDIUM | Người mua không xem và xác nhận được hóa đơn nháp | Chưa có chức năng | Trang /pay hiện bản nháp + xác nhận/báo sai, ký khi xác nhận, gửi Zalo 2 lần | xem change | SafeInvoiceDraftConfirmTests | FIXED |
| F2 | Codec | config | LOW | `codec.py validate` báo đường dẫn publish sai | Config ghi đường dẫn của máy cũ | Không sửa trong change này | .codec/config.json | validate | OPEN |

C. Customer Portal Account Management: NOT_APPLICABLE.
D. Admin CRUD: NOT_APPLICABLE (TAPortal.Web chỉ build lại vì Integrations đổi).
E. Changed Files: xem `.codec/changes/INVOICE-DRAFT-CONFIRM-CHG-20261209T160453Z-EE4A36.md`.
F. Database: migration 107 + verify 199 + rollback 200; EXECUTED 2026-12-09T16:28:20Z, VERIFY PASS (dry-run có rollback đạt trước).
G. Build & Tests: Release build 0 lỗi; Safe tests 1169/1169 PASS; codec unittest OK; codec validate FAIL (F2, có sẵn); git diff --check OK.
H. Admin Publish: portal DEPLOYED, artifact 2979ab3f…, health 200.
I. Customer Publish: invoice DEPLOYED artifact 5996dfda…, webhooks DEPLOYED artifact 22493910…, health 200. Source SHA ee98b5e1.
J. Security and Acceptance: 2 action ẩn danh mới (Pay.InvoiceConfirm, Pay.InvoiceWrong) chỉ mở bằng token trang, có antiforgery và rate limit "lookup", đã thêm vào danh sách review; PDF bản nháp chỉ trả cho bản nháp chờ người mua. Không secret/PII trong Git.
K. Git Delivery: push nhánh feature; merge main PENDING_APPROVAL.
L. Operator Handoff: operator đồng ý deploy 2026-12-09. Còn lại: merge main; thử thật 1 đơn chế độ nháp; quyết định có tự ký sau X ngày không.
