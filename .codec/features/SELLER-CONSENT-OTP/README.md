# Feature: SELLER-CONSENT-OTP

- Feature ID: `SELLER-CONSENT-OTP`
- Tên: Nguoi ban xac nhan uy quyen va xu ly du lieu bang ma OTP Zalo
- Mục tiêu: người bán xác nhận các ủy quyền, thỏa thuận quan trọng bằng mã OTP Zalo (lưu thời điểm, phiên bản, nội dung); hóa đơn nháp không bị lập trễ.
- Phạm vi / ngoài phạm vi: TACustomerPortal.Web (/consents, chặn kết nối hóa đơn và ngân hàng), OrderInvoicer (tự ký sau hạn); ngoài phạm vi: trang hoadontudong.vn, màn hình quản trị xác nhận.
- Kiến trúc / bảng liên quan: dbo.CustomerConsents, dbo.PhoneOtpChallenges (Purpose SELLER_CONSENT), dbo.CustomerOrders.InvoiceBuyerCheck = AUTO (migration 112).
- Các phụ thuộc: ZALO-MINI-APP (PhoneVerification, mẫu ZNS OTP), INVOICE-DRAFT-CONFIRM.
- Trạng thái: ACTIVE

## Change history

| Change ID | Ngày UTC | Nội dung | Commit SHA | Migration | Publish | Merge |
|---|---|---|---|---|---|---|
| `SELLER-CONSENT-OTP-CHG-20261214T154532Z-4E7B41` | 2026-12-14 | Nguoi ban xac nhan uy quyen va xu ly du lieu bang ma OTP Zalo | — | NOT_EXECUTED | NOT_PUBLISHED | PENDING_APPROVAL |
