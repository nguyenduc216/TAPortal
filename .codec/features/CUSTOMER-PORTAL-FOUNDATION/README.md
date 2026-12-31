# Feature: CUSTOMER-PORTAL-FOUNDATION

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Tên: Customer Portal MVP 01 Checkpoint 1
- Mục tiêu:
- Phạm vi / ngoài phạm vi:
- Kiến trúc / bảng liên quan:
- Các phụ thuộc:
- Trạng thái: ACTIVE

## Change history

| Change ID | Ngày UTC | Nội dung | Commit SHA | Migration | Publish | Merge |
|---|---|---|---|---|---|---|
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261027T141827Z-E64647` | 2026-10-27 | Customer Portal MVP 01 Checkpoint 1 | 1d048d1ec3b52cda301c18154949bb1e1ac41c8f | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |

## Verified baseline and checkpoint state
Existing source already implements independent Customer Portal login/logout, company selection, dashboard, profiles, shared password changes and SYS_ADMIN-only membership management. No feature history preceded this change; baseline verified from source/PR #7, not assumed from chat.
Checkpoint 1 adds fixed session lifetime across company switches, no-store sensitive pages, TAPortalSys SQL guards and SQL-free HTTP security tests. Release build: 0 errors/warnings. Tests: 34 pass, 0 fail; 25 legacy SQL test methods skipped by Codec policy.
Status: SOURCE_AND_SAFE_TESTS_COMPLETE. SQL CRUD/real Admin regression, schema audit and IIS/browser UAT await operator. No SQL, publish, deploy or merge performed. See current change/report for exact paths, files, limits and handoff.
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261028T005216Z-E6FF4A` | 2026-10-28 | Customer Portal MVP01 Publish Checkpoint 3 | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |

## Checkpoint 3 current state
Release build and 34 selected safe tests PASS; 3 Codec tests PASS. Conventional publish paths configured; Customer-only artifact publishing authorized. BLOCKED before publish: IIS services running but effective mappings unreadable due to permissions. No target folder created, no publish/hash, no IIS/SQL changes. Operator reports DB VERIFIED_WITH_WARNINGS and 0 memberships; do not rerun migration 008. See current report/runbook for handoff. Prior checkpoint statements above are historical.
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261028T074006Z-654653` | 2026-10-28 | DEV TEST machine policy and Customer Portal local publish | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |

## Current DEV/TEST checkpoint ? supersedes earlier publish blocker
Local Customer Portal artifact PUBLISHED to the conventional target. Release build 0 warnings/errors; 34 safe tests and 3 Codec tests PASS. Database VERIFIED_WITH_WARNINGS by operator; no SQL run. IIS NOT_CHECKED / NOT_DEPLOYED; no server access required or permitted. See latest report and SHA256 manifest for evidence. Earlier checkpoint descriptions are historical.
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261028T075636Z-260F08` | 2026-10-28 | Checkpoint 4 local smoke and manual functional acceptance | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |

