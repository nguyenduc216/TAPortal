# Change ZALO-MINI-APP-CHG-20261202T053701Z-0BDAE0

- Feature ID: `ZALO-MINI-APP`
- Change ID: `ZALO-MINI-APP-CHG-20261202T053701Z-0BDAE0`
- Created UTC: 2026-12-02T05:37:01.427252+00:00
- Tiêu đề: Gửi QR qua Zalo bằng OA của chính đơn vị: tin chat trước, ZNS sau
- Trạng thái: PLANNED

## Yêu cầu và phạm vi
Operator 2026-12-02 xác nhận mô hình:
- Mỗi đơn vị dùng **OA của chính họ**. Đơn vị tự cấu hình OA và mẫu ZNS trong "Cài đặt thông báo" của Hóa đơn tự động.
- Tài khoản T.A trên Hóa đơn tự động chỉ là một khách hàng, dùng OA của T.A. Các đơn vị khác không dùng OA của T.A.

"Gửi QR qua Zalo" trên đơn hàng gửi bằng OA của chính đơn vị, theo 2 bước:
1. Tin chat thường của OA (`message/cs`) kèm ảnh QR, gửi tới khách mua. Khách phải quan tâm OA của đơn vị và còn trong thời hạn tương tác.
2. Nếu Zalo trả lỗi, đọc mã lỗi và gửi **ZNS** bằng mẫu "Yêu cầu chuyển khoản" của chính đơn vị. Mẫu có:
   - đơn vị gửi (tên OA) và người nhận;
   - tổng tiền, QR và nội dung chuyển khoản.

   ZNS gửi theo số điện thoại, không cần khách quan tâm OA.

Bước "Quan tâm Zalo OA của T.A" giữ nguyên. Đây là OA hệ thống: gửi tin của Hóa đơn tự động tới người dùng các đơn vị, và là OA của chính T.A khi T.A bán hàng.

