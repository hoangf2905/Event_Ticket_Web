# EventGO — Progress

Plan: [implementation plan](docs/superpowers/plans/2026-12-22-eventgo-implementation.md). Branch: `codex/eventgo-verification`. Base: `29a00cc`.

## Authorization and resume

User approved continuous execution of all feasible tasks, tests, fixes and local commits; no push/merge/PR/deploy. Missing business FRs and other members ownership remain gates. Resume from the table and evidence below, compare Git first; do not plan again.

Q01: dependency restore/build authorized. SQL tests may only create GUID-named test catalogs on confirmed local instance, never application/staging/production DB. Q09: roadmap verification branch created; new PR #45 is Admin order lookup owned by another member and must not be changed. Q02–Q08 remain unresolved business/ownership gates.

## Tasks

| Task | Status | Deliverable |
|---|---|---|
| TASK-001.01 | DONE | Build/start baseline hiện hữu |
| TASK-002.01 | DONE | Kiểm chứng schema/migration hiện hữu trên SQL Server test |
| TASK-003.01 | DONE | Kiểm chứng build/dev server frontend |
| TASK-004.01 | DONE | Chạy register/login regression hiện hữu |
| TASK-005.01 | DONE | Chạy profile allowlist/authorization regression |
| TASK-006.01 | DONE | Chạy password management regression và SQL race hiện hữu |
| TASK-007.01 | DONE | Chạy token lifecycle/SQL rotation regression |
| TASK-008.01 | DONE | Chạy ticket type API và SQL mutation regression |
| TASK-009.01 | PENDING | Chốt hold policy và chạy service baseline |
| TASK-009.02 | PENDING | Bổ sung reservation HTTP contract tests |
| TASK-010.01 | DONE | Chạy SQL procedure atomicity/rollback suite hiện hữu |
| TASK-011.01 | PENDING | Bổ sung SQL expiry/payment races |
| TASK-011.02 | PENDING | Bổ sung worker lifecycle test |
| TASK-012.01 | PENDING | Bổ sung create-order API failure/ownership tests |
| TASK-012.02 | PENDING | Bổ sung SQL duplicate create-order race |
| TASK-013.01 | BLOCKED (spec/ownership gate) | Chốt cancel-order state/API contract |
| TASK-013.02 | BLOCKED (spec/ownership gate) | Triển khai cancel-order theo contract đã chốt |
| TASK-014.01 | DONE | Chạy My Orders authorization/response regression |
| TASK-015.01 | BLOCKED (spec/ownership gate) | Chốt voucher schema/management contract |
| TASK-015.02 | BLOCKED (spec/ownership gate) | Triển khai voucher management sau gate |
| TASK-016.01 | BLOCKED (spec/ownership gate) | Chốt FR24 pricing/usage lifecycle |
| TASK-016.02 | BLOCKED (spec/ownership gate) | Triển khai server pricing + order integration |
| TASK-016.03 | BLOCKED (spec/ownership gate) | Triển khai atomic voucher usage và race tests |
| TASK-017.01 | BLOCKED (spec/ownership gate) | Chốt refund eligibility/request contract |
| TASK-017.02 | BLOCKED (spec/ownership gate) | Triển khai refund request sau gate |
| TASK-018.01 | BLOCKED (spec/ownership gate) | Chốt refund decision/settlement contract |
| TASK-018.02 | BLOCKED (spec/ownership gate) | Triển khai approve/reject và race tests sau gate |
| TASK-019.01 | BLOCKED (spec/ownership gate) | Chốt cancellation hook và quyền sở hữu |
| TASK-019.02 | BLOCKED (spec/ownership gate) | Triển khai cancellation cascade sau gate |
| TASK-020.01 | BLOCKED (spec/ownership gate) | Chốt sales metric/authorization contract |
| TASK-020.02 | BLOCKED (spec/ownership gate) | Triển khai sales statistics API sau gate |
| TASK-021.01 | BLOCKED (spec/ownership gate) | Chốt revenue formula/data-source contract |
| TASK-021.02 | BLOCKED (spec/ownership gate) | Triển khai revenue read model/API sau gate |
| TASK-022.01 | PENDING | Bổ sung purchase API flow có voucher |
| TASK-022.02 | PENDING | Bổ sung executable PaymentGate + SQL integration harness |
| TASK-023.01 | PENDING | Bổ sung SQL concurrency matrix và hậu kiểm inventory |
| TASK-024.01 | PENDING | Bổ sung SQL concurrent/repeated callback tests |
| TASK-024.02 | PENDING | Bổ sung HTTP gateway replay và metric regression |
| TASK-025.01 | BLOCKED (spec/ownership gate) | Chốt FR03 duration/counter policy |
| TASK-025.02 | BLOCKED (spec/ownership gate) | Bổ sung boundary/expiry lockout tests và sửa tối thiểu nếu RED |

## Evidence / decisions

- Setup: origin/main still 29a00cc; PR #45 open; Git identity configured, unchanged.
- `dotnet restore Backend/EventGO/EventGO.slnx` exit 0; 7 projects, 20 existing NuGet audit warnings (NU1902/NU1903), no dependency versions changed.
- `npm ci --no-audit --no-fund` exit 0; 513 packages, committed lockfile unchanged.
- Superpowers ledger: `.superpowers/sdd/2026-12-22-eventgo-implementation/progress.md`; workspace created via official script outside sandbox. TASK heading parser mismatch recorded; use preserved IDs and actual evidence.

## Next action

Continue feasible coverage tasks 009.02, 011.01/02, 012.01/02 and 024.01 using explicit fixture configuration; retain Q02–Q08 blockers for business policy and other members changes.

- TASK-001.01: DONE — solution build exit 0 (24 existing warnings); foundation.trx 21/21 PASS, API host/health/auth start verified.

- TASK-002.01: DONE — sql-baseline.trx 7/7 PASS, 0 SKIP on confirmed local SQL Express GUID test catalogs; migrations/procedures and refresh roundtrip.

- TASK-003.01: DONE — npm build exit 0 (existing >500kB chunk warning); npm test 33/33; owned Vite HTTP200/src/main.tsx, process stopped.

- TASK-004.01: DONE — baseline.trx AuthenticationApiTests all PASS; foundation.trx 21/21 including register/login.

- TASK-005.01: DONE — baseline.trx Me_and_profile_update_enforce_auth_and_allowlist PASS.

- TASK-006.01: DONE — baseline.trx AuthenticationApiTests/PasswordResetApiTests PASS; sql-baseline.trx SqlServerPasswordResetTests PASS (single-winner real SQL).

- TASK-007.01: DONE — baseline.trx TokenLifecycleTests PASS; sql-baseline.trx concurrent refresh + migration roundtrip PASS.

- TASK-008.01: DONE — baseline.trx TicketTypeApiTests PASS; sql-baseline.trx capacity/disable races PASS.

- TASK-010.01: DONE — sql-baseline.trx SqlServerReservationProcedureTests 3/3 PASS incl last-ticket/rollback/idempotent transitions.

- TASK-014.01: DONE — baseline.trx OrdersApiTests 2/2 PASS: auth/ownership/items/latest-payment/sort.

- Full existing non-SQL regression: 296/296 PASS, 0 SKIP; foundation isolated 21/21. Existing SQL baseline 7/7 PASS, 0 SKIP. No behavior changes were needed.