## Checkpoint 4 - current status
CHECKPOINT_4A: PASS (existing artifact integrity, isolated localhost startup and 10 anonymous GET checks). CHECKPOINT_4B: PENDING_OPERATOR; UAT-01 through UAT-09 NOT_RUN. CUSTOMER_PORTAL_MVP01: NOT_YET_ACCEPTED. Runtime process stopped, artifact unchanged, no republish or SQL access; database NOT_VERIFIED for this checkpoint. No application source changes. See latest report and docs/customer-portal-checkpoint4-uat.md. Prior entries remain historical.
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261104T052602Z-922EA0` | 2026-11-04 | Admin resets a Customer Portal password; customer must change it at next sign-in | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261104T064318Z-148859` | 2026-11-04 | Customer Portal forgot-password by email (SMTP, one-time 30-minute link) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261104T103400Z-124DDE` | 2026-11-04 | Xoá 10 khách hàng mẫu KH0001-KH0010 (giữ TVGPTA), có bảng lưu và rollback | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261104T112825Z-F9FA74` | 2026-11-04 | Gói dịch vụ: quản lý gói (hóa đơn / tra soát giao dịch / combo), số dư khách hàng, giao dịch mua gói; trang mua gói trên Customer Portal | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261104T155401Z-13E2DF` | 2026-11-04 | Gói dịch vụ: sửa lỗi trùng tên cột DisplayName trong danh sách giao dịch mua gói | cdc3432 | NOT_APPLICABLE | DEPLOYED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261105T235309Z-2AA0D3` | 2026-11-05 | Customer Portal: tự đăng ký doanh nghiệp (tra MST) và khách hàng linh hoạt theo loại (khách lẻ/hộ KD/doanh nghiệp/tổ chức) | b3074b4 | EXECUTED | DEPLOYED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T012601Z-147F73` | 2026-11-06 | Customer Portal: MISA e-invoice settings and automatic invoice for paid QR orders | 71cb50a | EXECUTED | DEPLOYED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T042042Z-D6E634` | 2026-11-06 | Shell: button formaction/formtarget (MISA templates, draft preview) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T044512Z-10B30D` | 2026-11-06 | MISA template id (GUID): InvoicePattern varchar(50) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T045730Z-1DF625` | 2026-11-06 | Checkbox hidden fallback order (auto-issue, email, package active) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T053314Z-D0B894` | 2026-11-06 | Logo doanh nghiệp và khách hàng; trang QR đơn hàng công khai (/pay/{token}) | 024 | EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T062358Z-2721FA` | 2026-11-06 | Logo ở danh sách khách hàng, thanh bên và Admin portal | — | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T064001Z-46830A` | 2026-11-06 | Khach hang: MST dan co khoang trang, dien thoai/Zalo tu bo khoang trang, form rong 3 cot | 7ded836 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T071511Z-E55D21` | 2026-11-06 | Trang QR: khach hang ben trai, nguoi ban ben phai, icon ngan hang o giua | fdbc25d | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T072739Z-09CEBF` | 2026-11-06 | Trang QR: anh chia se, nut Chuyen khoan mo app ngan hang, luu thong tin hoa don khi tra cuu duoc MST | 0bb7fe1 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T073457Z-C2D04D` | 2026-11-06 | Trang QR: dau tich xanh khi da thanh toan, chi tiet hang hoa duoi tieu de | c7b4115 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T074510Z-F0495F` | 2026-11-06 | Danh sach don hang: cot trang thai hoa don dien tu | 1329373 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T145102Z-9F4A81` | 2026-11-06 | Customer Portal logo: clean vector redraw, favicon and link-preview image | 0037f2a | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261106T235029Z-86E87C` | 2026-11-06 | E-invoice: create a draft (status DRAFT) when MISA cannot sign, instead of failing | 4c6618d | EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261107T004158Z-0D7E07` | 2026-11-07 | E-invoice settings: MISA HSM warning and issue mode (HSM signed / draft for manual signing / none) | a917153 | EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261107T020426Z-95622D` | 2026-11-07 | Customer Portal: staff accounts and per-function permissions (Xem / Quản lý) | c16e082 | EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261107T022032Z-9A2C1B` | 2026-11-07 | Revert Customer Portal staff accounts and per-function permissions (operator: TA Portal only) | 03432e8 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261107T041035Z-5D1386` | 2026-11-07 | Drop the unused Customer Portal member permissions (migration 030) | 9d2764d | EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261107T070538Z-03398E` | 2026-11-07 | Xung ho Hoa don tu dong tren Customer Portal, dong San pham cua T.A cuoi sidebar | 1bdb338 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261107T071821Z-4EA212` | 2026-11-07 | Ten nguoi gui email he thong: Hoa don tu dong | 0a60596 | EXECUTED | NOT_APPLICABLE | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261109T162008Z-1FF4B8` | 2026-11-09 | San pham khach hang va gia rieng theo khach | 7fbdc2c | EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261110T060913Z-B1DDA6` | 2026-11-10 | Tai anh QR kem thong tin va sua link mo app ngan hang dien san | bd93fff | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261110T064757Z-60CE97` | 2026-11-10 | Sua dau ngoac thua lam trang thanh toan hien '} else {' | c964ffd | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261110T070417Z-914962` | 2026-11-10 | Nut sao chep tren trang thanh toan va danh sach app ngan hang tu VietQR | 8972a5e | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261111T112456Z-A427C0` | 2026-11-11 | Chi tiet don: sua giao dien mobile, doi thoi han / tao lai QR | 77e4ec7 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261111T114023Z-9B9B64` | 2026-11-11 | The trang thai truot ngang tren dien thoai | a34bca6 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261111T115031Z-7CC4D1` | 2026-11-11 | Danh sach don: cham mau trang thai, mo ta thu gon | 075af61 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261112T054901Z-6AAF00` | 2026-11-12 | Logo mới Hóa đơn tự động (vòng hóa đơn điện tử) | 4bad975 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261112T062541Z-73C192` | 2026-11-12 | Đăng ký cá nhân, mật khẩu gửi email, mẫu email và điều khoản dịch vụ | 0f5c9d4 | EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261112T101303Z-AC77C1` | 2026-11-12 | Trang đăng nhập/đăng ký: minh họa thu tiền → hóa đơn và nền động | 889619c | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261112T150549Z-6358B3` | 2026-11-12 | Sign-in gold panel fills wide screens | 306c51f | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261113T010304Z-58774A` | 2026-11-13 | Card thong ke dang slide ngang tren mobile (portal + hoa don) | 14ac25b | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261113T052254Z-6CA9E4` | 2026-11-13 | QR tu tao lai khi chet, chan trang email, menu theo trang dang mo | ddfe35a | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261113T082428Z-870E4D` | 2026-11-13 | Card groups always one sliding row on every screen (portal + invoice) | de35119 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261113T103709Z-09BFF1` | 2026-11-13 | Payment page bridge: moving dot and bank pulse, also under reduced motion | 7b4d3fa | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261117T025701Z-8C4E0F` | 2026-11-17 | Payment page: maker line 'Sản phẩm của Tư vấn giải pháp T.A' at the bottom | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261125T011923Z-62D427` | 2026-11-25 | Hướng dẫn kết nối Zalo OA cạnh màn hình Cài đặt thông báo | c126e55 | NOT_APPLICABLE | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261127T165527Z-02BE59` | 2026-11-27 | Order details: customer info and invoice email dialogs | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T042908Z-EF84B0` | 2026-11-28 | Order details: progress timeline and paid state | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T043400Z-BA4498` | 2026-11-28 | E-invoice: saved template list per provider, pick the default | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T045242Z-F11047` | 2026-11-28 | E-invoice: provider logos on the provider cards | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T050250Z-AC5601` | 2026-11-28 | E-invoice: demo and production connections side by side, template list picks the default, Add template button | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T064426Z-053FFF` | 2026-11-28 | E-invoice environment tiles: production green, demo amber | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T093704Z-69B7C1` | 2026-11-28 | SoftDreams production connect: code 111 (Mau khong kha dung) is a valid login; lookup sends the pattern | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T093724Z-9A7AC0` | 2026-11-28 | SoftDreams production connect: code 111 is a valid login; lookup sends the pattern | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T095103Z-2AB420` | 2026-11-28 | SoftDreams account card: environment tiles replace the summary, active tile can change its account | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T144417Z-7472ED` | 2026-11-28 | One-off data: copy T.A Portal customers into the TVGPTA invoice-app customer list | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T153944Z-583C84` | 2026-11-28 | Paged lists without a pager bar get one: customers, orders, products, collections | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261129T060915Z-A60944` | 2026-11-29 | Orders: save first then Create QR as its own step; prices before or including VAT per order with a company default | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261129T170834Z-B6C719` | 2026-11-29 | Danh sach chon co o tim kiem tu dong | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T021827Z-8D97D1` | 2026-11-30 | Sua loi luu don hang bi tu choi 400 | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T043252Z-CE5B19` | 2026-11-30 | Tien do don hang dang ngang tren dau trang | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T045516Z-21DC97` | 2026-11-30 | Buoc tao don chi xong khi da tao QR | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T053457Z-6D1A8B` | 2026-11-30 | Tao QR co xac nhan, link QR chi hien khi da co QR | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T065813Z-1AB813` | 2026-11-30 | Link Tao QR tren tien do noi bat hon | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T071022Z-472381` | 2026-11-30 | Tong quan bo the Sap ra mat, liet ke dich vu dang chay | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261128T162525Z-DC1C92` | 2026-11-28 | Huong dan su dung tung buoc (product tour) trong Hoa don tu dong | ae15cb3 | NOT_EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T073626Z-B1B9D0` | 2026-11-30 | Timeline cai dat ban dau tren Tong quan va tour cho tung buoc | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T082043Z-0DB6B9` | 2026-11-30 | Tien do don: dong trang thai truoc, bo so tien | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T083220Z-F38EAF` | 2026-11-30 | Trang thanh toan va anh QR them so tai khoan VA | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T091703Z-A3D933` | 2026-11-30 | Trang thanh toan sao chep ma don va so VA, noi dung khong rot dong | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T092726Z-3A27FC` | 2026-11-30 | Trang thanh toan bo sao chep so tai khoan goc khi tra vao VA | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T102515Z-B1A878` | 2026-11-30 | Trang thanh toan co huong dan su dung cac buoc chuyen khoan | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T103752Z-45E5F8` | 2026-11-30 | Huong dan chuyen khoan co hinh minh hoa buoc 3 va 4 | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T131416Z-00482D` | 2026-11-30 | Pay link preview shows seller and transfer content | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T134219Z-4702A1` | 2026-11-30 | Send the order QR as a picture | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T134928Z-2BC19A` | 2026-11-30 | Fix QR share button icons size | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T135746Z-7B9D06` | 2026-11-30 | SoftDreams: nút Kiểm tra mẫu (chỉ đọc) trên trang Hóa đơn điện tử | — | NOT_EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T140000Z-9DFA2D` | 2026-11-30 | QR image link serves the full picture | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T143322Z-B40538` | 2026-11-30 | Installable app and web push notifications | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T144746Z-74D207` | 2026-11-30 | Link ảnh QR luôn kiểm tra mã còn sống mỗi lần mở | — | NOT_EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T152219Z-02BD06` | 2026-11-30 | In standee QR tĩnh cho từng tài khoản nhận tiền (migration 077) | — | EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T152200Z-EAA53B` | 2026-11-30 | Push notice inside the open page | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T154042Z-16200C` | 2026-11-30 | Nút In standee: cách đều các nút, màu xanh nhạt riêng | — | NOT_EXECUTED | DEPLOYED | MERGED |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T154822Z-B09491` | 2026-11-30 | Push offer remembered per account and standee editor polish | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T164207Z-92CCB8` | 2026-11-30 | Standee account box and Tien ve push | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T174555Z-1B5416` | 2026-11-30 | Bank link guide per bank and account type | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261130T182804Z-EA3599` | 2026-11-30 | QR card link preview for Zalo with expiry state | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T032951Z-B94076` | 2026-12-01 | Hoàn thành đơn hàng: ghi nhận tiền thu ngoài QR (migration 080) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T055238Z-833574` | 2026-12-01 | Product price VAT flag, thousands dots, typed lines become products | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261201T065554Z-F6BA9F` | 2026-12-01 | Order invoice: issue, draft or none (migration 082) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T043659Z-589F91` | 2026-12-02 | Thu định kỳ: bảng lịch gửi QR hằng tháng qua Zalo, tab công nợ | — | 086 EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T141207Z-C3F05D` | 2026-12-02 | Hóa đơn điện tử: gửi Zalo OA kèm link xem hóa đơn sau khi xuất | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T150657Z-6BF733` | 2026-12-02 | Đơn hàng: lịch sử (ai tạo, QR, hủy, hóa đơn, tin Zalo/email và nội dung) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T201400Z-006C51` | 2026-12-02 | Sản phẩm: mô tả, QR nội bộ, trang bán hàng tự tạo đơn; khách hàng không giới hạn lượt giao dịch | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T212236Z-F0D69D` | 2026-12-02 | Zalo OA tự trải nghiệm: lời chào bước 1, danh sách lựa chọn bước 2, link mời có sẵn số điện thoại | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261202T235154Z-ED1D98` | 2026-12-02 | Sản phẩm: ô bật trang bán hàng trên tiêu đề QR; Zalo OA của T.A lấy sản phẩm đã bật trang bán | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B` | 2026-12-03 | Bán gói qua Zalo OA: thanh toán xong tự tạo tài khoản, kích hoạt gói, gửi mật khẩu và hóa đơn; tin Zalo có nút bấm | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T144841Z-ECCC8A` | 2026-12-03 | Dashboard business figures, order payment list, gym demo data (one-off 993) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T173023Z-AF7E26` | 2026-12-03 | Tra cứu hóa đơn /pay: thêm Xem hóa đơn online bên cạnh Tải, cùng captcha | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T184644Z-9042F4` | 2026-12-03 | Trang bán hàng: dấu tích Xuất hóa đơn điện tử (tích = xuất, không tích = nháp + ghi chú, lịch sử) | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261214T170220Z-AAD97C` | 2026-12-14 | Thu gon the Hieu qua kinh doanh tren Tong quan | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261229T093439Z-068262` | 2026-12-29 | Noi dung don hang tren anh QR thanh toan | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261231T132317Z-A1148A` | 2026-12-31 | Invoice retry on temporary refusals and Telegram alert | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
| `CUSTOMER-PORTAL-FOUNDATION-CHG-20261231T132407Z-32AAEA` | 2026-12-31 | Don hang va QR: tim kiem nang cao theo tung truong | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
