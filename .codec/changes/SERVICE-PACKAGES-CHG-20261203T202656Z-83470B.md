# Change SERVICE-PACKAGES-CHG-20261203T202656Z-83470B

- Feature ID: `SERVICE-PACKAGES`
- Change ID: `SERVICE-PACKAGES-CHG-20261203T202656Z-83470B`
- Created UTC: 2026-12-03T20:26:56.093899+00:00
- Tiêu đề: Pay page invoice: full-screen zoom viewer and copy lookup code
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
Operator 2026-12-04 (public payment page /pay/{token}, after the invoice is issued): the invoice preview could not be opened full size, and the lookup code had no copy button.

## Changes
- `Views/Pay/Index.cshtml`: tapping the invoice (or "Xem toàn màn hình") opens a full-screen layer with zoom 100/150/200/300%, scrollable, closed by "Đóng" or Esc; pages are drawn at >= 1800 px wide so zoom stays sharp. "Mã tra cứu" gets the existing copy button (`data-cp-copy-text`).
- `wwwroot/css/customer.css`: styles for the full-screen layer.
- Test: SafeCustomerProductsTests checks the layer, zoom button and copy button.

## Gates
Release build 0 errors; Safe tests 1118/1118 passed.
