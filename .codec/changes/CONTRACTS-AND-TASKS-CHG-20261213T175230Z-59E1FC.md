# Change CONTRACTS-AND-TASKS-CHG-20261213T175230Z-59E1FC

- Feature ID: `CONTRACTS-AND-TASKS`
- Change ID: `CONTRACTS-AND-TASKS-CHG-20261213T175230Z-59E1FC`
- Created UTC: 2026-12-13T17:52:30.098536+00:00
- Tiêu đề: Lich hen va ke hoach ngay trong Viec cua toi
- Trạng thái: DEPLOYED

## Yêu cầu và phạm vi
Operator 2026-12-14: lên kế hoạch việc hàng ngày - gặp ai, giờ nào, việc gì của khách hàng nào, hẹn ở đâu (địa chỉ + bản đồ),
nhắc lịch trước mấy ngày; chọn người theo dõi (xem / sửa / nhận thông báo), đẩy thông báo về app T.A Portal trên điện thoại.
Decisions (operator answers): extend the existing task (not a separate module); watcher rights in 2 levels (view, "được sửa")
plus a per-watcher "nhận thông báo" toggle; push through the existing web push of the installed T.A Portal app.

- Task form: section "Lịch hẹn" - giờ hẹn / đến (on "Hạn / ngày hẹn"), gặp ai + SĐT, địa điểm, link Google Maps (optional,
  else Google Maps search by address), nhắc lịch (sáng cùng ngày / trước 1-30 ngày), nhắc trước giờ hẹn (15 phút - 4 giờ);
  "Người theo dõi" picker with "Được sửa" and "Nhận thông báo".
- New page Công việc → Kế hoạch ngày (/Work/Plan): week strip, chosen day by hour (appointments) then the day's tasks,
  map link, tel link, role (phụ trách / cùng làm / theo dõi / giao); supervisors (TASKS.VIEW_ALL) can view another employee.
- Task card / details: time, contact, place, map link and embedded map, reminders, watchers.
- Watchers see the task (Visible), appear in "Việc tôi làm / theo dõi"; "được sửa" = may edit (not reassign without
  TASKS.ASSIGN); view-only watchers may comment but not change status / checklist / documents.
- Push: change notifications also go to watchers with Notify=1; reminders claimed once per (task, kind, day|time|lead) in
  dbo.WorkTaskReminders by WorkPushWorker every minute (DAYS from 07:00 VN of DueDate-RemindDays; MINUTES lead before time).

## File thay đổi (relative path, thao tác ADD/MODIFY/DELETE)
- ADD database/migrations/111-work-day-plan.sql, database/scripts/207-verify-work-day-plan.sql, database/scripts/208-rollback-work-day-plan.sql
- ADD src/TAPortal.Web/Services/WorkPlan.cs; Views/Work/Plan.cshtml, _PlanItem.cshtml, _WatcherPicker.cshtml
- MODIFY src/TAPortal.Web/Services/WorkTaskStore.cs, WorkTaskPolicy.cs, WorkPushWorker.cs; Controllers/WorkController.cs, PushController.cs;
  Models/WorkModels.cs; Views/Work/Edit.cshtml, Details.cshtml, Index.cshtml, Tasks.cshtml, _TaskCard.cshtml; Views/Shared/_Layout.cshtml;
  wwwroot/css/ta-admin.css; wwwroot/js/ta-work.js
- ADD tests/TACustomerPortal.Tests/SafeWorkDayPlanTests.cs; MODIFY SafeAdminWorkTests.cs

## Migration SQL
- Database: TAPortalSys
- Script: database/migrations/111-work-day-plan.sql (after 110)
- Verify: database/scripts/207-verify-work-day-plan.sql; Rollback: database/scripts/208-rollback-work-day-plan.sql
- Pre-check NOT_APPLIED; dry-run PASS (afterMigration=PASS, afterRollback=NOT_APPLIED, trancount0); gates PASS (1184 Safe tests)
- Execution: EXECUTED 2026-12-13T18:08:55Z (VERIFY_STATUS=PASS). Log .codec/reports/...-migrations-20261213T180807Z.log
- New app queries (Plan, List, Detail, ForUpdate, reminder claim SELECT, Activities) checked read-only on TAPortalSys: SQL_OK.

## Test và kết quả
- dotnet build TAPortal.sln -c Release: 0 errors. Safe tests: 1184 passed. codec unittest OK. git diff --check OK.

## Publish
- Project: TAPortal.Web, target portal
- Artifact SHA256: 55dde8c006a0fe509358940a917c796c244e9bfa5013f23b74e5fdd012595745; package 11F01D998D8F4CD8BF43B5D08324085E0E45F3FAB47E116BEE46065955808BC9
- Server: DEPLOYED 70dcaee at 2026-12-14 01:11:39 VN, health 200.

## Git
- Branch: feature/work-day-plan
- Commit SHA: 70dcaeeb70a78d9b9f5ab5fcbf668f8e95dc8239
- Merge: MERGED (fast-forward origin/main = 70dcaee)

## Rủi ro, quyết định và việc còn lại
- INCIDENT: a portal deploy of another session (0949d5e, feature/website-tools) ran at the same time (apply log
  20261214-011132) and failed with robocopy exit 11 while rolling back. The site is left mixed: TAPortal.Web.dll of 70dcaee,
  Shared/Integrations of 0949d5e, wwwroot/css/ta-admin.css still of 2026-12-10 (new styles of Kế hoạch ngày missing).
  That session has merged origin/main into feature/website-tools (8ba57855); it was asked to redeploy portal from that merge
  so one build carries both changes. RESOLVED: portal 8ba5785 (contains 70dcaee) DEPLOYED 01:15 VN by that session; server files consistent, new ta-admin.css served, /Work/Plan and the Lịch hẹn form checked in the browser.
- Deploy-TARemote / Apply-TARelease have no lock against two concurrent deploys of the same target: worth adding.
