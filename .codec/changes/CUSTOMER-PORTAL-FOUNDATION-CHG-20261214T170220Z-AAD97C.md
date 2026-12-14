# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261214T170220Z-AAD97C

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261214T170220Z-AAD97C`
- Created UTC: 2026-12-14T17:02:20.497267+00:00
- Tiêu đề: Thu gon the Hieu qua kinh doanh tren Tong quan
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-15: các thẻ Hiệu quả kinh doanh trên Tổng quan chiếm quá nhiều diện tích, làm nhỏ gọn lại. 10 thẻ gộp vào một lưới thẻ nhỏ (5 thẻ/hàng trên màn hình rộng, tự xuống hàng trên màn hình vừa, 2 thẻ/hàng trên điện thoại), chữ và icon nhỏ hơn, gợi ý 1 dòng (đầy đủ khi rê chuột). Không đổi số liệu.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Views/Dashboard/_BusinessStats.cshtml, wwwroot/css/customer.css, wwwroot/js/customer.js

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_EXECUTED

## Test và kết quả
- Release build 0 lỗi; Safe tests 1192/1192 PASS. Không có migration. Deploy invoice.

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch: feature/legal-compliance
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại

## Deploy
- DEPLOYED invoice 4068970d lúc 2026-12-14 17:04Z, artifact d68d4169fcd5156ecd1dffd431e789311c14beac57ed77bd4dcb8fadcf240aee, health 200; customer.css có cp-biz-kpis.

## Bổ sung 2026-12-15 (operator): chọn từ ngày đến ngày
- Trên Hiệu quả kinh doanh: nút nhanh 7 ngày, 30 ngày, Tháng này, Tháng trước, Năm nay và ô Từ … đến … (GET /?from=yyyy-MM-dd&to=yyyy-MM-dd#business). So với kỳ trước cùng số ngày liền trước. Mặc định 30 ngày gần nhất tính cả hôm nay; ngày cuối không quá hôm nay; tối đa 366 ngày.
- Các số liệu "90 ngày" là 90 ngày tính tới ngày cuối đã chọn; đơn chờ thanh toán, cần đối soát, hóa đơn nháp/lỗi vẫn là hiện tại; thu định kỳ là tháng hiện tại; biểu đồ 13 tuần kết thúc ở tuần của ngày cuối.
- File: Services/DashboardStats.cs (DashboardRange, SQL dùng @d30/@d60/@end), Controllers/DashboardController.cs, Views/Dashboard/_BusinessStats.cshtml, Index.cshtml, customer.css; test SafeDashboardRangeTests (2), SafeDashboardStatsTests cập nhật. SQL chạy thử chỉ đọc qua Invoke-TAReadQuery (1/12–14/12) trả đủ kết quả. Safe tests 1194/1194 PASS.
- DEPLOYED invoice 97bc14c5 lúc 2026-12-14 17:13Z, artifact 1ab35fc66466efc9e27fe013e6809cea54bbd72b035e7a6cf44434de933b8ef6, health 200; customer.css có cp-biz-range.
