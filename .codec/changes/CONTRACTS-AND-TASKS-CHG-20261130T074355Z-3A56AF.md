# Change CONTRACTS-AND-TASKS-CHG-20261130T074355Z-3A56AF

- Feature ID: `CONTRACTS-AND-TASKS`
- Change ID: `CONTRACTS-AND-TASKS-CHG-20261130T074355Z-3A56AF`
- Created UTC: 2026-11-30T07:43:55.010504+00:00
- Tiêu đề: Trang đăng nhập mobile: header navy, thẻ form nổi; mô tả và ảnh khi chia sẻ link
- Trạng thái: PLANNED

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

## Rủi ro, quyết định và việc còn lại
