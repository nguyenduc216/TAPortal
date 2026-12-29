# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261229T093439Z-068262

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261229T093439Z-068262`
- Created UTC: 2026-12-29T09:34:39.332918+00:00
- Tiêu đề: Noi dung don hang tren anh QR thanh toan
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-29: ảnh QR "Yêu cầu thanh toán" ghi thêm nội dung đơn hàng ngay dưới dòng "Mã đơn hàng".
- Dòng mới "Nội dung đơn hàng": tên từng dòng hàng, mỗi dòng hàng một hàng chữ; số lượng khác 1 thì kèm "× SL đơn vị"; quá 20 dòng thì ghi "… và N dòng khác".
- Áp dụng cho ảnh tải/sao chép ở trang đơn, trang /pay và /pay/<token>/qr.png (ảnh gửi Zalo). Không đổi thẻ xem trước link và ảnh phiếu thu gộp.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY `src/TACustomerPortal.Web/Services/QrPicture.cs`, `Views/Orders/Details.cshtml`, `wwwroot/js/customer.js`
- MODIFY `tests/TACustomerPortal.Tests/SafeCustomerPayPageTests.cs`

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_REQUIRED

## Test và kết quả
- Build Release 0 lỗi; Safe tests 1207/1207 PASS (1 test mới); test_codec OK. Xem ảnh vẽ ở server và ở trình duyệt với đơn 1 dòng và 3 dòng.

## Publish
- Project: TACustomerPortal.Web
- Destination (chỉ từ config):
- Trạng thái: DEPLOYED 2026-12-29 09:36Z, source fa1a7494, backup invoice-20261229-163636
- Artifact SHA256: cbd5bda99386637c6c3fdf39ff8aca683b70ff0a3214c28c9d8849621446fd0a
- Smoke test: health HTTP 200

## Git
- Branch: feature/qr-noi-dung
- Commit SHA: fa1a7494
- PR:
- Merge: MERGED vào main (fast-forward)
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
