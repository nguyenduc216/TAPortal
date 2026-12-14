# Change WEBSITE-TA-CHG-20261214T034044Z-2CAFCD

- Feature ID: `WEBSITE-TA`
- Change ID: `WEBSITE-TA-CHG-20261214T034044Z-2CAFCD`
- Created UTC: 2026-12-14T03:40:44.815132+00:00
- Tiêu đề: Giao dien gon cong cu so sanh thue va ket qua popup
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-14: trang /cong-cu/so-sanh-thue quá nhiều chữ, rối. Mới vào chỉ thấy hướng dẫn nhanh và các ô nhập; kết quả chỉ hiện sau khi bấm nút, dạng popup hoặc chia đôi màn hình.
- Bỏ section "guide" (hướng dẫn dài) khỏi trang; thay bằng dải 3 bước ngắn ở đầu công cụ. Rút gọn intro banner và đầu công cụ.
- Form một cột ở giữa (tối đa 860px). Các đoạn giải thích chuyển vào nút "?" (bấm mới hiện). Khối thuế GTGT doanh nghiệp và "Thông tin thêm" gộp vào một mục thu gọn, tiêu đề tóm tắt cách tính GTGT.
- Nút "Xem kết quả so sánh" dính đáy màn hình. Kết quả ẩn đến khi bấm: màn hình từ 1100px chia đôi (form trái, kết quả phải, tự cập nhật khi đổi số); nhỏ hơn mở màn hình kết quả toàn trang, nút "Sửa số liệu"/Esc để đóng.
- Kết quả gọn: tóm tắt ngắn, ghi chú từng phương án thu gọn "Ghi chú (n)".
- Trợ lý AI: điền xong mở kết quả; nếu còn câu hỏi bổ sung thì trên điện thoại chưa mở để người dùng trả lời trước. Link "Mở trong công cụ" (?f=) mở kết quả ngay.
- Không đổi cách tính (TaxCompare) và API.

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- MODIFY src/TAWebsite.Web/Views/Sections/tax-compare.cshtml
- MODIFY src/TAWebsite.Web/wwwroot/css/cong-cu.css
- MODIFY src/TAWebsite.Web/wwwroot/js/so-sanh-thue.js
- MODIFY src/TAWebsite.Web/wwwroot/js/tro-ly-thue.js
- MODIFY src/TAWebsite.Core/Content/pages/tool-tax-compare.json (bỏ section guide; kiểm tra dbo.WebsiteSections không có bản sửa cho trang này)
- MODIFY tests/TACustomerPortal.Tests/SafeWebsiteTests.cs

## Migration SQL (KHÔNG tự chạy)
- NOT_APPLICABLE

## Test và kết quả
- Release build TAPortal.sln: 0 lỗi. Safe tests: 1184/1184 đạt. git diff --check: OK.
- Chạy thử local: 1024px mở màn hình kết quả, đóng bằng "Sửa số liệu" và Esc; 1440px chia đôi qua link ?f=; 375px không tràn ngang, nút "?" mở giải thích.

## Publish
- Project: TAWebsite.Web (target website)
- Destination (chỉ từ config): qua Deploy-TARemote.ps1
- Trạng thái: DEPLOYED 2026-12-14T03:48:22Z (server time 10:48:22 +07), health 200
- Source commit: c3d78ce70a92ab43eda9124faafb496e65cc5e48
- Artifact SHA256: 539fdb9918cbb7a9a6d4f177158f2cb16f69a00c2e302de37dd8b79a2150ffac (70 files)
- Package SHA256: 1E90F846508DF94195B2046F25EB05D887962F01B71285456C714BC6C48C504E
- Smoke test: trang thật có dải 3 bước, không còn #huong-dan, bấm Xem kết quả mở màn hình kết quả đúng số liệu.

## Git
- Branch: feature/website-tools
- Commit SHA: (báo trong hand-off)
- PR:
- Merge: theo standing authorization 2026-11-05
- Merge SHA:

## Rủi ro, quyết định và việc còn lại
- Rủi ro thấp: chỉ giao diện. Trợ lý AI thật chưa thử lại trên production (luồng show() đã thử bằng JS).
