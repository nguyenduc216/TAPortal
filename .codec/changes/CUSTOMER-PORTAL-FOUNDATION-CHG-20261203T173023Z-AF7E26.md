# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T173023Z-AF7E26

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T173023Z-AF7E26`
- Created UTC: 2026-12-03T17:30:23Z
- Tiêu đề: Tra cứu hóa đơn /pay: thêm Xem hóa đơn online bên cạnh Tải, cùng captcha
- Trạng thái: DONE

## Yêu cầu và phạm vi
Operator 2026-12-04: "Chỉnh sửa trang này cho phép xem hóa đơn online bên cạnh việc tải hóa đơn, cả 2 đều phải nhập capcha mới thao tác được."
- Trang /pay có 2 nút trong cùng form: "Xem hóa đơn" (mode=view) và "Tải hóa đơn" (mode=download). Cả hai gửi mã tra cứu + mã
  xác nhận; kiểm captcha (dùng 1 lần) trước khi đọc hóa đơn, như trước.
- Xem: trả PDF với Content-Disposition inline (trình duyệt hiển thị); Tải: attachment như cũ.
- Không đổi rate limit, captcha, cách tìm hóa đơn.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Controllers/PayLookupController.cs
- MODIFY src/TACustomerPortal.Web/Views/PayLookup/Index.cshtml
- MODIFY tests/TACustomerPortal.Tests/SafePayLookupTests.cs

## Migration SQL (KHÔNG tự chạy)
- NOT_APPLICABLE.

## Test và kết quả
- dotnet build TAPortal.sln -c Release: 0 lỗi. Safe*: 1118/1118 đạt.

## Publish
- Project: TACustomerPortal.Web → target invoice (Deploy-TARemote.ps1). Kết quả ghi bên dưới.

## Git
- Branch: feature/service-packages-accounts
- Merge: theo OPERATOR STANDING AUTHORIZATION (2026-11-05)

## Rủi ro, quyết định và việc còn lại
- Trên một số trình duyệt Android, PDF hiển thị inline có thể vẫn bị tải về (do trình duyệt, không do server).

## Deploy (2026-12-03 17:35 UTC, source commit 53d74b9)
- invoice / TACustomerPortal.Web: DEPLOYED. Artifact 3f534494d81c49b4c8b0b0da365128bb0367e08c5dfa9fc4e0e3a083d2243d5e,
  package 22038ED79EE02AEB27A99EAB896FB6517DA4C3C69AF9181417DA36BE80133496.
- Kiểm tra trang thật https://app.hoadontudong.vn/pay: có 2 nút "Xem hóa đơn" (view) và "Tải hóa đơn" (download);
  POST mode=view với mã xác nhận sai trả lại trang báo lỗi (HTML), không trả PDF. Chưa thử với một hóa đơn thật (cần mã tra cứu của khách).
