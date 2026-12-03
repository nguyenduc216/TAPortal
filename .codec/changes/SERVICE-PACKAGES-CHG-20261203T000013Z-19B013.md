# Change SERVICE-PACKAGES-CHG-20261203T000013Z-19B013

- Feature ID: `SERVICE-PACKAGES`
- Change ID: `SERVICE-PACKAGES-CHG-20261203T000013Z-19B013`
- Created UTC: 2026-12-03T00:00:13.871824+00:00
- Tiêu đề: Giai đoạn 2: sổ sử dụng, đếm mọi giao dịch tiền về, vượt gói, cảnh báo 20%/5%/hết
- Trạng thái: IN_PROGRESS

## Yêu cầu và phạm vi
Operator 2026-12-03: "Ok, vậy làm tiếp các bước tiếp theo đi" (giai đoạn 2-7 của SERVICE-PACKAGES-CHG-20261202T185628Z-82D267).
Giai đoạn 2, theo đặc tả mục 4 và 5:
- Mọi giao dịch tiền vào (CREDIT) trên tài khoản ngân hàng đã kết nối của doanh nghiệp được tính 1 lượt, kể cả giao dịch không khớp đơn.
  Giao dịch nhận trước migration 093 không bị tính (dbo.ServiceUsageState.StartTransactionId).
- Trừ vào lần mua đã thanh toán còn hạn hết hạn sớm nhất (QUOTA). Hết lượt: gói hiện tại có giá vượt gói thì OVERAGE với đơn giá đó (Tiêu chuẩn, Doanh nghiệp 600 đ),
  không có thì NO_QUOTA (Cơ bản, hoặc chưa mua gói). Doanh nghiệp không giới hạn (migration 090): UNLIMITED, không trừ.
- Ghi sổ sử dụng dbo.ServiceUsageEntries: giao dịch, lần mua bị trừ, loại, đơn giá, số còn lại sau khi trừ.
- Cảnh báo khi còn 20%, 5% và khi hết, mỗi ngưỡng một lần cho mỗi lần mua gần nhất: email (kênh email Portal/hệ thống) và tin Zalo OA
  (chỉ khi số điện thoại chủ tài khoản đã liên kết và tương tác với OA trong 7 ngày) cho mọi chủ tài khoản (OWNER).
- Trang Gói dịch vụ của doanh nghiệp: mục "Sổ sử dụng" (tổng theo tháng, 50 giao dịch gần nhất).
Bộ đếm chạy nền ở site webhook mỗi 30 giây, tách khỏi luồng xử lý tiền về: lỗi bộ đếm không ảnh hưởng đơn hàng.

Giai đoạn 3 (đặc tả mục 5), cùng change này:
- Tạm dừng đồng bộ khi doanh nghiệp không phải "không giới hạn", không còn lượt trong lần mua đã thanh toán còn hạn và gói hiện tại không có giá vượt gói
  (Cơ bản hết lượt, hoặc chưa mua gói), hoặc có phiếu thu vượt gói quá 30 ngày chưa thanh toán (`ServiceSyncSql.BlockReason`).
- Khi tạm dừng, webhook tiền về của tài khoản thuộc doanh nghiệp đó chuyển HELD (giữ lại, không áp vào đơn, không ghi giao dịch, không tính lượt).
  Khách vẫn quét QR, chuyển khoản bình thường.
- Mở lại (mua gói / trả phiếu thu): chủ sở hữu hoặc quản trị chọn (a) "Đồng bộ, xuất hóa đơn tay" (NoAutoInvoice=1: đơn đủ tiền không tự xuất hóa đơn)
  hoặc (b) "Đồng bộ và xuất hóa đơn" (như thường lệ). Các giao dịch được xử lý lại và tính lượt khi đó.
- Thông báo trên mọi trang Hóa đơn tự động: đang tạm dừng (lý do, số giao dịch chờ), hoặc có giao dịch chờ đồng bộ với 2 nút (a)/(b).

Giai đoạn 4 (đặc tả mục 6), cùng change này:
- Sau mỗi tháng (giờ Việt Nam), worker webhook (mỗi giờ) lập 1 phiếu thu dbo.ServiceOverageBills cho mỗi doanh nghiệp có giao dịch OVERAGE
  (số PT-yyyyMM-<mã KH>, số giao dịch, tổng tiền), gắn các dòng sổ sử dụng vào phiếu, gửi email + Zalo OA cho chủ tài khoản.
