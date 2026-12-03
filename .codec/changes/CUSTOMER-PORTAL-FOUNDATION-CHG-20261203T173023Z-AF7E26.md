# Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T173023Z-AF7E26

- Feature ID: `CUSTOMER-PORTAL-FOUNDATION`
- Change ID: `CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T173023Z-AF7E26`
- Created UTC: 2026-12-03T17:30:23Z
- Tiêu đề: Tra cứu hóa đơn /pay: thêm Xem hóa đơn online bên cạnh Tải, cùng captcha
- Trạng thái: DONE

## Yêu cầu và phạm vi
Operator 2026-12-04: "Chỉnh sửa trang này cho phép xem hóa đơn online bên cạnh việc tải hóa đơn, cả 2 đều phải nhập capcha mới thao tác được."
- Trang /pay có 2 nút trong cùng form: "Xem hóa đơn" (mode=view) và "Tải hóa đơn" (mode=download). Cả hai gửi mã tra cứu + mã
  xác nhận; kiểm captcha (dùng 1 lần) trước khi đọc hóa đơn, như trước.
- Xem: trả PDF với Content-Disposition inline (trình duyệt hiển thị); Tải: attachment như cũ.
- Không đổi rate limit, captcha, cách tìm hóa đơn.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TACustomerPortal.Web/Controllers/PayLookupController.cs
- MODIFY src/TACustomerPortal.Web/Views/PayLookup/Index.cshtml
- MODIFY tests/TACustomerPortal.Tests/SafePayLookupTests.cs

## Migration SQL (KHÔNG tự chạy)
- NOT_APPLICABLE.

## Test và kết quả
- dotnet build TAPortal.sln -c Release: 0 lỗi. Safe*: 1118/1118 đạt.

## Publish
- Project: TACustomerPortal.Web → target invoice (Deploy-TARemote.ps1). Kết quả ghi bên dưới.

## Git
- Branch: feature/service-packages-accounts
- Merge: theo OPERATOR STANDING AUTHORIZATION (2026-11-05)

## Rủi ro, quyết định và việc còn lại
- Trên một số trình duyệt Android, PDF hiển thị inline có thể vẫn bị tải về (do trình duyệt, không do server).

## Deploy (2026-12-03 17:35 UTC, source commit 53d74b9)
- invoice / TACustomerPortal.Web: DEPLOYED. Artifact 3f534494d81c49b4c8b0b0da365128bb0367e08c5dfa9fc4e0e3a083d2243d5e,
  package 22038ED79EE02AEB27A99EAB896FB6517DA4C3C69AF9181417DA36BE80133496.
- Kiểm tra trang thật https://app.hoadontudong.vn/pay: có 2 nút "Xem hóa đơn" (view) và "Tải hóa đơn" (download);
  POST mode=view với mã xác nhận sai trả lại trang báo lỗi (HTML), không trả PDF. Chưa thử với một hóa đơn thật (cần mã tra cứu của khách).

## Sửa tiếp (operator 2026-12-04: "Bấm xem hóa đơn thì nó tải file về rồi đứng luôn, đúng ra phải có phần viewer để xem online file PDF")
- Nguyên nhân: trả PDF inline thì trình duyệt tự quyết; nhiều trình duyệt (và trình duyệt trong Zalo) tải file về thay vì hiển thị.
- Sửa: "Xem hóa đơn" (sau captcha) trả trang Views/PayLookup/Viewer.cshtml vẽ từng trang PDF bằng pdf.js có sẵn
  (wwwroot/lib/pdfjs, cùng cách trang /pay/{token}). PDF giữ trong IMemoryCache 10 phút theo khóa ngẫu nhiên 48 hex
  (GET /pay/xem/{key}.pdf, ?download=true để tải). Trang xem có nút "Tải hóa đơn PDF" và "Tra cứu hóa đơn khác".
- File: ADD Views/PayLookup/Viewer.cshtml; MODIFY Controllers/PayLookupController.cs, Models/PaymentModels.cs,
  tests SafePayLookupTests.cs, SafeReleaseRegressionTests.cs (thêm PayLookup.ViewerPdfFile:GET vào danh sách route công khai).
- Build 0 lỗi; Safe* 1118/1118 đạt.
- Deploy invoice eff5934 (2026-12-04): DEPLOYED. Artifact 46486b185a814fa8cbaf493a73fa84da8c39253d10f16a843ec73f262070fd47,
  package 392D524669EE97E0DFE322E65F7488936C46AD2F3B73D609275E30F429ACE43E.
- Kiểm tra trang thật: /pay còn 2 nút view/download; /pay/xem/<khóa 48 hex không có>.pdf → 404; khóa sai định dạng không khớp
  route (chuyển đăng nhập); /lib/pdfjs/pdf.min.js và pdf.worker.min.js → 200. Xem một hóa đơn thật cần operator nhập captcha.

## Sửa lần 3 (operator 2026-12-04: "Vẫn lỗi nhé")
- Nguyên nhân khả dĩ: trình quản lý tải (IDM, hoặc Chrome đặt "tải PDF") chặn cả yêu cầu PDF của trang xem, nên file bị tải
  về và trang xem kẹt ở "Đang tải hóa đơn…".
- Sửa: PDF nhúng base64 trong trang xem, pdf.js đọc bằng getDocument({ data }); trang xem không còn yêu cầu PDF nào.
  Link "Tải hóa đơn PDF" giữ nguyên (/pay/xem/{key}.pdf?download=true).
- Đã thử trên site thật: pdf.js của site vẽ một PDF mẫu nạp từ base64 ra canvas có chữ. Build 0 lỗi; Safe* 1118/1118.
- Deploy invoice f824bfe: DEPLOYED (artifact cf9076283fae485e5dae78457d938d581e8fad6026b030873a47b90512784910).
- Tiếp (operator: trang /Orders/InvoicePdf/{id} xem được, là GET trả PDF không kèm tên file): sau captcha chuyển hướng
  (post/redirect/get) sang GET /pay/xem/{key} (trang xem, PDF nhúng); hết 10 phút báo hết hạn trên trang tra cứu.
  Thêm PayLookup.Viewer:GET vào danh sách route công khai. Build 0 lỗi; Safe* 1118/1118.
- Deploy invoice 2d836ea: DEPLOYED (artifact d796368ed4491bc67acaf6bc2d907e961b12a325a3b12b82a5f89550c3f03ff1,
  package B1840C0CBBAE042369A493E2A188A98D48B80B9F232BF58D559F235854F71823). Trang thật: /pay/xem/<khóa không có> hiện
  trang tra cứu với thông báo hết hạn. Xem hóa đơn thật qua captcha: chờ operator thử.
