# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B`
- Created UTC: 2026-12-03T00:53:54.179819+00:00
- Tiêu đề: Bán gói qua Zalo OA: thanh toán xong tự tạo tài khoản, kích hoạt gói, gửi mật khẩu và hóa đơn; tin Zalo có nút bấm
- Trạng thái: IMPLEMENTED

## Yêu cầu và phạm vi
Operator 2026-12-03: tự kích hoạt gói, gửi thông tin mật khẩu kèm link hóa đơn điện tử; các bước cần người dùng tương tác với Zalo OA phải có nút bấm (mở link mua hàng, mở link hóa đơn đã kèm mã).
- Tin Zalo OA có nút (oa.open.url): lời chào (Lấy mã liên kết), bước 2 (Đăng ký tài khoản + Mua từng gói), chọn số (Đăng ký / Mua ngay), mã QR (Mở trang thanh toán), hóa đơn (Xem hóa đơn = trang đơn hàng #invoice, Tải hóa đơn PDF), kích hoạt gói (Đăng nhập, Xem hóa đơn). Zalo từ chối tin có nút thì gửi lại dạng chữ kèm địa chỉ.
- Sản phẩm của T.A (đơn vị dùng chung OA) chọn được "Gói dịch vụ kích hoạt khi khách thanh toán".
- Webhooks: PackageSaleWorker 20 giây/lần: đơn PAID của T.A trong 7 ngày có dòng sản phẩm gắn gói → giữ chỗ (PackageSaleActivations) → tìm tài khoản theo MST (không MST: theo SĐT chủ tài khoản) hoặc tạo mới (tên đăng nhập = SĐT Zalo, mật khẩu tạm, bắt đổi khi đăng nhập) → RequestAsync + ConfirmPaidAsync mỗi đơn vị số lượng → tin Zalo kèm nút; chat đóng thì gửi mật khẩu tạm qua ZNS → ghi lịch sử đơn (che mật khẩu).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)

## Migration SQL (KHÔNG tự chạy)
- Database: TAPortalSys
- Script: database/migrations/098-package-sale-activations.sql (chạy với tên 097; đổi số vì phiên SERVICE-PACKAGES cũng dùng 097/179/180) (CustomerProducts.ServicePackageId + bảng PackageSaleActivations)
- Thứ tự chạy: sau 097 (095 giữ chỗ one-off)
- Preflight / Verify / Rollback: 181 / 181 / 182
- Execution: EXECUTED 2026-12-03T01:04:57Z (pre-check NOT_APPLIED, dry-run PASS/NOT_APPLIED, gates PASS 1036 Safe, real run PASS); câu truy vấn đơn đã thanh toán chạy thử chỉ-đọc trên production OK

## Test và kết quả
- dotnet test TACustomerPortal.Tests Release: 1037 passed, 0 failed (mới: SafePackageSaleTests; SafeZaloOaChatTests kiểm nút + gửi lại khi Zalo từ chối nút).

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

## Bổ sung: hóa đơn người tiêu dùng (operator 2026-12-03)
- Người mua chỉ nhập SĐT trên trang bán hàng (khách hàng tên "Khách 0xxxxxxxxx") được xuất hóa đơn ghi "Người mua không lấy hóa đơn" (cả MISA/Viettel qua Tingee và EasyInvoice), không ghi tên tạm. OrderInvoiceRules.PlaceholderName/RetailName.
- One-off 992 (verify 992, rollback 993): giá sản phẩm "Gói Cơ bản" của T.A tạm 50.000đ để thử thật; không commit.