- Mua thêm gói chỉ cộng lượt, không trừ nợ. Phiếu ISSUED quá 30 ngày kể từ ngày lập: tạm dừng đồng bộ (giai đoạn 3) tới khi thanh toán.
- Thông báo công nợ trên mọi trang: số tiền, số phiếu, hạn, số ngày còn lại trước khi tạm dừng. Trang Gói dịch vụ: mục "Phiếu thu phí vượt gói".
- Admin: menu "Phiếu thu vượt gói" (quyền PACKAGES purchases): lọc trạng thái, xác nhận đã thu (số tiền, hình thức, mã tham chiếu, số hóa đơn T.A), hủy; có nhật ký kiểm toán.
- Hóa đơn điện tử của T.A cho phiếu thu: kế toán T.A xuất trên hệ thống hóa đơn của T.A rồi nhập số hóa đơn khi xác nhận (chưa tự động).

Giai đoạn 5 (đặc tả mục 2-3; operator 2026-12-03 "Đúng, dùng chung": gói thuộc chủ tài khoản, mọi workspace dùng chung lượt):
- Tài khoản dịch vụ: Customers.ServiceAccountId trỏ về workspace đầu tiên (NULL = chính nó). Gói mua, lượt, giá vượt gói, không giới hạn,
  tạm dừng đồng bộ, phiếu thu và công nợ đều tính theo tài khoản; sổ sử dụng hiện mọi workspace (cột Workspace).
- Trang "Người dùng & workspace" (menu tài khoản): danh sách người dùng của workspace (phòng ban, chức vụ, vai trò, khóa/mở, đặt lại mật khẩu);
  thêm người dùng (mật khẩu tạm gửi qua Zalo mẫu ZNS mật khẩu, không gửi được thì hiện một lần); chủ tài khoản xem và tạo workspace
  (chủ tài khoản được thêm OWNER ở workspace mới).
- Vai trò STAFF "Nhân viên": tạo/sửa đơn, phát mã QR, xem mọi đơn; không hoàn thành/hủy đơn, xuất hóa đơn, quản lý người dùng.
  Chỉ chủ tài khoản mua/hủy yêu cầu mua gói.
- Giới hạn theo gói: workspace, người dùng (người khác nhau trong cả tài khoản, tính cả chủ), tài khoản ngân hàng mỗi workspace
  (không tính liên kết lỗi/đã xóa). Chưa có gói: 1/1/1. Không giới hạn: không chặn.
- Chưa làm: Admin gắn workspace có sẵn vào một tài khoản (hiện workspace mới chỉ tạo từ trang khách); gửi mật khẩu tạm qua email.

Giai đoạn 6 (operator 2026-12-03 "Làm tiếp GĐ 6"):
- Trang "Tích hợp" (menu tài khoản, chỉ chủ tài khoản). Quyền theo gói của tài khoản (HasWebhook / HasApi, hoặc không giới hạn).
- Webhook: 1 địa chỉ https công khai mỗi workspace, khóa ký whsec_ (lưu mã hóa như khóa kênh thông báo, hiện 1 lần, tạo lại được).
  Worker webhook (15 giây): mỗi giao dịch tiền về đã ghi vào đơn sau khi bật thành 1 lần gửi (order.payment / order.paid, khóa "tx:<id>" không trùng),
  POST JSON, header X-HDTD-Event / -Delivery / -Timestamp / -Signature (sha256=HMAC(khóa, timestamp.body)), chờ 10 giây, không theo redirect,
  chỉ gọi máy chủ công khai; lỗi thì gửi lại sau 1, 2, 4... phút, tối đa 8 lần. Nhật ký 30 lần gửi gần nhất trên trang.
- API: khóa hdtd_ (lưu SHA-256, hiện 1 lần, thu hồi được), header X-Api-Key hoặc Authorization: Bearer, giới hạn 120 lần/phút mỗi khóa.
  POST /api/v1/orders (tạo đơn + mã QR, trả qr, payUrl), GET /api/v1/orders/{orderNo|id}, GET /api/v1/orders?status=&take=.
  Người tạo khóa được ghi là người thực hiện. Chưa có: phiếu thu nhiều đơn qua API/webhook.

