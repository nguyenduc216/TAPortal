# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T065554Z-F6BA9F

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T065554Z-F6BA9F`
- Created UTC: 2026-12-01T06:55:54.526770+00:00
- TiÃªu Ä‘á»: Order invoice: issue, draft or none (migration 082)
- Tráº¡ng thÃ¡i: PLANNED

## YÃªu cáº§u vÃ  pháº¡m vi
Operator 2026-12-01: hÃ³a Ä‘Æ¡n cá»§a Ä‘Æ¡n chá»n 1 trong 3 (radio): xuáº¥t hÃ³a Ä‘Æ¡n / xuáº¥t hÃ³a Ä‘Æ¡n nhÃ¡p / khÃ´ng xuáº¥t. ÄÆ¡n chá»n "xuáº¥t hÃ³a Ä‘Æ¡n nhÃ¡p" thÃ¬ khi cÃ³ thanh toÃ¡n Ä‘á»§ (QR) hoáº·c khi báº¥m "HoÃ n thÃ nh Ä‘Æ¡n" há»‡ thá»‘ng tá»± táº¡o hÃ³a Ä‘Æ¡n nhÃ¡p.
- Táº¡o/sá»­a Ä‘Æ¡n: radio thay Ã´ tÃ­ch "Tá»± Ä‘á»™ng xuáº¥t hÃ³a Ä‘Æ¡n"; máº·c Ä‘á»‹nh theo CÃ i Ä‘áº·t thanh toÃ¡n + cÃ¡ch xuáº¥t trong cÃ i Ä‘áº·t hÃ³a Ä‘Æ¡n.
- HoÃ n thÃ nh Ä‘Æ¡n: radio 3 lá»±a chá»n, máº·c Ä‘á»‹nh theo Ä‘Æ¡n.
- OrderInvoicer: cÃ¡ch xuáº¥t cá»§a Ä‘Æ¡n (hoáº·c cá»§a láº§n gá»i) thay cÃ¡ch xuáº¥t trong cÃ i Ä‘áº·t; Ä‘Æ¡n Ä‘Ã£ chá»n cÃ¡ch xuáº¥t Ä‘Æ°á»£c xuáº¥t tá»± Ä‘á»™ng ká»ƒ cáº£ khi cÃ i Ä‘áº·t táº¯t tá»± Ä‘á»™ng.
- Gá»£i Ã½ sáº£n pháº©m hiá»‡n tÃªn + Ä‘Æ¡n giÃ¡; Ã´ sá»‘ tiá»n hoÃ n thÃ nh Ä‘Æ¡n cÃ³ dáº¥u pháº§n nghÃ¬n.

## File thay Ä‘á»•i (relative path, thao tÃ¡c ADD/MODIFY/DELETE)
- ADD database/migrations/082-order-invoice-issue-mode.sql
- ADD database/scripts/151-verify-order-invoice-issue-mode.sql
- ADD database/scripts/152-rollback-order-invoice-issue-mode.sql
- MODIFY src/TAPortal.Integrations/Tingee/OrderInvoices.cs
- MODIFY src/TAPortal.Integrations/Tingee/SqlOrderInvoiceStore.cs
- MODIFY src/TACustomerPortal.Web/Services/PaymentStore.cs
- MODIFY src/TACustomerPortal.Web/Models/PaymentModels.cs
- MODIFY src/TACustomerPortal.Web/Controllers/OrdersController.cs
- MODIFY src/TACustomerPortal.Web/Views/Orders/Create.cshtml
- MODIFY src/TACustomerPortal.Web/Views/Orders/Details.cshtml
- MODIFY src/TACustomerPortal.Web/wwwroot/js/cp-tour.js
- MODIFY tests/TACustomerPortal.Tests/SafeOrderCompleteTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerEInvoiceTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerPaymentsTests.cs
- MODIFY tests/TACustomerPortal.Tests/SafeCustomerTourTests.cs

## Migration SQL (KHÃ”NG tá»± cháº¡y)
- Database: TAPortalSys
- Script / absolute path: database/migrations/082-order-invoice-issue-mode.sql
- Thá»© tá»± cháº¡y: sau 081; cháº¡y trÆ°á»›c khi deploy TACustomerPortal.Web (OrderSelect vÃ  ClaimAsync Ä‘á»c cá»™t má»›i)
- Preflight / Verify / Rollback: 151-verify-order-invoice-issue-mode.sql / 152-rollback-order-invoice-issue-mode.sql
- Execution: EXECUTED 2026-12-01 06:58:30Z (dry-run PASS, gates PASS, VERIFY_STATUS=PASS)

## Test vÃ  káº¿t quáº£
- TACustomerPortal.Tests: 970 pass.

## Publish
- Project:
- Destination (chá»‰ tá»« config):
- Tráº¡ng thÃ¡i: NOT_PUBLISHED
- Artifact SHA256:
- Smoke test:

## Git
- Branch:
- Commit SHA:
- PR:
- Merge: PENDING_APPROVAL
- Merge SHA:

## Rá»§i ro, quyáº¿t Ä‘á»‹nh vÃ  viá»‡c cÃ²n láº¡i
- ÄÆ¡n cÅ© (InvoiceIssueMode NULL) váº«n theo cÃ i Ä‘áº·t hÃ³a Ä‘Æ¡n nhÆ° trÆ°á»›c.
- ÄÆ¡n Ä‘Ã£ chá»n cÃ¡ch xuáº¥t Ä‘Æ°á»£c xuáº¥t tá»± Ä‘á»™ng cáº£ khi cÃ i Ä‘áº·t hÃ³a Ä‘Æ¡n táº¯t tá»± Ä‘á»™ng (lá»±a chá»n trÃªn Ä‘Æ¡n Ä‘Æ°á»£c Æ°u tiÃªn).
