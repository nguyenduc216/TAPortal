# Change SERVICE-PACKAGES-CHG-20261203T142109Z-5749EA

- Feature ID: `SERVICE-PACKAGES`
- Change ID: `SERVICE-PACKAGES-CHG-20261203T142109Z-5749EA`
- Created UTC: 2026-12-03T14:21:09.775430+00:00
- Tiêu đề: Giá gói là giá sản phẩm bán gói (menu Zalo OA, trang bán hàng)
- Trạng thái: IN_PROGRESS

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
