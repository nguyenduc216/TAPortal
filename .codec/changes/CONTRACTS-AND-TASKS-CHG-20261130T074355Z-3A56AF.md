# Change CONTRACTS-AND-TASKS-CHG-20261130T074355Z-3A56AF

- Feature ID: `CONTRACTS-AND-TASKS`
- Change ID: `CONTRACTS-AND-TASKS-CHG-20261130T074355Z-3A56AF`
- Created UTC: 2026-11-30T07:43:55.010504+00:00
- Tiêu đề: Trang đăng nhập mobile: header navy, thẻ form nổi; mô tả và ảnh khi chia sẻ link
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-11-30: "chỉnh sửa lại giao diện đăng nhập trên mobile cho đẹp hơn, hiện tại 1 màu trắng bóc, khi share link chưa có nội dung miêu tả ngắn về hệ thống".
- Trang đăng nhập (≤ 991.98px): header navy (cùng gradient với khối thương hiệu desktop) có logo vuông trong ô trắng bo góc, "T.A Portal" và dòng phụ; thẻ form trắng bo 20px, đổ bóng, nổi lên mép dưới header; hiện lại "Chào mừng trở lại!"; ô nhập cao 46px; nút Đăng nhập bo góc có bóng vàng; ba ý Tin cậy / Hiệu quả / Đồng hành ở cuối trang. Desktop không đổi.
- Chia sẻ link (Zalo, Facebook...): `_Layout.cshtml` có `meta description`, Open Graph (og:title = tiêu đề trang, og:description, og:url, og:image `/images/og-share.png` 1200×630, og:locale vi_VN) và twitter:card. Trang có thể đặt `ViewData["Description"]` riêng.
- Ngoài phạm vi: Customer Portal (đã có OG riêng ở trang thanh toán).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TAPortal.Web/Views/Account/Login.cshtml`, `src/TAPortal.Web/Views/Shared/_Layout.cshtml`, `src/TAPortal.Web/wwwroot/css/ta-admin.css`
- ADD `src/TAPortal.Web/wwwroot/images/og-share.png` (1200×630, dựng từ `ta-logo.png`)

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Không có migration (NOT_APPLICABLE).

## Test và kết quả
- Preview cục bộ (TAPortal.Web, chuỗi kết nối giả, chỉ GET trang đăng nhập): 375×812 hiển thị header navy + thẻ form; 1280×760 giữ bố cục 2 cột cũ. HTML có đủ thẻ og:*, `/images/og-share.png` trả 200.

## Publish
- Project: TAPortal.Web (target `portal`), qua `deploy/windows/Deploy-TARemote.ps1 -Target portal`
- Destination (chỉ từ config): `src\publish\deployed-TAPortal.Web` → TA.Portal
- Trạng thái: DEPLOYED 2026-11-30 08:03:32Z (giờ server 15:03:32), health 200
- Source commit: d51f291 (80ddfb0 + merge origin/main c9b8f71)
- Artifact SHA256: e29bcacef511e2dfc160a85b0316fb34b05ad7c5a3386a34411a2e1a4a5d4712
- Package SHA256: B826C914D903A25D2EBFEA1905C1DA66FB9963AE08AF51260054E00DEB9BB128
- Smoke test (prod): /Account/Login có og:title/description/url/image (https), /images/og-share.png 200 image/png.

## Git
- Branch: feature/login-mobile-polish (cắt từ origin/main)
- Commit SHA: 80ddfb0 (source), d51f291 (merge origin/main)
- PR:
- Merge: fast-forward vào main sau deploy (standing authorization 2026-11-05)
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Zalo/Facebook lưu cache bản xem trước theo link: link đã chia sẻ trước đó có thể vẫn hiện bản cũ cho tới khi cache hết hạn; link chia sẻ mới hiện mô tả + ảnh mới.
- Gate `codec.py validate` báo "Publish path violates fixed convention" do đường dẫn worktree khác `D:\T.A\TAPortal\TAPortal` (lỗi môi trường, Deploy-TARemote đã bỏ qua đúng loại này).