Bổ sung sau giai đoạn 6 (operator 2026-12-03 "làm từ 1 tới 4"; không có migration):
1. Trang công khai "Tài liệu API" `/tai-lieu-api` (không cần đăng nhập): xác thực, giới hạn, mã lỗi, trường của đơn hàng / phiếu thu gộp /
   khách hàng, trạng thái, sự kiện và nội dung webhook, ví dụ kiểm tra chữ ký (Node.js, PHP, Python, C#). Trang Tích hợp dẫn link sang.
2. Admin, tab "Gói dịch vụ" của khách hàng: khung "Tài khoản dịch vụ" (tài khoản đang thuộc, các workspace dùng chung) và nút gắn vào tài khoản
   (theo mã khách hàng chủ) / tách ra (quyền PurchasesManage). Quy tắc mặc định đã đề xuất (operator không đổi): không gắn khi workspace còn gói riêng
   chưa hết hạn hoặc chờ thanh toán, đang bật không giới hạn, có workspace bên dưới, hoặc còn nợ vượt gói; không tách khi còn nợ vượt gói.
   Khi gắn: chủ tài khoản thành chủ workspace, chủ cũ của workspace thành quản trị. Có audit CUSTOMER_SERVICE_ACCOUNT_LINKED / _UNLINKED.
   Bản ghi khách hàng cũ mã TA chưa gắn (chờ operator).
3. Mật khẩu tạm khi thêm người dùng / đặt lại mật khẩu: gửi thêm qua email (mẫu dựng sẵn, chưa sửa được ở Admin vì dbo.PortalContent chỉ nhận
   mã của migration 036); chỉ hiện trên màn hình khi cả Zalo và email đều không gửi được.
4. Phiếu thu gộp qua API và webhook: POST/GET /api/v1/collections, GET /api/v1/contacts (chỉ đọc), trường contactId cho POST /api/v1/orders;
   webhook collection.payment / collection.paid (khóa "tx:<id>", kèm cách chia tiền cho từng đơn và số đã thu của phiếu tới giao dịch đó).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
Bổ sung sau giai đoạn 6:
- ADD `src/TACustomerPortal.Web/Controllers/ApiControllerBase.cs`, `ApiCollectionsController.cs`, `ApiContactsController.cs`, `ApiDocsController.cs`,
  `Views/ApiDocs/Index.cshtml`, `Views/ApiDocs/_ApiDocBody.cshtml`; ADD `src/TAPortal.Shared/ServiceAccountLinks.cs`.
- MODIFY `ApiOrdersController.cs` (contactId, dùng ApiControllerBase), `TeamController.cs` + `Views/Team/Index.cshtml` (email), `Views/Integrations/Index.cshtml`,
  `wwwroot/css/customer.css`; `src/TAPortal.Integrations/Billing/CustomerWebhooks.cs` (sự kiện phiếu thu); `src/TAPortal.Shared/PortalContent.cs` (mẫu email);
  `src/TAPortal.Web/Controllers/CustomerServicePackageActions.cs`, `Views/Customers/ServicePackages.cshtml`, `Program.cs`.
- MODIFY tests: `SafeServiceIntegrationTests.cs` (+5), `SafeReleaseRegressionTests.cs` (endpoint ẩn danh đã duyệt: ApiCollections.*, ApiContacts.List, ApiDocs.Index).
Giai đoạn 6:
- ADD `database/migrations/099-customer-webhooks-and-api.sql`, `database/scripts/183-verify-customer-webhooks-and-api.sql`, `database/scripts/184-rollback-customer-webhooks-and-api.sql`.
- ADD `src/TAPortal.Integrations/Billing/CustomerWebhooks.cs`; MODIFY `src/TAPortal.Webhooks/ServiceUsageMeter.cs` (CustomerWebhookWorker), `Program.cs`.
- ADD `src/TACustomerPortal.Web/Services/ApiKeyStore.cs`, `Controllers/ApiOrdersController.cs`, `Controllers/IntegrationsController.cs`, `Views/Integrations/Index.cshtml`;
  MODIFY `Program.cs` (đăng ký, giới hạn "api"), `Views/Shared/_Layout.cshtml`, `Models/ServicePackageModels.cs`, `wwwroot/css/customer.css`.
- ADD `tests/TACustomerPortal.Tests/SafeServiceIntegrationTests.cs` (5 test).
Giai đoạn 5:
- ADD `database/migrations/097-service-accounts-and-staff.sql`, `database/scripts/179-verify-service-accounts-and-staff.sql`, `database/scripts/180-rollback-service-accounts-and-staff.sql`.
- MODIFY `src/TAPortal.Shared/ServicePackages.cs` (AccountOfAsync; mọi truy vấn theo khách quy về tài khoản), `ServiceUsage.cs`, `ServiceBilling.cs`,
  `src/TAPortal.Integrations/Billing/ServiceSync.cs` (theo tài khoản).
- ADD `src/TACustomerPortal.Web/Services/TeamStore.cs`, `Controllers/TeamController.cs`, `Views/Team/Index.cshtml`; MODIFY `CustomerAreaController.cs` (CanSell),
  `OrdersController.cs`, `Views/Orders/Index.cshtml`, `Details.cshtml`, `BanksController.cs` (giới hạn), `ServicePackagesController.cs`, `Views/ServicePackages/Index.cshtml`,
  `Views/Shared/_Layout.cshtml`, `Models/ServicePackageModels.cs`, `wwwroot/css/customer.css`, `Program.cs`.
- ADD `tests/TACustomerPortal.Tests/SafeServiceTeamTests.cs` (10 test).
- ADD `database/migrations/093-service-usage-ledger.sql`, `database/scripts/173-verify-service-usage-ledger.sql`, `database/scripts/174-rollback-service-usage-ledger.sql`:
  bảng ServiceUsageEntries (UNIQUE PaymentTransactionId), ServiceUsageAlerts (UNIQUE CustomerId+Threshold+BasisPurchaseId), ServiceUsageState (1 dòng).
- ADD `src/TAPortal.Shared/ServiceUsage.cs`: ServiceUsageKind, ServiceUsageRules (ngưỡng, nội dung cảnh báo), IServiceUsageStore, SqlServiceUsageStore.
- ADD `src/TAPortal.Webhooks/ServiceUsageMeter.cs`: ServiceUsageMeter, ServiceUsageWorker. MODIFY `src/TAPortal.Webhooks/Program.cs` (đăng ký).
- MODIFY `src/TAPortal.Integrations/Notifications/ZaloOaChat.cs`: NotifyPhoneAsync (tin OA chat tới số đã liên kết, trong cửa sổ 7 ngày).
- MODIFY `src/TACustomerPortal.Web/Controllers/ServicePackagesController.cs`, `Models/ServicePackageModels.cs`, `Views/ServicePackages/Index.cshtml`, `Program.cs`: mục Sổ sử dụng.
- ADD `tests/TACustomerPortal.Tests/SafeServiceUsageTests.cs`.
Giai đoạn 3-4:
- ADD `database/migrations/096-service-sync-and-overage-bills.sql`, `database/scripts/177-verify-service-sync-and-overage-bills.sql`, `database/scripts/178-rollback-service-sync-and-overage-bills.sql`:
  CK_TWI_Status thêm HELD; TingeeWebhookInbox.HeldCustomerId/HeldAt/NoAutoInvoice; bảng ServiceOverageBills; ServiceUsageEntries.BillId.
- ADD `src/TAPortal.Integrations/Tingee/ServiceSync.cs` (IServiceSyncStore, ServiceSyncSql.BlockReason); MODIFY `TingeePayments.cs` (HoldIfStoppedAsync trước khi khớp đơn),
  `SqlTingeePaymentLedger.cs` (HoldIfStoppedAsync; ApplyAsync/ApplyCollectionAsync không đưa hóa đơn vào hàng chờ khi NoAutoInvoice=1).
- ADD `src/TAPortal.Shared/ServiceBilling.cs` (IServiceBillingStore, SqlServiceBillingStore, ServiceBillingRules).
- MODIFY `src/TAPortal.Webhooks/ServiceUsageMeter.cs` (ServiceOwnerNotifier, ServiceBillingRunner), `Program.cs`.
- MODIFY `src/TACustomerPortal.Web/Views/Shared/_Layout.cshtml` (thông báo tạm dừng / chờ đồng bộ / công nợ), `wwwroot/css/customer.css`,
  `Controllers/ServicePackagesController.cs` (Resync), `Views/ServicePackages/Index.cshtml` (Phiếu thu phí vượt gói), `Program.cs`.
- ADD `src/TAPortal.Web/Views/ServicePackages/Bills.cshtml`; MODIFY `Controllers/ServicePackagesController.cs` (Bills, ConfirmBill, CancelBill), `Models/ServicePackageModels.cs`,
  `Views/Shared/_Layout.cshtml` (menu), `Program.cs`.
- MODIFY tests: `SafeTingeePaymentProcessorTests.cs` (giữ giao dịch khi tạm dừng), `SafeServicePackagesTests.cs` (quyền trang phiếu thu), `SafeServiceUsageTests.cs`.

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script / absolute path:
- Thứ tự chạy:
- Preflight / Verify / Rollback:
- Execution: 093 EXECUTED 2026-12-03T00:04:38Z bằng `deploy/windows/Invoke-TAMigrations.ps1 -Plan 093:173:174`: pre-check NOT_APPLIED;
  dry-run PASS/NOT_APPLIED, @@TRANCOUNT=0; gates 1024/1024; chạy thật, verify PASS.
  Log: `.codec/reports/SERVICE-PACKAGES-CHG-20261203T000013Z-19B013-migrations-20261203T000056Z.log`.
- 094 (nay đổi số thành 096 / script 177, 178 vì change khác dùng số 094, 175, 176 cùng ngày; nội dung không đổi) EXECUTED 2026-12-03T00:27:00Z (`-Plan 094:175:176`): pre-check NOT_APPLIED; dry-run PASS/NOT_APPLIED, @@TRANCOUNT=0; lần chạy gates đầu
  FAIL (view khách có chữ namespace đối tác, ô nhập thiếu icon) nên không chạy thật; sửa xong gates 1029/1029; chạy thật, verify PASS.
- 097 EXECUTED 2026-12-03T00:58:25Z (`-Plan 097:179:180`): dry-run PASS/NOT_APPLIED; gates 1039/1039; verify PASS.
- 099 EXECUTED 2026-12-03T01:32:42Z (`-Plan 099:183:184`; lần đầu đặt số 098 bị gates chặn trước khi chạy thật, đổi số vì change khác dùng 098): dry-run PASS/NOT_APPLIED; gates 1051/1051; verify PASS.
  Kiểm tra chỉ đọc: T.A (không giới hạn) có API = 1; doanh nghiệp chưa có gói có webhook = 0.
  Kiểm tra chỉ đọc sau đó: biểu thức tạm dừng cho T.A = NULL (mở), cho doanh nghiệp chưa có gói = NO_QUOTA; 0 HELD, 0 phiếu thu.
- 101 (giai đoạn 7) EXECUTED 2026-12-03T05:49:45Z (`-Plan 101:187:188`): lần dry-run đầu DRY_RUN_FAILED (tên ràng buộc DF_PRT_CreatedAt đã có ở bảng khác;
  pre-check lại NOT_APPLIED, không để lại gì), đổi tiền tố thành PRQT; dry-run PASS/NOT_APPLIED, @@TRANCOUNT=0; backup COPY_ONLY + VERIFYONLY;
  gates 1088/1088; chạy thật, verify PASS. Log: `.codec/reports/SERVICE-PACKAGES-CHG-20261203T000013Z-19B013-migrations-20261203T054729Z.log`.

## Test và kết quả
- Giai đoạn 7: Safe tests 1088/1088 (thêm SafePaymentRequestTests 25 test: 3 mẫu thư viện, mã hóa giá trị, ẩn dòng trống, phiếu thu gộp,
  lọc HTML, điều kiện duyệt, đọc Word/Excel, ảnh ra/vào prompt, giới hạn gói và số lần phân tích, tải mẫu-duyệt-in, nhân viên chỉ in,
  link công khai khi chưa có bảng). Lời gọi Claude API thật chưa chạy (chưa có khóa trên site hóa đơn; test dùng bộ phân tích giả).
- Bổ sung sau giai đoạn 6: build Release 0 lỗi; Safe tests 1058/1058. SQL mới (kiểm tra gắn workspace, lấy giao dịch phiếu thu cho webhook,
  cách chia) chạy thử chỉ đọc trên production qua Invoke-TAReadQuery: PASS.
- `dotnet build TAPortal.sln -c Release`: 0 lỗi. Safe tests: 1024/1024 pass (giai đoạn 2), 1029/1029 pass (giai đoạn 3-4).

## Publish
- Giai đoạn 7: DEPLOYED 2026-12-03 05:52Z (giờ server 12:52) commit 6711b6d, invoice (TACustomerPortal.Web), health 200.
  Artifact SHA256 3e1cc0c7f2fdcfb7b41137986dd11b075c157b7a7c57bb404662444ca419c560. Smoke: /PaymentRequests 302 về đăng nhập;
  /pay/<token sai>/phieu 404; /pay/<token thật>/phieu 200 (tiêu đề, logo, số tiền bằng chữ, ô QR, nút In) — đọc chỉ trên production.
- Bổ sung sau giai đoạn 6: DEPLOYED 2026-12-03 ~03:43Z (giờ server 10:43) commit 83f2def, webhooks / invoice / portal, health 200; audit Safe 1063/1063.
  Artifact SHA256: webhooks f98f0d3e…6a8f, invoice 683a70d0…9441, portal 718ca219…1971. Smoke: /tai-lieu-api 200; /api/v1/collections, /api/v1/contacts 401 không khóa.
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
- Quyết định: doanh nghiệp chưa mua gói nào được ghi NO_QUOTA (như Cơ bản hết lượt). Production 2026-12-03: chỉ 1 doanh nghiệp có tài khoản ngân hàng
  (T.A, không giới hạn), nên không doanh nghiệp nào bị ảnh hưởng.
- SQL của SqlServiceUsageStore.MeterAsync không chạy được trong Safe test (không dùng SQL); kiểm tra bằng log SERVICE_USAGE_* sau deploy.
- Rollback 174 không trả lại lượt đã trừ khỏi lần mua.
- Giai đoạn 3 (tắt/bật đồng bộ khi NO_QUOTA hoặc công nợ quá hạn) dùng sổ này.

## Giai đoạn 7 — Mẫu phiếu đề nghị thanh toán (operator 2026-12-03: "Làm luôn phần 7")
- Thư viện 3 mẫu (CHUAN, HIEN-DAI, GON) trong code; doanh nghiệp chọn mẫu rồi đổi tiêu đề, màu, lời mở đầu, ghi chú, người ký, ẩn/hiện bảng chi tiết.
- Mẫu riêng: tải Word (.docx), Excel (.xlsx) hoặc PDF ≤ 5 MB. Word/Excel đọc thành HTML (đoạn, đậm/nghiêng, căn lề, bảng, ảnh data:). File đã có sẵn
  mã {{Truong}} dùng ngay không cần AI; còn lại gọi Claude API (PaymentRequests:Anthropic:ApiKey, nếu trống dùng ContractReview:Anthropic:ApiKey;
  model claude-opus-5-5, effort low, structured output) dựng HTML có mã trường và vị trí {{QR}}. Mẫu ở trạng thái Chờ duyệt; chỉ duyệt được khi có
  {{SoTien}} và {{QR}}. HTML luôn qua HtmlSanitizer (bỏ script, sự kiện, form, iframe, ảnh ngoài). Tối đa 15 lần phân tích/tài khoản/ngày (bộ nhớ).
- Giới hạn mẫu riêng theo ServicePlanTier.CustomTemplates của tài khoản dịch vụ (không gói = 0, không giới hạn = vô hạn); mẫu thư viện không tính.
- In phiếu: nút "Phiếu đề nghị thanh toán" ở trang đơn hàng và phiếu thu gộp (mọi thành viên, chọn mẫu); link công khai /pay/{token}/phieu và
  /pay/c/{token}/phieu dùng mẫu mặc định (thêm vào danh sách endpoint ẩn danh đã duyệt). Chưa có bảng hoặc lỗi SQL thì dùng mẫu chuẩn.
- Quản lý mẫu: trang "Mẫu phiếu đề nghị TT" (OWNER/ADMIN), xem thử bằng iframe sandbox srcdoc (trang chặn frame).
- Migration 101 (dbo.PaymentRequestTemplates), verify 187, rollback 188.
- Files: ADD Controllers/PaymentRequestsController.cs, Models/PaymentRequestModels.cs, Services/PaymentRequests.cs, PaymentRequestFiles.cs,
  PaymentRequestAi.cs, PaymentRequestPrinter.cs, Views/PaymentRequests/{Index,Edit,Print}.cshtml, tests SafePaymentRequestTests.cs;
  MODIFY PayController.cs, CollectionPayController.cs, Program.cs, csproj (Anthropic 13.8.0, HtmlSanitizer 9.0.967), Views Orders/Collections Details,
  Pay/Index, Pay/Collection, Shared/_Layout (menu), SafeReleaseRegressionTests.cs.
- Còn lại: operator đặt khóa Claude API cho site hóa đơn nếu muốn tự nhận diện mẫu (mỗi lần phân tích ~0,03–0,2 USD tùy độ dài); chưa thử phân tích file thật.
