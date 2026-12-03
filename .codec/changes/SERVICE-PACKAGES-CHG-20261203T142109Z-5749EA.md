# Change SERVICE-PACKAGES-CHG-20261203T142109Z-5749EA

- Feature ID: `SERVICE-PACKAGES`
- Change ID: `SERVICE-PACKAGES-CHG-20261203T142109Z-5749EA`
- Created UTC: 2026-12-03T14:21:09.775430+00:00
- Tiêu đề: Giá gói là giá sản phẩm bán gói (menu Zalo OA, trang bán hàng)
- Trạng thái: DONE

## Yêu cầu và phạm vi
Operator 2026-12-03 hỏi danh sách gói trong menu Zalo OA có chạy theo giá cài trên hệ thống không; menu đọc tên/giá/đơn vị
của sản phẩm (dbo.CustomerProducts, danh mục Hóa đơn tự động của T.A), không đọc giá gói (dbo.ServicePackages). Operator: "Cho đồng bộ".
- Lưu gói ở Admin (tạo/sửa) hoặc gắn sản phẩm bán gói: sản phẩm gắn với gói nhận Price = giá gói, PriceIncludesTax = 1
  (giá gói đã gồm VAT). Chỉ cập nhật dòng khác giá; cùng giao dịch với lần lưu, ghi số dòng vào nhật ký (productsRepriced).
- Đơn hàng đã tạo giữ số tiền của chúng. Giá riêng theo người mua (CustomerBuyerPrices) không đổi.
- Không có migration. Dữ liệu hiện tại không bị sửa: sản phẩm của gói CO-BAN đang 50.000 đ (gói 499.000 đ) chỉ đổi khi
  operator lưu lại gói đó.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TAPortal.Shared/ServicePackages.cs (SyncSaleProductPriceSql, gọi trong SavePackageAsync và SetSaleProductAsync)
- MODIFY src/TAPortal.Web/Views/ServicePackages/Edit.cshtml (ghi chú dưới ô giá và ở mục bán qua Zalo OA)
- MODIFY tests/TACustomerPortal.Tests/SafeServiceIntegrationTests.cs (ThePackagePriceIsThePriceOfTheProductSellingIt)

## Migration SQL (KHÔNG tự chạy)
- NOT_APPLICABLE: không đổi schema.

## Test và kết quả
- dotnet build TAPortal.sln -c Release: 0 lỗi.
- Safe*: 1111 đạt + 1 test mới sửa lại cách cắt chuỗi, chạy lại SafeServiceIntegrationTests 11/11 đạt.

## Publish
- Project: TAPortal.Web (thay đổi Shared; Customer/Webhooks không dùng hai hàm này nhưng đóng gói cùng thư viện)
- Destination (chỉ từ config): Deploy-TARemote.ps1 target portal
- Trạng thái: xem report

## Git
- Branch: feature/service-packages-accounts
- Merge: theo OPERATOR STANDING AUTHORIZATION (2026-11-05)

## Rủi ro, quyết định và việc còn lại
- Sửa giá trực tiếp ở danh mục sản phẩm vẫn được, nhưng lần lưu gói sau sẽ đưa về giá gói.

## Publish / Deploy (2026-12-03 ~14:37 UTC, source commit 39d625d)
| Target | Project | Artifact SHA256 | Package SHA256 | Kết quả |
|---|---|---|---|---|
| portal | TAPortal.Web | 7a22abe7f13b8f3b4e3118b836bfd365c4e5b5d5e7727cfca453471d9009f604 | 1AB417A4EFCAE3546B2BDCDD585C384AFE99DB360AC5C95731248F4BA33BE090 | DEPLOYED |
| invoice | TACustomerPortal.Web | 48afb66b0976df7c34af1cccb4882d74524b69e07b27720d34a212de845f93ed | 5EA35C56A004220700E0E4182545AE07C012F2D680A5E5CEC1AD223A575C29CC | DEPLOYED |
| webhooks | TAPortal.Webhooks | 9bc34a59af43575e944a44fbdb74582c37a4dd9c4877e858a6e90c7a5b36da81 | 6D99F3A3C7650C0C58F7FEF4A00006CE1F86312F358272963B01A9C935FE6817 | DEPLOYED (health 200) |
Trạng thái change: DONE.
