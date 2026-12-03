# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T144841Z-ECCC8A

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T144841Z-ECCC8A`
- Created UTC: 2026-12-03T14:48:41.897643+00:00
- Tiêu đề: Dashboard business figures, order payment list, gym demo data (one-off 993)
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-03: chuẩn bị demo ngày 04/12 — dữ liệu demo 1 khách hàng phòng gym tại Hà Nội (2 chi nhánh, sản phẩm có ảnh và QR riêng, khách hàng, giao dịch chuyển khoản 3 tháng > 700 triệu, thu định kỳ, đủ trạng thái đơn/hóa đơn, đơn nhận nhiều lần chuyển); bổ sung card thống kê trên Tổng quan (doanh thu, khách hàng, khách quay lại / đơn quay đầu, chờ thanh toán, cần đối soát, đơn thu nhiều lần, hóa đơn, thu định kỳ, sản phẩm có QR, biểu đồ doanh thu theo tuần, sản phẩm bán chạy, doanh thu theo chi nhánh); kiểm tra hiển thị các lần chuyển của một đơn.
- Kiểm tra: mỗi lần chuyển đã được ghi nhận (một dòng PaymentTransactions gắn OrderId) và hiện trong "Lịch sử đơn hàng" (thu gọn) + dòng "N lần thanh toán" ở tiến độ; chưa có danh sách rõ ràng ⇒ thêm bảng "Các lần thanh toán" (thời gian, số tiền, hình thức, mã GD, lũy kế) trong thẻ Thanh toán của chi tiết đơn.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD src/TACustomerPortal.Web/Services/DashboardStats.cs (IDashboardStatsStore, SqlDashboardStatsStore — chỉ đọc)
- ADD src/TACustomerPortal.Web/Views/Dashboard/_BusinessStats.cshtml
- MODIFY src/TACustomerPortal.Web/Controllers/DashboardController.cs (số liệu cho OWNER/ADMIN; lỗi đọc không chặn trang)
- MODIFY src/TACustomerPortal.Web/Program.cs (đăng ký store)
- MODIFY src/TACustomerPortal.Web/Views/Dashboard/Index.cshtml, Views/Orders/Details.cshtml, wwwroot/css/customer.css
- ADD tests/TACustomerPortal.Tests/SafeDashboardStatsTests.cs

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- One-off data 993 (KHÔNG commit theo quy tắc no-data-migrations): migrations/993-gym-demo-data.sql, verify scripts/993, rollback scripts/994 — dữ liệu giả lập công ty FitLife (2 workspace, 3 người dùng, 20 sản phẩm có ảnh + trang bán hàng QR, 139 khách, 503 đơn, 502 giao dịch, 23 gói thu định kỳ). Không có dữ liệu khách hàng thật.
- Dry-run lần 1, 2: DRY_RUN_FAILED (CK_CPF_LegalForm; cột CustomerTourReads.CustomerId trong rollback) — không để lại gì (pre-check lại NOT_APPLIED). Lần 3: DRY_RUN_PASSED.
- Lần chạy thật 1 (14:51Z): dừng ở gate Safe tests (test mới sai kỳ vọng), không chạy thật. Đã sửa test.
- Lần chạy thật 2 (15:08Z): pre-check NOT_APPLIED → dry-run PASS/NOT_APPLIED, @@TRANCOUNT=0 → backup full 556 phút (<24h) → gates PASS (1118 Safe) → REAL RUN VERIFY_STATUS=PASS ⇒ **EXECUTED**. File 993/994 đã xóa khỏi working tree, không commit.
- Kiểm tra chỉ đọc sau khi chạy (Invoke-TAReadQuery, truy vấn của SqlDashboardStatsStore): doanh thu 90 ngày 2 workspace ≈ 713 triệu (3 tháng ≈ 726 triệu), truy vấn chạy đúng trên SQL Server 2014.

- One-off 971 (verify 971, rollback 972; không commit): operator yêu cầu thay ảnh vẽ của 20 sản phẩm demo bằng ảnh chụp thật từ mạng (Openverse: StockSnap CC0, Wikimedia/Flickr CC BY; danh sách nguồn ở documents/demo-gym/NGUON-ANH.txt ngoài repo). Cập nhật dòng có sẵn — chỉ là sản phẩm demo của 993, theo yêu cầu trực tiếp của operator. Pre-check NOT_APPLIED → dry-run PASS/NOT_APPLIED → gates PASS (1118) → REAL RUN PASS ⇒ **EXECUTED** 2026-12-03T16:12Z. Trang /sp/{token} hiển thị ảnh mới.

## Test và kết quả
- dotnet build Release: 0 lỗi. Safe tests: 1118 passed (thêm SafeDashboardStatsTests).

## Publish
- Project: TACustomerPortal.Web (target invoice, app.hoadontudong.vn)
- Trạng thái: DEPLOYED 2026-12-03T15:18Z (server 22:18), Deploy-TARemote, source 84e96c9, server backup invoice-20261203-221801
- Artifact SHA256: e05552602f0b33028931eba5f21eb2163d38860524af2b18ccbc7aaf65a850c6; package 3CFF338E036DF7429034B0208AE7B5696F0E34489413F566141D3A9039B16699
- Smoke test: health 200; /sp/{token} trang bán hàng sản phẩm demo, ảnh và qr.png HTTP 200

- Bổ sung 2026-12-04: 10 thẻ số liệu Tổng quan chia 3 nhóm 4 + 4 + 2 (quy tắc operator 2026-11-13: mỗi nhóm thẻ một hàng, tối đa 4 thẻ chia đều; trước đó 10 thẻ trượt ngang, che mất một nửa). Source 11181e3, DEPLOYED invoice 2026-12-04 (artifact dfd26bf468b3bcf2c2a7ebf324dec82c4697a302e6ea8715cc96c3f1f097436a, package 404B0E6256F7FF74CBAF3D9356B9998E5DAF6B04C1D9E727094BD7EB03A05476).

## Git
- Branch: feature/gym-demo
- Commit SHA: 84e96c9
- PR:
- Merge: main fast-forward
- Merge SHA: 84e96c9

## Rủi ro, quyết định và việc còn lại
- Dữ liệu demo dùng tài khoản ngân hàng giả (không liên kết dịch vụ thanh toán): xem đơn, QR, lịch sử, thống kê đều được; tạo QR mới/khách đặt qua trang bán hàng sẽ báo lỗi liên kết ngân hàng. Hóa đơn chỉ là trạng thái trên đơn (chưa kết nối phần mềm hóa đơn): nút xem PDF/bản nháp sẽ không mở được.
- Đồng bộ khách T.A (TaCustomerSyncWorker) sẽ thêm 2 workspace FitLife vào danh sách khách của T.A — cần dọn khi xóa dữ liệu demo (rollback 994 + gỡ liên kết).
- Số liệu kinh doanh chỉ hiện với OWNER/ADMIN; nhân viên (STAFF) không thấy doanh thu.
