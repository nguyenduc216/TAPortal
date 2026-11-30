# Change CONTRACTS-AND-TASKS-CHG-20261130T091304Z-19EE45

- Feature ID: `CONTRACTS-AND-TASKS`
- Change ID: `CONTRACTS-AND-TASKS-CHG-20261130T091304Z-19EE45`
- Created UTC: 2026-11-30T09:13:04+00:00
- Tiêu đề: Trang đăng nhập vỡ trên điện thoại khi tabler.min.css không tải được: CSS dự phòng, nén và cache file tĩnh
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-11-30 (ảnh chụp ứng dụng đã cài trên Android): "giao diện ... lên điện thoại nó bị vỡ này, ... cái hình nó cũng không được tràn hết bên trên này, với lại không có nút tải luôn".
- Nguyên nhân: ảnh khớp đúng trang khi `tabler.min.css` (550 KB, server gửi không nén, không có Cache-Control) không tải được: body còn margin 8px (header không tràn mép), ô mật khẩu tràn khỏi thẻ (không có box-sizing), các khoảng cách mb-* mất.
- `ta-admin.css`: vài quy tắc Tabler mà trang đăng nhập cần (body margin, box-sizing, mb-*, form-label, form-control, form-check, btn), bọc trong `:where()` (độ ưu tiên 0) nên Tabler vẫn thắng khi tải được.
- `Program.cs`: nén Brotli/Gzip chỉ cho CSS/JS/SVG (HTML không nén, tránh BREACH); file tĩnh có `?v=` (asp-append-version) được `Cache-Control: public, max-age=31536000, immutable`.
- Nút "Tải ứng dụng": ẩn có chủ đích khi đang mở bằng ứng dụng đã cài (display-mode standalone); không đổi.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TAPortal.Web/Program.cs`, `src/TAPortal.Web/wwwroot/css/ta-admin.css`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Không có migration (NOT_APPLICABLE).

## Test và kết quả
- Prod 360×780 khi tắt tabler.min.css: tái hiện đúng ảnh lỗi. Preview cục bộ sau sửa: tắt và bật Tabler đều cho header tràn mép, ô nhập 288px trong thẻ 328px.
- Header cục bộ: tabler.min.css?v= → `Content-Encoding: br`, `Cache-Control: public, max-age=31536000, immutable`; /Account/Login vẫn `no-store`, không nén.
- Gates: restore OK; build Release 0 lỗi; Safe tests 901/901; codec unittest OK; git diff --check OK.

## Publish
- Project: TAPortal.Web (target `portal`), qua `deploy/windows/Deploy-TARemote.ps1 -Target portal`
- Trạng thái: DEPLOYED 2026-11-30 09:21:18Z (giờ server 16:21:18), health 200
- Source commit: 4603a39
- Artifact SHA256: c554328b3c63be339e168f7533b4bc3169297cd66d0166810f88bc9e9d15ce40 (130 file)
- Package SHA256: 0E8728707D2AB125105B44801DB4937DBB164446DFC334491CDA2192B1196A07
- Smoke test (prod): tabler.min.css?v= trả `content-encoding: br` (101.737 byte thay vì 554.833), `cache-control: public, max-age=31536000, immutable`; /Account/Login `no-store`, không nén; 360×780 khi tắt Tabler: header tràn mép, ô mật khẩu nằm trong thẻ.

## Git
- Branch: feature/login-mobile-polish (fast-forward theo origin/main 7bcdbfb)
- Commit SHA: f8130b6 (source), 4603a39 (codec)
- Merge: fast-forward vào main sau deploy (standing authorization 2026-11-05)

## Rủi ro, quyết định và việc còn lại
- Nén Brotli mức mặc định (Fastest) trên server cho lần tải đầu; sau đó trình duyệt giữ cache theo URL có hash.