## Audit hiện trạng (2026-12-02)
| ID | Project | Module | Severity | Problem | Root Cause | Fix | Files | Test | Status |
|---|---|---|---|---|---|---|---|---|---|
| A1 | TAPortal.Integrations, TACustomerPortal.Web | Orders/SendZalo | HIGH | Nút "Gửi QR qua Zalo" gửi bằng OA hệ thống (T.A) cho đơn của **mọi** đơn vị. | `ZaloOaChat.SendOrderQrAsync` và `BuyerAsync` chỉ đọc kênh SYSTEM; change A88404 cố ý không chặn theo `sharedTaxCodes`. | Gửi bằng OA của đơn vị: kênh CUSTOMER, hoặc kênh SYSTEM khi đơn vị nằm trong `sharedTaxCodes`. Chưa có OA thì ẩn nút. | ZaloOaChat.cs, OrdersController.cs, Details.cshtml | Safe test mới | OPEN |
| A2 | TAPortal.Integrations, TAPortal.Webhooks | Webhook OA | MEDIUM (chưa làm) | OA riêng của đơn vị chưa có webhook: không nhận sự kiện quan tâm hoặc tin nhắn, nên không biết user_id của khách mua trên OA đó. Không có user_id thì không gửi được tin chat. | Webhook `/zalo/oa`, bảng `ZaloOaUsers` và `ZaloOaPhoneChecks` chỉ cho OA hệ thống. Không có cột OA/app, mà user_id của Zalo khác nhau theo từng OA. | Thêm khóa OA (app_id) vào user và liên kết. Webhook định tuyến theo app_id tới kênh CUSTOMER, kênh này thêm trường `oaSecretKey`. Cần migration. | ZaloOaChat.cs, SqlNotificationStore / migration mới | Safe test mới | OPEN |
| A3 | TAPortal.Integrations | Liên kết số | MEDIUM (chưa làm) | Khách mua xác minh số bằng mẫu ZNS OTP của OA hệ thống. Với OA riêng, đơn vị cần mẫu OTP của chính họ, hoặc một cách liên kết khác. | Chưa có trường mẫu OTP ở kênh CUSTOMER. | Thêm trường "Mã mẫu ZNS OTP" cho kênh của đơn vị. Chưa có mẫu thì chỉ gửi bằng ZNS. | Notifications.cs | | PENDING_OPERATOR |
| A4 | TAPortal.Integrations | ZNS dự phòng | MEDIUM (chưa làm) | Kênh CUSTOMER chỉ có một mẫu ZNS, dùng báo **đã nhận tiền** (sự kiện PAYMENT). Chưa có mẫu "Yêu cầu chuyển khoản" để gửi QR. | Chưa làm. | Thêm trường "Mã mẫu ZNS yêu cầu chuyển khoản" và tham số. `transfer_amount` lấy số còn phải trả, `bank_transfer_note` lấy nội dung QR của đơn. | Notifications.cs, NotificationTransports.cs | | OPEN |
| A5 | TACustomerPortal.Web | QR động và tài khoản cố định | HIGH (rủi ro, cần xác minh) | Mẫu "Yêu cầu chuyển khoản" cố định ngân hàng và số tài khoản lúc duyệt. Chỉ tiền và nội dung được thay theo tin. Đơn dùng QR động có thể nhận vào tài khoản riêng của đơn (`QrAccount`), khác tài khoản trong mẫu. Tiền chuyển theo QR trong ZNS có thể không tự đối soát vào đơn. | Ràng buộc của Zalo; Zalo chỉ cho dùng tham số tài khoản với "khách hàng phù hợp". | Chỉ gửi ZNS khi tài khoản nhận của đơn trùng tài khoản khai báo cho mẫu (thêm trường số tài khoản của mẫu để so). Nếu khác thì báo người bán. Cần operator quyết và thử đối soát thật. | | | PENDING_OPERATOR |
| A6 | TACustomerPortal.Web | Bước 1 Tổng quan | — | Bước "Quan tâm Zalo OA của T.A" đúng thiết kế: OA hệ thống gửi tin của Hóa đơn tự động tới người dùng các đơn vị. | — | Giữ nguyên (operator 2026-12-02). | — | — | VERIFIED (đọc code) |
| A7 | TAPortal.Integrations | Tự gửi QR đơn mới | — | Luồng tự gửi ảnh QR khi có đơn mới chỉ chạy cho `sharedTaxCodes`. Đúng mô hình. | — | — | — | — | VERIFIED (đọc code) |
| A8 | TAPortal.Integrations | Gửi ZNS của đơn vị | — | ZNS báo nhận tiền gửi bằng OA của đơn vị. Đơn vị trong `sharedTaxCodes` dùng khóa OA hệ thống với mẫu của chính đơn vị. Đúng mô hình. | — | — | — | — | VERIFIED (đọc code) |

## Quy định Zalo liên quan (đã tra 2026-12-02)
- **Tin chat OA** (`message/cs`, miễn phí, có ảnh): chỉ gửi được tới user_id của chính OA đó, trong 7 ngày kể từ lần khách tương tác gần nhất. Quan tâm OA hoặc nhắn tin đều tính là tương tác. Gửi lỗi thì API trả mã lỗi, nên có thể chuyển sang ZNS.
- **ZNS:** gửi theo số điện thoại, không cần quan tâm OA. Chỉ gửi cho người đã có giao dịch với đơn vị, mẫu phải được duyệt, tính phí từng tin.
- **Mẫu "Yêu cầu chuyển khoản"** (zalo.solutions, guidelines):
  - Thẻ thanh toán gồm số tiền, ngân hàng, tên tài khoản, số tài khoản, QR và nút "Chuyển khoản ngay".
  - Tài khoản nhận phải của chính doanh nghiệp sở hữu OA.
  - `transfer_amount` (2.000đ đến dưới 500 triệu) và `bank_transfer_note` (tối đa 90 ký tự, không ký tự đặc biệt) được thay theo từng tin.
  - Tài liệu không nói QR được tạo thế nào.
  - Bắt buộc logo, 2 bản PNG 400×96.
  - Thuộc Tag 1 (giao dịch): cần tên khách hoặc ít nhất một mã giao dịch.

