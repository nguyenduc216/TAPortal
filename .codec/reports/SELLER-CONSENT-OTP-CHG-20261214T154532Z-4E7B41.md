# CODEC DELIVERY REPORT — SELLER-CONSENT-OTP-CHG-20261214T154532Z-4E7B41

Feature ID: `SELLER-CONSENT-OTP`
Change ID: `SELLER-CONSENT-OTP-CHG-20261214T154532Z-4E7B41`

1. Mục tiêu và kết quả thực tế: xác nhận pháp lý bằng OTP Zalo (3 văn bản, lưu thời điểm), chặn kết nối hóa đơn/ngân hàng khi chưa xác nhận, tự ký bản nháp quá 2 ngày, dòng pháp lý trên trang thanh toán; bộ văn bản giấy ở D:\T.A\hoa-don-tu-dong\phap-ly.
2. Danh sách file cập nhật (relative + nếu cần absolute): xem .codec/changes/SELLER-CONSENT-OTP-CHG-20261214T154532Z-4E7B41.md
3. Database `TAPortalSys`: migration path + thứ tự + trạng thái NOT_EXECUTED/OPERATOR_CONFIRMED: database/migrations/112-seller-consent-otp.sql sau 111; NOT_EXECUTED.
4. Build/test: lệnh, pass/fail/not run: Release build 0 lỗi; Safe tests 1191/1191 PASS; codec unittest OK; git diff --check OK.
5. Publish: project, destination đã duyệt, artifact SHA256, status: NOT_PUBLISHED (chờ operator).
6. Git: branch, commit SHA, PR, merge SHA hoặc PENDING_APPROVAL: feature/legal-compliance; merge PENDING_APPROVAL.
7. Rủi ro/rollback/việc operator cần làm: ảnh hưởng mọi doanh nghiệp (xác nhận OTP trước khi kết nối mới; tự ký nháp sau 2 ngày). Rollback: deploy bản trước rồi chạy 210.
8. Bằng chứng kiểm tra (URL/log, không có secrets): kết quả test local.
