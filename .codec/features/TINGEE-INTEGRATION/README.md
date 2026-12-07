# Feature: TINGEE-INTEGRATION

- Feature ID: `TINGEE-INTEGRATION`
- Tên: Tingee payments, bank linking, orders/QR, Zalo OA messaging and e-invoicing for Customer Portal tenants
- Mục tiêu: T.A (Master Merchant) cấp tài khoản Tingee cho từng customer; customer tự liên kết ngân hàng, quản lý khách hàng của họ, tạo đơn hàng có QR thanh toán (có hạn), nhận webhook gạch nợ, đối soát cuối ngày, gửi tin Zalo (ZNS + tư vấn OA) và tự xuất hóa đơn điện tử.
- Phạm vi / ngoài phạm vi: Trong phạm vi: Admin (cấu hình, liên kết customer↔merchant), Customer Portal (ngân hàng, khách hàng, đơn hàng, Zalo, hóa đơn, đối soát), TAPortal.Webhooks (nhận webhook + worker), TAPortal.Integrations (client Tingee/Zalo). Ngoài phạm vi: chi hộ (direct-link), TingeeBox, POS, direct debit.
- Kiến trúc / bảng liên quan: `src/TAPortal.Integrations` (thư viện), `src/TAPortal.Webhooks` (app nhận webhook + worker nền, hàng đợi SQL `UPDLOCK, READPAST`). Bảng mới sẽ được soạn bằng migration do operator chạy.
- Các phụ thuộc: Tingee Master Merchant + key UAT (T.A sẽ cung cấp — PENDING_OPERATOR); URL HTTPS công khai cho webhook; Zalo App của từng customer; phân quyền linh hoạt Customer Portal (CUSTOMER-PORTAL-RBAC, làm trước).
- Trạng thái: ACTIVE

## Quyết định đã chốt với operator (2026-10-30)
1. Webhook + worker ở app riêng `TAPortal.Webhooks`; thư viện dùng chung `TAPortal.Integrations` (không gộp vào TAPortal.Shared).
2. Customer có trang cấu hình ngân hàng riêng (form theo từng ngân hàng qua create-va/confirm-va, cấu hình TK doanh nghiệp), không dùng Bank Link SDK.
3. Nhận biến động theo STK gốc (`isNotifyAccountNumber=true`) ở ngân hàng hỗ trợ; ngân hàng khác chỉ qua VA.
4. Zalo: cả ZNS và tin tư vấn OA; customer dùng Zalo App/OA của chính họ và tự chịu phí.
5. Phương án B: một app tích hợp gồm nhận webhook + hosted worker, thiết kế để tách worker thành Windows Service sau này.
6. Đơn hàng: QR `dynamic-recurring-payment`, cho thanh toán nhiều lần đến khi đủ; chỉ khi đủ mới khóa QR và xử lý hóa đơn.
7. Tự xuất hóa đơn khi đơn thanh toán đủ: mặc định BẬT ở cấp customer, chỉnh được từng đơn.
8. Phân quyền linh hoạt: vai trò do customer tự định nghĩa, quyền theo chức năng; mọi người có quyền xem đơn đều thấy toàn bộ đơn của doanh nghiệp.
9. Thứ tự: P1a phân quyền → P1b nền tảng Tingee → P2 ngân hàng → P3 đơn/QR/webhook → P4 QR tĩnh + đối soát → P5 Zalo → P6 hóa đơn.

## Change history

