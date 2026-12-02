# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T212236Z-F0D69D

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T212236Z-F0D69D`
- Created UTC: 2026-12-02T21:22:36.035846+00:00
- Tiêu đề: Zalo OA tự trải nghiệm: lời chào bước 1, danh sách lựa chọn bước 2, link mời có sẵn số điện thoại
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-03 (phần C kế hoạch tự trải nghiệm, brochure chỉ có QR của OA T.A):
- Quan tâm OA → lời chào: cảm ơn, mời xác thực số điện thoại (BƯỚC 1: HD-số điện thoại → mã 6 số qua Zalo → nhắn lại; hoặc HD-mã liên kết).
- Xác thực xong (mã 6 số hoặc mã liên kết) → OA gửi các đơn đang chờ của số đó rồi BƯỚC 2: danh sách 1. Đăng ký dùng Hóa đơn tự động,
  2.. các sản phẩm của doanh nghiệp dùng chung OA được đánh dấu "Hiện trong lựa chọn Zalo OA" (3 gói của T.A). Khách nhắn số để nhận
  link, MENU để xem lại.
- Link kèm ?z= (dbo.ZaloOaInvites, 7 ngày) mang số đã xác thực: trang đăng ký điền sẵn số; trang bán hàng điền sẵn số và thông tin
  khách hàng của chính doanh nghiệp bán theo số đó (chỉ khi có link đã xác thực, không theo số gõ tay).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD `database/migrations/092-zalo-oa-onboarding.sql`, `database/scripts/171-verify-zalo-oa-onboarding.sql`, `database/scripts/172-rollback-zalo-oa-onboarding.sql`
- MODIFY Integrations `ZaloOaChat.cs` (lời chào, menu, chọn số, link mời), `NotificationService.cs` (SharedTaxCodesAsync);
  Customer Portal `OrderPageStore.cs`, `AccountController.cs`, `Register.cshtml`, `SaleController.cs`, `ProductSales.cs`, `Sale/Index.cshtml`,
  sản phẩm (store, model, controller, Edit view: ô "Hiện trong lựa chọn của Zalo OA", chỉ hiện cho doanh nghiệp dùng chung OA).
- Tests: `SafeZaloOaChatTests` (menu, chọn số, MENU). Safe tests 1012/1012.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path: database/migrations/092-zalo-oa-onboarding.sql (verify 171, rollback 172)
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: 092 EXECUTED (xem log migrations trong .codec/reports)

## Test và kết quả

## Publish
- Project:
- Destination (chỉ từ config):
- Trạng thái: DEPLOYED invoice + webhooks + portal 2026-12-02 21:37 UTC, source 520e918, health 200. Migration 092 EXECUTED 2026-12-02T21:34:15Z.
- Artifact SHA256:
- Smoke test:

## Git
- Branch:
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
