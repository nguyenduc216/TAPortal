# Change SERVICE-PACKAGES-CHG-20261203T233726Z-BDE2AF

- Feature ID: `SERVICE-PACKAGES`
- Change ID: `SERVICE-PACKAGES-CHG-20261203T233726Z-BDE2AF`
- Created UTC: 2026-12-03T23:37:26.459151+00:00
- Tiêu đề: Web push for a new sale page order
- Trạng thái: PLANNED

## Yêu cầu và phạm vi

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_EXECUTED

## Test và kết quả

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

## Objective
Operator 2026-12-04 "Thêm thông báo đơn mới": the seller's installed app (web push) also gets a notification when a buyer places a new order on the sale page, not only when an order receives money.

## Changes
- `TAPortal.Integrations/Notifications/CustomerPush.cs`: `CustomerPushSender.ForNewOrder` ("Đơn hàng mới {OrderNo}", buyer · item × qty · amount · Chờ thanh toán; opens the order; tag per order).
- `TACustomerPortal.Web/Services/ProductSales.cs`: after a new order and its QR are made, push to the company's devices (8 s limit, errors logged as SALE_PAGE_PUSH_FAILED, never fails the order). A reused order (refresh / second tap) sends none.
- `Views/Shared/_AppInstall.cshtml`: push description mentions new sale page orders.
- Test: SafeCustomerPushTests.ANewSalePageOrderIsPushedOnceAndOpensTheOrder.

## Gates
Release build 0 errors; Safe tests 1119/1119.

## Deploy
Commit 9e35be5 DEPLOYED: portal artifact 53a0c9dd68f602564a5a4f68a5e0341e34c0717a0fcffc0f56a0b889be05767a; invoice 317597fd7006145e089016619097dc5ace264b7c87c730175f25903c0acc6e49; webhooks 75ef0f67ee89213d51c646912e945ffdcd0c0638e08d6ff583841d5fe9dad27a. Merged to main.
