# Change ZALO-MINI-APP-CHG-20261202T005506Z-CB80BC

- Feature ID: `ZALO-MINI-APP`
- Change ID: `ZALO-MINI-APP-CHG-20261202T005506Z-CB80BC`
- Created UTC: 2026-12-02T00:55:06+00:00
- Tiêu đề: Liên kết Zalo OA bằng mã từ Hóa đơn tự động (1 tin nhắn)
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-02: "Qua nhiều bước nhỉ. Có thể tinh giảm được ko", rồi "Làm đi" với cách dán mã từ Tổng quan.

Luồng cũ có 3 thao tác: quan tâm OA, nhắn số điện thoại, nhắn lại mã ZNS. Luồng mới cho người dùng đã đăng nhập Hóa đơn tự động có 2 thao tác:
1. Ô "Mã liên kết" hiện ở popup bước "Quan tâm Zalo OA" trên Tổng quan, ở mục Zalo của "Cài đặt thông báo" và ở "Ứng dụng trên Zalo". Ô này lấy mã `HD-XXXXXX` cho số điện thoại của tài khoản. Mã dùng 1 lần và hết hạn sau 10 phút.
2. Người dùng quan tâm OA và nhắn mã đó. OA liên kết ngay số của tài khoản, không cần nhắn số và không tốn tin ZNS. Trang tự kiểm tra mỗi 4 giây và tải lại khi đã liên kết.

Khách mua hàng (không có tài khoản) vẫn dùng cách nhắn số và mã ZNS như cũ. Lời mời của OA nhắc cả hai cách.

## Quyết định kỹ thuật
- Dùng lại bảng `dbo.ZaloOaPhoneChecks` (migration 084) với `UserId = 'portal'`. Bảng chỉ lưu sha256 của mã, nên không cần migration mới.
- Mã gồm 6 ký tự từ bảng 31 ký tự dễ đọc (không có 0/O, 1/I/L), khoảng 887 triệu tổ hợp. Mã chỉ cấp cho người đã đăng nhập, cho đúng số của chính tài khoản. Mỗi số được tối đa 10 mã mỗi giờ (`LinkCodesPerHour`).
- Endpoint mới:
  - `POST /zalo-oa/code`: có antiforgery, trả JSON `{code, minutes}`; tài khoản chưa có số trả 400, quá giới hạn trả 429.
  - `GET /zalo-oa/state`: trả `{linked}`.
- Nhắn mã sai hoặc hết hạn thì OA trả lời `LinkCodeWrong` và không liên kết gì. Mã đúng cũng có thể chuyển liên kết sang tài khoản Zalo khác của cùng người dùng.

## File thay đổi
- `src/TAPortal.Integrations/Notifications/ZaloOaChat.cs`: `LinkCodeIn`, `NewLinkCode`, `IssueLinkCodeAsync`, `PortalLinkAsync`, `PortalCheckAsync`, lời mời mới.
- `src/TACustomerPortal.Web/Controllers/ZaloOaController.cs`: `Code`, `State`.
- `src/TACustomerPortal.Web/Views/Shared/_ZaloOaLinkCode.cshtml` (mới); `Views/Dashboard/Index.cshtml`, `Views/Notifications/_ZaloOaCards.cshtml`, `Views/Zalo/Index.cshtml`.
- `src/TACustomerPortal.Web/wwwroot/js/customer.js`: `cpOaLink`.
- `tests/TACustomerPortal.Tests/SafeZaloOaChatTests.cs`: 8 test mới.

## Database
Không có migration. Đã dùng bảng của migration 084 (EXECUTED).

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi.
- Safe tests: 991/991 pass.
- `git diff --check`: sạch.

## Publish
- `TAPortal.Integrations` thay đổi, nên deploy `portal`, `invoice` và `webhooks`. Kết quả ghi ở hand-off.

## Git
- Branch `feature/zns-password-phone`. Merge vào main theo OPERATOR STANDING AUTHORIZATION.

## Rủi ro và việc còn lại
- Chưa có giới hạn số lần nhắn sai mã liên kết của mỗi user Zalo. Không gian mã đủ lớn nên để sau.
