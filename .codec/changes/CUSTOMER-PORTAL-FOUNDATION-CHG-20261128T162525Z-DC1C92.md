# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T162525Z-DC1C92

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T162525Z-DC1C92`
- Created UTC: 2026-11-28T16:25:25.411151+00:00
- Tiêu đề: Huong dan su dung tung buoc (product tour) trong Hoa don tu dong
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-11-28: tham khảo kiểu hướng dẫn từng bước (product tour / coach marks) của các phần mềm hóa đơn khác ("Thả hóa đơn vào đây", 3 of 8, Quay lại / Tiếp (Enter), "Đánh dấu đã đọc, không hiển thị lại") và áp dụng cho Hóa đơn tự động. Operator chọn "Chỉ làm app khách": tour cố định trong code, không có màn soạn tour bên T.A Portal.

Phạm vi: chỉ `TACustomerPortal.Web`. Không đổi Shared, không SQL.
- Trang có tour: Tổng quan (8 bước), Đơn hàng & QR (4), Tạo đơn hàng (6), Cài đặt thanh toán (4), Hóa đơn điện tử (4).
- Trang bị làm tối, khoanh vùng phần được giới thiệu; thẻ hướng dẫn có tiêu đề, nội dung, "n / N", Quay lại, Tiếp (Enter) / Hoàn tất, nút đóng và ô "Đánh dấu đã đọc, không hiển thị lại".
- Tự bật lần đầu mở trang; đóng mà không tick thì không bật lại trong phiên trình duyệt đó nhưng bật lại phiên sau; hoàn tất hoặc tick "đã đọc" thì không tự bật nữa. Nút "?" trên topbar (chỉ hiện ở trang có tour) xem lại bất cứ lúc nào.
- Phím: Enter / → tiếp, ← quay lại, Esc đóng; focus giữ trong thẻ (aria-modal).
- Bước nào không có phần tử (không có quyền, danh sách rỗng, menu gập trên điện thoại) thì bỏ qua. Mục menu: thẻ hiện bên phải. Màn hình ≤ 640px: thẻ dạng khung dưới đáy.
- Trạng thái đã đọc lưu localStorage theo tài khoản (`cp.tour.<username>.<tour>.v<version>`); tăng `version` của tour để hiện lại cho mọi người. Không lưu server (quyết định: không cần migration cho việc này).
- Tương thích soft navigation: khởi động lại ở `ta:load`, đóng ở `ta:before-swap`.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `src/TACustomerPortal.Web/wwwroot/js/cp-tour.js` — engine + nội dung 5 tour.
- MODIFY `src/TACustomerPortal.Web/wwwroot/css/customer.css` — style `.cp-tour*`, `.cp-tour-help`.
- MODIFY `src/TACustomerPortal.Web/Views/Shared/_Layout.cshtml` — nút "?" (`data-cp-tour-help`), `data-cp-tour` / `data-cp-tour-user` trên `<main>`, nạp `cp-tour.js` khi đã đăng nhập.
- MODIFY `src/TACustomerPortal.Web/Views/Dashboard/Index.cshtml`, `Orders/Index.cshtml`, `Orders/Create.cshtml`, `PaymentSettings/Index.cshtml`, `EInvoice/Index.cshtml` — `ViewData["Tour"]`.
- ADD `tests/TACustomerPortal.Tests/SafeCustomerTourTests.cs` — layout nạp tour, mỗi trang có tour và các mốc (anchor) các bước trỏ tới, nhãn Quay lại / Tiếp / Đánh dấu đã đọc.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: NOT_APPLICABLE (không có migration)
- Thứ tự chạy: NOT_APPLICABLE
- Preflight / Verify / Rollback: NOT_APPLICABLE
- Execution: NOT_APPLICABLE

## Test và kết quả
- `dotnet restore TAPortal.sln` + `dotnet build TAPortal.sln -c Release --no-restore`: 0 error.
- Safe tests (`FullyQualifiedName~TACustomerPortal.Tests.Safe`): 880/880 PASS (trước chỉnh CSS/JS cuối); chạy lại nhóm Tour + UiDesignSystem + Brand + PartnerNeutrality sau chỉnh: 40/40 PASS.
- `python -m unittest discover -s .codec/tools -p test_codec.py`: OK. `git diff --check`: sạch.
- Kiểm tra giao diện thật: chạy app khách với DemoHost (dữ liệu giả trong bộ nhớ, không SQL) ở 127.0.0.1:5288: tour Tổng quan tự bật, khoanh vùng và chuyển bước bằng Enter; mục menu hiện thẻ bên phải; Đơn hàng & QR đúng vị trí nút "Tạo đơn hàng"; Hóa đơn điện tử trên màn 375px hiện khung dưới đáy; tick "đã đọc" + đóng rồi tải lại thì không tự bật; nút "?" hiện; console không lỗi. Hai lỗi tìm thấy khi kiểm và đã sửa: bước giữa màn hình chưa làm tối trang; thẻ của mục menu che menu.

## Publish
- Project: TACustomerPortal.Web
- Destination (chỉ từ config): `D:\T.A\TAPortal\TAPortal\src\publish\deployed-TACustomerPortal.Web`
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256: —
- Smoke test: —

## Git
- Branch: `feature/customer-tour` (cắt từ origin/main 665f28d)
- Commit SHA: xem hand-off
- PR: —
- Merge: PENDING_APPROVAL
- Merge SHA: —

## Gộp main
- Đã gộp origin/main (e001107) vào nhánh: main đổi luồng tạo đơn (lưu đơn trước, tạo QR ở trang chi tiết; đơn giá chưa/đã gồm VAT). Nội dung tour Tạo đơn hàng / Đơn hàng & QR đã chỉnh theo, thêm bước "Đơn giá chưa gồm / đã gồm VAT" ở Cài đặt thanh toán.

## Rủi ro, quyết định và việc còn lại
- Trạng thái "đã đọc" theo trình duyệt: đổi máy thì tour hiện lại một lần (chấp nhận được; muốn đồng bộ đa thiết bị cần thêm cột/bảng + migration).
- Nội dung tour viết cứng trong `cp-tour.js`; sửa nội dung cần deploy. Màn soạn tour bên T.A Portal là phương án đã đề xuất nhưng operator chọn chưa làm.
- Việc còn lại: deploy `invoice` và merge main (chờ operator xác nhận).