## Bổ sung: đăng ký và bước 2 (operator 2026-12-03, sau lần thử thật)
- Đăng ký: không có tên doanh nghiệp thì gợi ý tên đăng nhập là SĐT; kiểm tra trùng ngay khi gõ (GET /account/username-check, rate limit "lookup", vào danh sách endpoint ẩn danh); gợi ý tự động bị trùng thì đổi sang tên_2..tên_9 còn trống.
- OA bước 2: bỏ dòng "Đăng ký" (mua gói là tự có tài khoản); tiêu đề "CHỌN GÓI DỊCH VỤ BẠN QUAN TÂM"; 2 nhóm, mỗi nhóm 1 tin kèm nút: "Gói sử dụng Hóa đơn tự động" (sản phẩm gắn gói dịch vụ) và "Gói tư vấn kế toán - thuế" (sản phẩm còn lại); đánh số liên tục.
- One-off 994 (verify 994, rollback 995): 3 sản phẩm tư vấn của T.A (Kiểm tra nhanh - phát hiện rủi ro 700.000; Tư vấn chuyên sâu - giải quyết rủi ro 1.500.000; Đồng hành thuế 03 tháng 5.900.000; giá gồm VAT 8%, bật trang bán hàng); không commit.

## Bổ sung: switch, gắn gói ở T.A Portal, tài khoản trên trang mua (operator 2026-12-03)
- Form sản phẩm (Hóa đơn tự động, dùng chung): ô bật trang bán hàng thành switch ở góc phải tiêu đề; bỏ ô chọn gói dịch vụ (lưu sản phẩm không còn ghi ServicePackageId).
- T.A Portal → Gói dịch vụ → Sửa gói: khung "Bán qua Zalo OA của T.A" chọn sản phẩm (danh mục T.A) bán gói đó; IServicePackageStore.SaleProductsAsync/SetSaleProductAsync, có audit SERVICE_PACKAGE_SALE_PRODUCT_SET.
- Trang mua (/sp) chỉ với sản phẩm bán gói: khung "Tài khoản Hóa đơn tự động": tên đăng nhập mặc định SĐT, sửa được, kiểm tra trùng khi gõ và khi gửi; SĐT đã xác thực có tài khoản thì báo cộng gói vào tài khoản đó. Tên chọn lưu theo đơn (migration 100, dbo.PackageSaleRequests, verify 185, rollback 186); kích hoạt dùng tên này nếu còn trống, không thì SĐT.

- Migration 100 EXECUTED 2026-12-03T03:07:19Z (dry-run PASS/NOT_APPLIED, gates PASS); deploy 204ead9 invoice/webhooks/portal DEPLOYED, health 200.

- Tên đăng nhập trên trang mua gói và khi tự tạo tài khoản: theo tên doanh nghiệp (UsernameRules.FromCompany, bỏ loại hình, không dấu, tối đa 30 ký tự), không có tên (hoặc tên tạm "Khách 0…") mới theo SĐT.
- One-off 996 (verify 996, rollback 997): xóa hẳn tài khoản test CN89567466 (khách hàng, người dùng chủ, quyền truy cập; không có đơn, gói, ngân hàng); dòng nhật ký đăng ký giữ lại với UserId NULL. EXECUTED 2026-12-03T03:24:17Z, không commit.