## Audit khớp giao dịch theo nội dung chuyển khoản (2026-12-02, cho A5)
Operator yêu cầu hai điều:
- Giao dịch về có nội dung khớp mã của một đơn đang chờ thanh toán thì đưa vào xử lý đơn đó.
- Nội dung khớp mã của một đơn đã thanh toán thì phải cảnh báo và đánh dấu để kế toán xử lý lại.

Hiện trạng, theo code `TingeePayments.cs` và `SqlTingeePaymentLedger.cs`:
- **Đơn ứng viên:** mọi đơn ở mọi trạng thái có tài khoản nhận tiền trùng tài khoản tiền về, tức VA hoặc tài khoản gốc (operator 2026-11-12). Cộng thêm đơn có billId nằm trong webhook.
- **Thứ tự khớp:**
  1. Khớp theo billId (QR động).
  2. Nếu không, khớp theo mã đơn trong nội dung chuyển khoản: chỉ giữ chữ và số, ưu tiên mã dài nhất.
  3. Khớp nhiều đơn hoặc không khớp đơn nào thì UNMATCHED.
- Như vậy QR trong ZNS trỏ về tài khoản cố định, có mã đơn trong nội dung, **vẫn khớp đúng đơn**, kể cả đơn QR động. A5 giảm từ HIGH xuống MEDIUM.

| ID | Project | Module | Severity | Problem | Root Cause | Fix | Files | Test | Status |
|---|---|---|---|---|---|---|---|---|---|
| B1 | TAPortal.Integrations | Đơn chờ thanh toán | — | Khớp nội dung với đơn chờ thanh toán thì áp tiền vào đơn: MATCHED, đổi trạng thái, tự phát hành hóa đơn khi đủ tiền. | — | — | — | Safe tests hiện có | VERIFIED (đọc code) |
| B2 | TAPortal.Integrations, TACustomerPortal.Web | Đơn đã thanh toán | MEDIUM | Nội dung khớp đơn đã thanh toán đủ thì vẫn cộng tiền vào đơn, gắn cờ OVERPAID, chuyển REVIEW, hiện badge đỏ "Trả dư". Lời cảnh báo "Khách đã chuyển dư so với số tiền đơn" không nói rõ đây là **giao dịch mới trùng mã một đơn đã thanh toán**. | Dùng chung cờ OVERPAID cho cả trả dư lẫn trả lặp. | Thêm cờ `ALREADY_PAID` khi tiền đã trả trước đó ≥ tiền đơn. Thêm badge và lời cảnh báo riêng: "Đơn đã thanh toán, nhận thêm giao dịch trùng mã đơn, cần kế toán xử lý". Giao dịch vẫn ở REVIEW, vẫn gửi ATTENTION. | TingeePayments.cs, PaymentTransactions.cs, Views Orders/Transactions | `TheOrderStateFollowsTheOperatorRules` | FIXED |
| B3 | TAPortal.Integrations | QR động trả vào tài khoản gốc | MEDIUM | Đơn QR động nhận tiền vào tài khoản gốc (ví dụ quét QR của ZNS) vẫn khớp theo nội dung. Nhưng hệ thống còn đối chiếu tổng tiền với bill của dịch vụ thanh toán, mà bill không biết giao dịch này. Hệ thống chờ thử lại vài lần, rồi gắn cờ PARTNER_MISMATCH ("Lệch đối soát"), REVIEW. | Đối chiếu bill áp cho mọi đơn QR động, không xét tiền về đúng tài khoản QR hay không. | Khớp theo nội dung (CONTENT) thì không đối chiếu bill. Tiền khớp theo nội dung của đơn QR động (`OffQrPaid`) được cộng vào số dịch vụ thanh toán báo về khi so sánh, cả ở bước xử lý giao dịch lẫn ở `Order.PartnerDiffers`. | TingeePayments.cs, SqlTingeePaymentLedger.cs, PaymentStore.cs | `ADynamicQrOrderPaidToTheRootAccountIsMatchedByContentWithoutAPartnerMismatch` | FIXED |
| B4 | — | Ngân hàng không gửi nội dung | LOW (giới hạn) | Trên production có 14 giao dịch UNMATCHED, 13 trong số đó không có nội dung chuyển khoản (ngân hàng không gửi, ghi chú code nhắc VietinBank). Với ngân hàng này, chuyển theo QR ZNS vào tài khoản gốc không tự khớp được. | Ngân hàng không gửi nội dung. | Người bán gán tay như hiện nay. Không gửi ZNS cho tài khoản thuộc ngân hàng không gửi nội dung (cần danh sách). | | | PENDING_OPERATOR |

