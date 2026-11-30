# CODEC DELIVERY REPORT — CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T162525Z-DC1C92

Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T162525Z-DC1C92`

1. Mục tiêu và kết quả thực tế: hướng dẫn sử dụng từng bước (product tour) trong Hóa đơn tự động cho 5 trang: Tổng quan, Đơn hàng & QR, Tạo đơn hàng, Cài đặt thanh toán, Hóa đơn điện tử. Đã chạy được và kiểm trên DemoHost (desktop + 375px).
2. Danh sách file cập nhật: xem `.codec/changes/CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T162525Z-DC1C92.md` mục "File thay đổi".
3. Database `TAPortalSys`: NOT_APPLICABLE (không có migration).
4. Build/test: Release build 0 error; Safe 880/880 PASS; nhóm Tour/UI/Brand/Neutrality 40/40 PASS sau chỉnh cuối; codec unittest OK; `git diff --check` sạch.
5. Publish: TACustomerPortal.Web — NOT_PUBLISHED / NOT_DEPLOYED.
6. Git: `feature/customer-tour`; merge PENDING_APPROVAL.
7. Rủi ro/rollback/việc operator cần làm: chỉ thêm JS/CSS/thuộc tính view; rollback = deploy lại bản trước. Operator xác nhận deploy `invoice` và merge main.
8. Bằng chứng kiểm tra: DemoHost http://127.0.0.1:5288 (dữ liệu giả), console không lỗi; ảnh chụp trong phiên làm việc.

## Findings ledger
| ID | Project | Module | Severity | Problem | Root Cause | Fix | Files | Test | Status |
|---|---|---|---|---|---|---|---|---|---|
| T1 | TACustomerPortal.Web | Tour | LOW | Bước giữa màn hình không làm tối trang | Bóng đổ của phần tử kích thước 0 không hiện | Nền tối cho `.cp-tour.is-centered`, ẩn spot | customer.css | DemoHost | VERIFIED |
| T2 | TACustomerPortal.Web | Tour | LOW | Thẻ hướng dẫn của mục menu che menu | Ưu tiên đặt bên dưới | `side: 'right'` cho bước menu | cp-tour.js | DemoHost | VERIFIED |