| Change ID | Ngày UTC | Nội dung | Commit SHA | Migration | Publish | Merge |
|---|---|---|---|---|---|---|
| `TINGEE-INTEGRATION-CHG-20261029T200714Z-B90483` | 2026-10-29 | Scaffold TAPortal.Integrations and TAPortal.Webhooks projects | f7979e10a7ce69174332db638c5ef1fec95369b4 | NONE_REQUIRED | NOT_RUN (no configured target) | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261029T203104Z-1FE09C` | 2026-10-29 | Tingee merchant mapping (Admin); bank accounts, contacts and QR orders (Customer); webhook inbox | 91e36178531a9d8b525f857b68f36dc88798371e | NOT_EXECUTED (011) | PUBLISHED (local ×3) / NOT_DEPLOYED | PENDING_APPROVAL |

## Current status (2026-10-30)
Admin: tab Thanh toán Tingee. Customer: ngân hàng, khách hàng, đơn hàng QR, cài đặt thanh toán. Webhooks: inbox SQL. Migration 011 NOT_EXECUTED; Tingee chưa có key (NOT_VERIFIED). Tiếp theo: worker xử lý inbox + đối soát, phân quyền linh hoạt, Zalo, hóa đơn.
| `TINGEE-INTEGRATION-CHG-20261030T103236Z-05E4FE` | 2026-10-30 | Direct Merchant mode for testing without Master Merchant; text diagnostic script | 53dbe68cf9907ff3931fd593203435c15a180029 | OPERATOR_REPORTED_011_OK; 014 NOT_EXECUTED | PUBLISHED (local ×3) / NOT_DEPLOYED | PENDING_APPROVAL |

## Current status (2026-10-30, sau change 05E4FE)
Có chế độ `Tingee__Mode=Direct` để test bằng tài khoản Merchant thường; Master Merchant vẫn PENDING_OPERATOR. Operator báo migration 011 OK, nhưng `dbo.CustomerContacts` có từ trước và chưa được đối chiếu (chờ script 014). Tingee thật NOT_VERIFIED. Publish tại `src\publish\deployed-<PROJECT_NAME>`.
| `TINGEE-INTEGRATION-CHG-20261030T124900Z-448FB4` | 2026-10-30 | Fix collation conflict in diagnostic script 014 | a04dab999b24c3779607a0296eb946ff4e5d0deb | NONE_REQUIRED | NOT_RUN | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261030T131324Z-F23ADA` | 2026-10-30 | Separate CustomerBuyers table; stop using the existing CustomerContacts table | 5db5161254907991e697eca76e3b46133edb5e33 | OPERATOR_CONFIRMED (012) | PUBLISHED (local: Customer) / NOT_DEPLOYED | PENDING_APPROVAL |

## Current status (2026-10-30, sau change F23ADA)
Khách hàng của doanh nghiệp lưu ở `dbo.CustomerBuyers`; `dbo.CustomerContacts` có sẵn không được dùng. Migration 012 NOT_EXECUTED: trang khách hàng và đơn hàng chưa dùng được cho đến khi operator chạy.