Số liệu production (chỉ đếm, đọc qua Invoke-TAReadQuery):
- Giao dịch tiền vào: 2 MATCHED theo billId, 14 UNMATCHED.
- Chưa có giao dịch nào khớp theo nội dung. Chưa có trường hợp trả lặp cho đơn đã thanh toán.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
Sửa B2 và B3 (operator 2026-12-02: "Sửa B2, B3 và deploy"):
- MODIFY `src/TAPortal.Integrations/Tingee/TingeePayments.cs`:
  - cờ `ALREADY_PAID`;
  - `Decide`: đơn đã thanh toán đủ thì gắn `ALREADY_PAID` thay cho `OVERPAID`; so lệch đối soát có cộng `OffQrPaid`;
  - bộ xử lý chỉ đối chiếu bill khi khớp theo billId;
  - `TingeePaymentCandidate.OffQrPaid`.
- MODIFY `src/TAPortal.Integrations/Tingee/SqlTingeePaymentLedger.cs`: đơn ứng viên đọc thêm `OffQrPaid`, là tổng giao dịch khớp theo CONTENT.
- MODIFY `src/TAPortal.Integrations/Tingee/PaymentTransactions.cs`: nhãn "Đơn đã thanh toán, nhận thêm tiền trùng mã".
- MODIFY `src/TACustomerPortal.Web/Services/PaymentStore.cs`: thêm `Order.OffQrPaid`, `Order.RepeatPayments` và `HasRepeatPayment`; `PartnerDiffers` cộng thêm `OffQrPaid`.
- MODIFY `src/TACustomerPortal.Web/Views/Orders/Index.cshtml`: badge đỏ "Nhận trùng tiền".
- MODIFY `src/TACustomerPortal.Web/Views/Orders/Details.cshtml`: cảnh báo riêng cho kế toán.
- MODIFY `tests/TACustomerPortal.Tests/SafeTingeePaymentProcessorTests.cs`: 1 test mới, 1 test mở rộng.

Database: không có migration. Cột `Flags varchar(100)` đủ chỗ cho cờ mới.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: NOT_EXECUTED

## Test và kết quả
- `dotnet build TAPortal.sln -c Release`: 0 lỗi.
- Safe tests: 997/997 pass.

## Publish
- Deploy `portal`, `invoice`, `webhooks` (TAPortal.Integrations đổi). Kết quả ghi ở hand-off.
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
- Thứ tự đề xuất:
  1. Sửa A1: không gửi bằng OA T.A cho đơn vị khác. Đơn vị có OA riêng tạm thời chưa gửi được tin chat.
  2. A4 + A5: ZNS "Yêu cầu chuyển khoản" của đơn vị.
  3. A2 + A3: tin chat bằng OA riêng, có migration.
- Change A88404 ghi "Không chặn theo danh sách dùng chung OA". Quyết định đó sai theo mô hình operator xác nhận hôm nay; A1 sẽ sửa.
