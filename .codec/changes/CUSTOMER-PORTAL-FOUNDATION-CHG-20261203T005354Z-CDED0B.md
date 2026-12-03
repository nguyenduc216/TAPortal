# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B`
- Created UTC: 2026-12-03T00:53:54.179819+00:00
- Tiêu đề: Bán gói qua Zalo OA: thanh toán xong tự tạo tài khoản, kích hoạt gói, gửi mật khẩu và hóa đơn; tin Zalo có nút bấm
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-03: tự kích hoạt gói, gửi thông tin mật khẩu kèm link hóa đơn điện tử; các bước cần người dùng tương tác với Zalo OA phải có nút bấm (mở link mua hàng, mở link hóa đơn đã kèm mã).
- Tin Zalo OA có nút (oa.open.url): lời chào (Lấy mã liên kết), bước 2 (Đăng ký tài khoản + Mua từng gói), chọn số (Đăng ký / Mua ngay), mã QR (Mở trang thanh toán), hóa đơn (Xem hóa đơn = trang đơn hàng #invoice, Tải hóa đơn PDF), kích hoạt gói (Đăng nhập, Xem hóa đơn). Zalo từ chối tin có nút thì gửi lại dạng chữ kèm địa chỉ.
- Sản phẩm của T.A (đơn vị dùng chung OA) chọn được "Gói dịch vụ kích hoạt khi khách thanh toán".
- Webhooks: PackageSaleWorker 20 giây/lần: đơn PAID của T.A trong 7 ngày có dòng sản phẩm gắn gói → giữ chỗ (PackageSaleActivations) → tìm tài khoản theo MST (không MST: theo SĐT chủ tài khoản) hoặc tạo mới (tên đăng nhập = SĐT Zalo, mật khẩu tạm, bắt đổi khi đăng nhập) → RequestAsync + ConfirmPaidAsync mỗi đơn vị số lượng → tin Zalo kèm nút; chat đóng thì gửi mật khẩu tạm qua ZNS → ghi lịch sử đơn (che mật khẩu).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script: database/migrations/098-package-sale-activations.sql (chạy với tên 097; đổi số vì phiên SERVICE-PACKAGES cũng dùng 097/179/180) (CustomerProducts.ServicePackageId + bảng PackageSaleActivations)
- Thứ tự chạy: sau 097 (095 giữ chỗ one-off)
- Preflight / Verify / Rollback: 181 / 181 / 182
- Execution: EXECUTED 2026-12-03T01:04:57Z (pre-check NOT_APPLIED, dry-run PASS/NOT_APPLIED, gates PASS 1036 Safe, real run PASS); câu truy vấn đơn đã thanh toán chạy thử chỉ-đọc trên production OK

## Test và kết quả
- dotnet test TACustomerPortal.Tests Release: 1037 passed, 0 failed (mới: SafePackageSaleTests; SafeZaloOaChatTests kiểm nút + gửi lại khi Zalo từ chối nút).

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch:
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Bổ sung: hóa đơn người tiêu dùng (operator 2026-12-03)
- Người mua chỉ nhập SĐT trên trang bán hàng (khách hàng tên "Khách 0xxxxxxxxx") được xuất hóa đơn ghi "Người mua không lấy hóa đơn" (cả MISA/Viettel qua Tingee và EasyInvoice), không ghi tên tạm. OrderInvoiceRules.PlaceholderName/RetailName.
- One-off 992 (verify 992, rollback 993): giá sản phẩm "Gói Cơ bản" của T.A tạm 50.000đ để thử thật; không commit.

## Rủi ro, quyết định và việc còn lại
- Deploy 2766cf9 (gộp main có SERVICE-PACKAGES giai đoạn 5): invoice, webhooks, portal DEPLOYED 2026-12-03T01:09Z, health 200; main = 2766cf9.
- One-off dữ liệu 990 (verify 990, rollback 991; dùng số 9xx để không trùng phiên khác): gắn 3 sản phẩm gói của T.A với gói CO-BAN/TIEU-CHUAN/DOANH-NGHIEP; EXECUTED 2026-12-03T01:11:42Z, không commit.
- Chưa kiểm chứng trên Zalo thật: định dạng tin có nút (oa.open.url) của Zalo; nếu Zalo từ chối, hệ thống tự gửi lại dạng chữ kèm link.
- Đơn kích hoạt lỗi (FAILED) không tự chạy lại để tránh cấp gói hai lần; T.A cấp tay trong Portal.