## Current status (2026-10-30, operator xác nhận migration 012)
Database sẵn sàng cho phần thanh toán (verify PASS). Tiếp theo: operator cấu hình `Tingee__Mode=Direct` và test ngân hàng, đơn QR. Tingee thật NOT_VERIFIED.
| `TINGEE-INTEGRATION-CHG-20261103T151002Z-F31B55` | 2026-11-03 | Tingee Sandbox in Admin: config status, bank link, test QR, payment status and webhook inbox | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261103T160537Z-DE9085` | 2026-11-03 | Direct mode sends T.A's own Merchant ID (Tingee 1096) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261103T163352Z-2178D2` | 2026-11-03 | Tingee Sandbox works with a Master Merchant key on a linked child merchant | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261103T174253Z-B2EEA8` | 2026-11-03 | Verify an existing Tingee merchant id with Tingee before linking | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261103T175724Z-F1997E` | 2026-11-03 | Send non-ASCII JSON unescaped to Tingee (Invalid signature 97) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261103T180623Z-6DB65E` | 2026-11-03 | Show Tingee error details; tax code for business bank links in the sandbox | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T040031Z-0CF9F3` | 2026-11-04 | Tingee API call log with log-code lookup (for Tingee support) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T042150Z-621434` | 2026-11-04 | VietinBank personal/household links send the mobile number | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T044529Z-3B92C7` | 2026-11-04 | MB business bank links send the tax code in identity, not taxCode | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T051600Z-8F5DE8` | 2026-11-04 | Tingee menu group; sandbox link/unlink popups with a clear OTP step | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T063712Z-0516FA` | 2026-11-04 | Sandbox: QR card beside sections 1-2; short webhook addresses with copy buttons | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T073052Z-945D42` | 2026-11-04 | Webhook site webhook.hoadontudong.vn (TAPortal.Webhooks): one /tingee address, auto-deploy target | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T080429Z-668347` | 2026-11-04 | Webhook API key authentication and a health/status page for the webhook site | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T092344Z-73A043` | 2026-11-04 | Sandbox: đếm ngược thời gian hết hạn QR động | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T105303Z-FCDC7B` | 2026-11-04 | Customer Portal: không hiển thị tên đối tác (Tingee/HENO); thông báo khi chưa cấu hình liên kết ngân hàng | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T115022Z-3236BF` | 2026-11-04 | Customer Portal: logo ngân hàng trên trang chọn ngân hàng liên kết | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T120927Z-868C7E` | 2026-11-04 | Customer Portal: chọn ngân hàng chỉ bằng logo; quy tắc hover cam nhạt cho ô trắng bấm được | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T124547Z-45D0B5` | 2026-11-04 | E-invoice Sandbox in Admin: provider accounts, templates, draft/issue, download and email via Tingee e-invoice API | 43f9b10 | NOT_APPLICABLE | DEPLOYED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T154552Z-A2ACAA` | 2026-11-04 | Tingee Sandbox: thử Bank Link SDK (create-bank-link-session, popup/nhúng, callback) | 6c3fea6 | NOT_APPLICABLE | DEPLOYED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T163209Z-755A18` | 2026-11-04 | Tingee Sandbox: popup liên kết/xóa liên kết cập nhật tại chỗ, không tải lại trang | 123371c | NOT_APPLICABLE | DEPLOYED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T172006Z-EE62CC` | 2026-11-04 | Customer Portal: bank logo opens the Bank Link popup (SDK); Sync adds accounts linked there | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T182406Z-ECDCF6` | 2026-11-04 | Customer Portal: automatic customer codes (KH001, KH002...) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T183759Z-3C176A` | 2026-11-04 | Customer Portal: QR transfer content without '-' (fix 400 Purpose of transaction is wrong format) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261104T185412Z-3684CE` | 2026-11-04 | Customer Portal: choose receiving account when issuing an order QR; QR lifetime in days/hours/minutes | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261105T010435Z-CEA3FA` | 2026-11-05 | Webhooks: apply Tingee payment webhooks to customer orders in the background | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261105T042908Z-94446D` | 2026-11-05 | Payment reconciliation: order-number matching, system vs partner amounts, EXPIRED_PAID/CANCELLED_PAID, overpaid, reconciliation pages, order summary cards | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261105T044328Z-2BCDDC` | 2026-11-05 | Notification channels: T.A system channels (Zalo OA, Telegram bot/group, SMTP) and company channels (Zalo OA, Telegram group, SMTP) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261106T051400Z-A0E31B` | 2026-11-06 | SMTP: them Message-ID de Gmail khong tu choi thu | 7bb181a | NOT_APPLICABLE | DEPLOYED | MERGED |
| `TINGEE-INTEGRATION-CHG-20261112T103925Z-D8A330` | 2026-11-12 | Đồng bộ giao dịch thiếu IPN từ lịch sử Tingee; tổng tiền vào/ra trên đối soát | 33019c5 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `TINGEE-INTEGRATION-CHG-20261112T113426Z-E2F99F` | 2026-11-12 | Trang thanh toán: tài khoản thụ hưởng thật khi QR dùng mã VQR (MB) | 189a449 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `TINGEE-INTEGRATION-CHG-20261112T153512Z-791FCD` | 2026-11-12 | Sync also reads root-account payments; one sync run at a time | 357f115 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `TINGEE-INTEGRATION-CHG-20261112T161108Z-A11DB4` | 2026-11-12 | History page size 50 (partner refuses 200 with 1108) | c9801ac | NOT_APPLICABLE | DEPLOYED | MERGED |
| `TINGEE-INTEGRATION-CHG-20261115T011455Z-BC9386` | 2026-11-15 | Cai dat thong bao: tab Hoa don tu dong va Portal, kenh email rieng cho Portal | 10c9c00 | EXECUTED | DEPLOYED | MERGED |
| `TINGEE-INTEGRATION-CHG-20261118T091627Z-2B4048` | 2026-11-18 | Reconciliation opens on Tất cả; Tất cả filter kept; selected card highlighted; shown/total line | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261123T090237Z-0F6D3B` | 2026-11-23 | E-invoice: Viettel SInvoice beside MISA, readiness check for automatic signed invoices (migration 067) | d779fd0 | EXECUTED | portal+invoice DEPLOYED; webhooks ROLLED_BACK | MERGED |
| `TINGEE-INTEGRATION-CHG-20261125T234234Z-EAFC57` | 2026-11-25 | SoftDreams EasyInvoice provider, integrated directly (migration 068) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261126T212751Z-496ABA` | 2026-11-26 | EasyInvoice: unknown Ikey (ErrorCode 128) means no invoice; neutral login hint | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261127T130319Z-E75A07` | 2026-11-27 | Payment collections: one QR for several unpaid orders, allocated oldest first | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `TINGEE-INTEGRATION-CHG-20261207T142719Z-E02EF5` | 2026-12-07 | Hủy đơn bắt buộc lý do; QR chỉ gửi Zalo khi bấm nút, nút xanh khi đã gửi; tìm kiếm lịch sử đơn | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
