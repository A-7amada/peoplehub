# Onboarding smoke runbook (NEW-09, AC1, AC4, AC5)
Fictional tenant only. No secrets here: passwords come from the vault or the platform console at the time, never from this file. Illustrative.
Status: the runbook is written and the script exists: `PEOPLEHUB_SMOKE_URL=https://<host> node scripts/onboarding-smoke.cjs` (Node 22, no packages). It prints PASS or FAIL with the step name and stops at the first failure; `PEOPLEHUB_SMOKE_BREAK=<step text>` forces a failure to prove the reporting. The script covers health, login, language, employee add form, leave request, approval, attendance, payroll preview, export and cleanup using the demo-seed accounts. It does NOT create a tenant or suspend one (steps 1, 10, 11 below stay manual: they need the platform staff login from the vault), and the employee step only proves the add form renders, it does not save a new employee. Live run 2026-12-04 on staging: 11 of 11 steps passed; forced failure at step 1 reported by name with exit code 1.

1. Platform console (/Platform/Login, staff login from the vault): create a tenant with a fictional name and short company code. Expect: tenant listed as Active, an HR admin login is shown once.
2. Sign in at /Account/Login with the company code and the HR admin login. Expect: dashboard loads, banner about fictional data visible.
3. Language: switch to Arabic and back. Expect: page direction flips and text changes, no raw keys.
4. Employee add: Employees > Add, fictional name, a branch, a job title, a basic salary. Expect: employee appears in the list with Active status.
5. Leave: sign in as that employee (or use the HR "on behalf" flow if enabled), request one day of annual leave. Expect: request is Pending with the first approver named.
6. Approval: sign in as the approver, approve. Expect: status Approved, balance reduced by one day, ledger line written.
7. Attendance: record a check-in and check-out for the employee. Expect: a day with worked hours in Attendance.
8. Payroll preview: Payroll > new run for the current month. Expect: one line for the employee, labelled illustrative.
9. Export: export the employees list. Expect: a file downloads and an audit row for the export exists.
10. Isolation check: sign in to another tenant and confirm none of the new data is visible there.
11. Cleanup: suspend the fictional tenant in the Platform console (deletion follows the retention policy and is not a hard delete). Expect: tenant shows Suspended and logins are refused.

If a step fails, record the step number, the page, the time and the message, and stop.