- Trang mua: tạo đơn xong ở lại trang, hiện popup "Đã tạo đơn hàng …", nút "Quay lại Zalo OA" (zalo.me/<OA hệ thống>); chỉ khi chưa gửi được Zalo mới có nút "Mở trang thanh toán".
- Ảnh QR gửi Zalo: tải ảnh từ link rồi đưa lên Zalo (POST v2.0/oa/upload/image), gửi bằng attachment_id cho nét; không tải được thì gửi link như cũ.
- One-off 998 (verify 998, rollback 999): xóa hẳn 5 đơn test của T.A (DH261203-0001, DH261202-0003, DH261202-0002, DH261201-0003, DH261201-0001; không có thanh toán/hóa đơn) cùng dòng hàng, lịch sử, lượt gửi Zalo, tên đăng nhập đã chọn. EXECUTED 2026-12-03T03:50:52Z, không commit.
- One-off 984 (verify 984, rollback 985; operator 2026-12-03 "xóa tài khoản todox", chọn xóa hẳn): xóa tài khoản Hóa đơn tự động TODOX (khách hàng, người dùng chủ, quyền truy cập, hồ sơ, người đại diện, logo, tài khoản hệ thống, đăng ký thanh toán, đăng ký thông báo đẩy, 1 công việc + 1 hoạt động trong T.A Portal); giữ người mua KH002 của T.A cùng đơn đã thu và đã xuất hóa đơn, chỉ bỏ liên kết. Dry-run PASS (lần đầu DRY_RUN_FAILED do lỗi cú pháp ở rollback, đã sửa), EXECUTED 2026-12-03T14:13:04Z, không commit.
- One-off 982 (verify 982, rollback 983; operator 2026-12-03 "xóa luôn khách KH002 đi khỏi database"): xóa hẳn người mua KH002 của T.A cùng logo, và khách KH002 mà đồng bộ hai chiều vừa tạo lại trong T.A Portal (không có dữ liệu khác); đơn DH261106-0001 đã thu, đã xuất hóa đơn được giữ, chỉ bỏ gắn người mua (ContactId NULL). Dry-run PASS, EXECUTED 2026-12-03T14:28:48Z, không commit.
- One-off 978 (verify 978, rollback 979; operator 2026-12-04): 4 hạng gói hóa đơn điện tử + 1 chữ ký số HSM nâng cao 12 tháng (HD-CO-BAN 300 HĐ 2.500.000/3.200.000; HD-TIEU-CHUAN 1.000 HĐ 2.900.000/3.700.000; HD-NANG-CAO 5.000 HĐ 5.600.000/7.000.000; HD-DAC-BIET 100.000 HĐ 37.500.000/47.000.000; COMBO, giao dịch = số HĐ, 365 ngày, workspace/TK ngân hàng/người dùng/mẫu riêng = 1000 (không giới hạn), webhook+API từ Tiêu chuẩn, hết thì dừng) và gói lẻ HD-LE-1000 (1.000 HĐ + 1.000 GD, 1.160.000); 3 gói cũ ngừng bán (khách đã mua giữ nguyên); 3 sản phẩm gói của T.A trỏ sang gói mới tại chỗ (giữ link bán hàng), thêm 2 sản phẩm (Gói Đặc biệt, Gói hóa đơn lẻ 1.000 số). Code "không giới hạn" deploy portal/invoice/webhooks 78c8106 trước. Dry-run PASS, EXECUTED 2026-12-03T17:15:43Z, không commit.
- One-off 976 (verify 976, rollback 977; operator 2026-12-04 "Gộp rồi sửa"): MST của T.A là 4202032682 (4020032682 trên TVGPTA sai số kiểm tra và mã tỉnh). Gộp khách T.A Portal "TA" (hồ sơ, 1 người đại diện, 7 tài khoản hệ thống) vào TVGPTA, xóa khách "TA" và người mua "TA" của T.A (không có đơn), TVGPTA nhận MST 4202032682, cài đặt Zalo OA hệ thống sharedTaxCodes đổi theo (bán gói kích hoạt theo mã này). Dry-run PASS, EXECUTED 2026-12-03T17:29:14Z, không commit.
- One-off 974 (verify 974, rollback 975; operator 2026-12-04 "giá gốc để đều giảm 20%"): ListPrice HD-CO-BAN 3.125.000, HD-TIEU-CHUAN 3.625.000, HD-DAC-BIET 46.875.000 (HD-NANG-CAO 7.000.000 giữ). Dry-run PASS, EXECUTED 2026-12-03T17:32:36Z, không commit.
- Zalo OA (operator 2026-12-05): bước 2 sau khi xác minh số điện thoại là link gian hàng của doanh nghiệp dùng chung OA (nút "Xem gian hàng", tối đa 5 gian hàng đang bật), không còn liệt kê sản phẩm; link mang mã z (số đã xác minh, 7 ngày) và trang gian hàng chuyển tiếp z sang từng sản phẩm để trang mua điền sẵn số. MENU hoặc nhắn số gửi lại link. Chưa doanh nghiệp nào có gian hàng thì vẫn gửi danh sách sản phẩm như cũ. Cú pháp xác minh: XM + số điện thoại viết liền (XM0912345678); XM-…, HD-… hoặc số trơn vẫn nhận. Kiểm tra: quy trình chat chạy trên Zalo OA hệ thống (T.A) cho các doanh nghiệp có MST trong "Doanh nghiệp dùng chung OA"; OA riêng của doanh nghiệp chưa có webhook chat. Tests Safe 1144 PASS.
- Trang gian hàng điện thoại: logo nhỏ cạnh tên; thông tin công ty mặc định thu gọn (2 dòng + "Xem thêm thông tin") ở mọi màn hình (a7e98c2, 8139d25, deploy invoice).
- Zalo OA riêng của doanh nghiệp (operator 2026-12-05 "làm tiếp"): mọi doanh nghiệp tự cài Zalo OA trên Hóa đơn tự động (App ID + OA Secret Key, Webhook URL https://webhook.hoadontudong.vn/zalo/oa) chạy cùng quy trình: webhook nhận ra OA theo app_id và kiểm chữ ký bằng OA Secret Key của chính doanh nghiệp; lời chào mang tên doanh nghiệp; XM+số → mã ZNS (mẫu OTP của doanh nghiệp, để trống thì gửi bằng OA hệ thống); xác minh xong gửi link gian hàng của doanh nghiệp đó. Người theo dõi OA doanh nghiệp tách riêng (ZaloOaUsers.CustomerId), OA hệ thống không gửi tới họ. Form kênh Zalo của doanh nghiệp thêm 3 ô không bắt buộc: OA Secret Key, mẫu ZNS OTP, mã xác thực domain (trang zalo_verifier<mã>.html nhận cả mã của doanh nghiệp). Migration 105-zalo-oa-company.sql (verify 195, rollback 196; schema, commit): dry-run PASS, gates 1145 PASS, EXECUTED 2026-12-05T15:35:20Z (verify PASS).
- Trang gian hàng (operator 2026-12-05): /gian-hang/{slug} công khai như trang Facebook (ảnh bìa, logo, tên, khẩu hiệu, hotline, địa chỉ, email, website, Facebook, MST, giới thiệu, màu chủ đạo; trống thì lấy hồ sơ doanh nghiệp), tìm sản phẩm theo tên (bỏ dấu), thẻ sản phẩm có ảnh, giá, giá khuyến mãi, nhãn khuyến mãi, mở trang bán hàng /sp. Sản phẩm: ô "Hiện trên gian hàng" (tự bật trang bán hàng), giá khuyến mãi + nhãn (trang bán hàng bán theo giá khuyến mãi), tối đa 8 ảnh phụ; trang bán hàng hiện ảnh dạng slide và nút quay lại gian hàng. Thiết lập ở Sản phẩm → Trang gian hàng. Migration 103 (verify 191, rollback 192): cột ShowInStore/PromoPrice/PromoLabel, bảng CustomerProductImages và CustomerStorefronts. Pre-check NOT_APPLIED, dry-run PASS, backup COPY_ONLY + VERIFYONLY, gates 1134 PASS, EXECUTED 2026-12-05T09:23:49Z (verify PASS).
- Nhóm sản phẩm trên gian hàng (operator 2026-12-05): sản phẩm có "Nhóm sản phẩm" (gợi ý nhóm đã dùng) và "Thứ tự trên gian hàng"; gian hàng có thanh chọn nhóm và mỗi nhóm một mục (nhóm xếp theo sản phẩm đầu tiên, không nhóm để cuối). Đơn giá 0 = "Liên hệ báo giá": thẻ hiện "Liên hệ báo giá"/"Liên hệ tư vấn", trang /sp hiện gọi hotline, nhắn Zalo, email thay cho form mua và không nhận đơn; menu Zalo OA bỏ sản phẩm giá 0. Migration 104 (verify 193, rollback 194): cột GroupName, StoreSort. Pre-check NOT_APPLIED, dry-run PASS, gates 1135 PASS, EXECUTED 2026-12-05T09:56:45Z (verify PASS).
- One-off 966 (verify 966, rollback 967; operator 2026-12-05, không commit): gian hàng T.A /gian-hang/tu-van-giai-phap-ta (khẩu hiệu, giới thiệu, hotline, email, website, địa chỉ theo tuvangiaiphapta.vn, màu #052b50, ảnh bìa AI); 8 sản phẩm bán của T.A vào nhóm "Gói Hóa đơn tự động" / "Kế toán – Thuế" có ảnh AI; thêm 13 dịch vụ "Liên hệ báo giá" (giá 0) theo danh mục website trong các nhóm Kế toán – Thuế, Thành lập & Pháp lý doanh nghiệp, Tư vấn doanh nghiệp, mỗi dịch vụ 1 ảnh AI (79AI: Seedream 5.5 / GPT Image 2.6 Flare). Dry-run PASS, gates 1135 PASS, EXECUTED 2026-12-05T10:35:38Z (verify PASS).
- One-off 968 (verify 968, rollback 969; operator 2026-12-05, không commit): làm lại ảnh 19 sản phẩm + ảnh bìa gian hàng T.A bằng 79AI tài khoản T.A (GPT Image 2.6 Flare, ảnh mẫu là 6 nhân viên T.A, vest trơn không logo; ảnh bìa là ảnh tập thể); danh mục theo tuvangiaiphapta.vn/dich-vu: ẩn "Hồ sơ hoàn thuế GTGT" và "Kế toán – thuế hộ kinh doanh", gộp thành "Hộ kinh doanh – đăng ký, sổ sách & kê khai", thêm "Hóa đơn điện tử & chữ ký số" (liên hệ báo giá), nhóm "Tư vấn doanh nghiệp" đổi thành "Tư vấn & Công nghệ". Dry-run PASS, gates 1135 PASS, EXECUTED 2026-12-05T11:23:22Z (verify PASS).
- One-off 970 (verify 970, rollback 971; không commit): ảnh bìa T.A cắt đúng tỉ lệ 3:1 của khung bìa để không mất đầu người. Dry-run PASS, gates 1135 PASS, EXECUTED 2026-12-05T11:29:01Z (verify PASS).
- One-off 972 (verify 972, rollback 973; không commit): 18 sản phẩm gian hàng T.A đổi sang ảnh vật thể (báo cáo, sổ sách, máy tính, hồ sơ – không có người, 79AI tài khoản T.A); "Tư vấn chuyên sâu" và "Kế toán trưởng thuê ngoài" giữ ảnh nhân viên T.A. Verify so độ dài ảnh từng sản phẩm. Dry-run PASS, gates 1135 PASS, EXECUTED 2026-12-05T11:45:23Z (verify PASS).
- One-off 974 (verify 974, rollback 975; không commit): lưu 62 ảnh đã làm cho gian hàng T.A (18 ảnh vật thể, 21 ảnh nhân viên, 2 ảnh tập thể, 21 ảnh bản đầu) vào thư viện Media website tuvangiaiphapta.vn (dbo.WebsiteMedia, tên file ta-tu-lieu-*, JPEG ≤1280px, ảnh tập thể 2016px, tổng ~8 MB) làm tư liệu. Dry-run PASS, gates 1135 PASS, EXECUTED 2026-12-05T11:49:18Z (verify PASS); /media/{id} trả 200 image/jpeg.
- Gian hàng: ô giới thiệu / sản phẩm có min-width:0 để hàng nút nhóm cuộn trong ô, trang không tràn ngang ở bề rộng ~780px.

- Popup trang mua: nút "Quay lại khung chat Zalo" đóng trình duyệt trong Zalo (window.close), không đóng được thì hướng dẫn bấm ✕; báo trước khi gói sẽ cộng vào tài khoản đã có (MST đã có tài khoản, hoặc SĐT đã xác thực có tài khoản).
- Tên đăng nhập khi không có tên doanh nghiệp: "g" + SĐT (UsernameRules.FromPhone) ở trang đăng ký, trang mua và tài khoản tự tạo; tên tạm "Khách 0…" không dùng để gợi ý và không điền sẵn vào ô tên. Tin kích hoạt cho tài khoản có sẵn: "Gói đã được cộng vào tài khoản hiện có của bạn".
- Zalo OA: tin có "hỗ trợ", "tư vấn", "xin chào" (có/không dấu) mở lại tin tư vấn ngay: bước 2 nếu đã xác thực SĐT, lời chào bước 1 nếu chưa (bỏ qua giới hạn 7 ngày).

- "Xem hóa đơn" bấm trong Zalo bị treo: trình duyệt trong Zalo (Android) không hiển thị được PDF (server trả trang 0,3 giây, PDF 3,8 giây). Thêm trang /pay/{token}/invoice tự vẽ từng trang hóa đơn bằng pdf.js 3.11.174 (Mozilla, Apache-2.0, lấy qua npm pack, đặt ở wwwroot/lib/pdfjs kèm LICENSE) và nút "Tải PDF"; nút "Xem hóa đơn" ở tin Zalo, tin kích hoạt gói và trang đơn hàng đều mở trang này.

- Operator: gộp xem hóa đơn vào trang /pay: phần hóa đơn của trang thanh toán vẽ hóa đơn ngay trong trang (pdf.js); nút "Tải hóa đơn PDF" mở ô captcha (PayCaptcha như /pay tra cứu), POST /pay/{token}/invoice/download trả file khi đúng mã. Bỏ trang xem riêng (/pay/{token}/invoice chuyển về /pay/{token}#invoice cho link đã gửi). Tin Zalo hóa đơn chỉ còn nút "Xem hóa đơn" → /pay/{token}#invoice.

## Rủi ro, quyết định và việc còn lại
- Deploy 2766cf9 (gộp main có SERVICE-PACKAGES giai đoạn 5): invoice, webhooks, portal DEPLOYED 2026-12-03T01:09Z, health 200; main = 2766cf9.
- One-off dữ liệu 990 (verify 990, rollback 991; dùng số 9xx để không trùng phiên khác): gắn 3 sản phẩm gói của T.A với gói CO-BAN/TIEU-CHUAN/DOANH-NGHIEP; EXECUTED 2026-12-03T01:11:42Z, không commit.
- Chưa kiểm chứng trên Zalo thật: định dạng tin có nút (oa.open.url) của Zalo; nếu Zalo từ chối, hệ thống tự gửi lại dạng chữ kèm link.
- Đơn kích hoạt lỗi (FAILED) không tự chạy lại để tránh cấp gói hai lần; T.A cấp tay trong Portal.
- 2026-12-05: trang Hướng dẫn kết nối Zalo OA thêm bước 8-11 (OA tự trả lời: OA Secret Key, mẫu OTP, xác thực domain, Webhook https://webhook.hoadontudong.vn/zalo/oa, bật gian hàng, khách nhắn XM + SĐT); thẻ Zalo OA có link hướng dẫn và video hoadontudong.vn/huong-dan/#cai-zalo-oa.
- 2026-12-06: TEMPORARY demo price (operator): `DemoVideoPrice` in `ProductSales.cs` makes sale-page orders of T.A's "Gói Cơ bản" cost 50.000 đ (storefront/sale page still show the real price) so the Zalo OA ordering video records a real 50.000 đ transfer and a real 50.000 đ invoice. Self-expires 2026-12-09 00:00 UTC+7; to be removed after recording.
- 2026-12-06: one-off 995 (verify 996, rollback 997; never committed) EXECUTED on operator request: removed one package-sale test account (user, company, package purchase) and T.A's 2 orders of that buyer with lines, events, Zalo sends, bank transaction and usage entry; issued invoices stay in the invoice software. Rows kept in dbo.zz995_* backup tables until the operator confirms; numbers 995-997 reserved.
- 2026-12-06: temporary `DemoVideoPrice` removed after the operator finished recording; "Gói Cơ bản" sale-page orders use the real product price again.
- 2026-12-06: one-off 998 (verify 998, rollback 999; never committed) EXECUTED on operator request: removed the demo buyer account (user, company, membership, package purchase) created by T.A's paid demo order; the order, payment and issued invoice stay, and the order's package-activation record stays with the buyer cleared so it is never activated again. Rows kept in dbo.zz998_* backup tables until the operator confirms.
