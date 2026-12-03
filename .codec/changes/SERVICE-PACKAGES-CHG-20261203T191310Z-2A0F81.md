# Change SERVICE-PACKAGES-CHG-20261203T191310Z-2A0F81

- Feature ID: `SERVICE-PACKAGES`
- Change ID: `SERVICE-PACKAGES-CHG-20261203T191310Z-2A0F81`
- Tiêu đề: One-off 996: tạm đặt giá sản phẩm Gói Cơ bản 50.000 đ để thử mua (operator)
- Trạng thái: DONE (tạm thời, chờ operator báo đưa giá về)

## Yêu cầu và phạm vi
Operator 2026-12-04: "Chỉnh lại giá đó về 50k trước rồi tí cập nhật lại giúp tôi". Sản phẩm "Gói Cơ bản" của T.A (bán gói
HD-CO-BAN) tạm giá 50.000 đ để thử mua qua trang bán hàng/Zalo OA. Giá gói HD-CO-BAN (2.500.000 đ) không đổi.

## Migration (one-off, KHÔNG commit theo AGENTS.md)
- 996-temp-co-ban-product-50k (UPDATE 1 dòng dbo.CustomerProducts, chỉ khi đang 2.500.000), verify 997, rollback 998.
- Invoke-TAMigrations.ps1 -Plan 996:997:998: PRECHECK NOT_APPLIED; DRYRUN afterMigration=PASS afterRollback=NOT_APPLIED,
  trancount 0; REAL RUN VERIFY_STATUS=PASS ⇒ EXECUTED (2026-12-03 19:16:36Z).
- Kiểm tra trang bán hàng thật: Thành tiền 50.000 ₫.
- Đưa về giá gói: chạy rollback 998 (hoặc lưu gói HD-CO-BAN trong T.A Portal, giá sản phẩm theo giá gói).

## One-off 999 (revert)
Operator 2026-12-04 "Đưa giá về ngay": product "Gói Cơ bản" back to 2.500.000 đ. Plan 999:995:1000 (verify 995, rollback 1000). Precheck NOT_APPLIED; dry-run PASS/NOT_APPLIED, trancount 0; gates 1118/1118; real run 2026-12-03 23:14:08Z VERIFY_STATUS=PASS => EXECUTED. Live sale page shows 2.500.000 đ. Scripts 996/997/998/999/995/1000 run from the working tree and removed, not committed.
