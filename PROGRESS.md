# EventGO — Progress

Plan: [implementation plan](docs/superpowers/plans/2026-12-22-eventgo-implementation.md). Branch: `test/reservation-lifecycle`. Base: `29a00cc`.

## Authorization and resume

User approved continuous execution of all feasible tasks, tests, fixes and local commits. Latest instruction now also allows publishing/merging this verified tranche through normal GitHub checks; no production deploy. Missing business FRs and other members ownership remain gates. Resume from the table and evidence below, compare Git first; do not plan again.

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
| TASK-009.01 | BLOCKED | Chốt hold policy và chạy service baseline |
| TASK-009.02 | DONE | Bổ sung reservation HTTP contract tests |
| TASK-010.01 | DONE | Chạy SQL procedure atomicity/rollback suite hiện hữu |
| TASK-011.01 | DONE | Bổ sung SQL expiry/payment races |
| TASK-011.02 | DONE | Bổ sung worker lifecycle test |
| TASK-012.01 | DONE | Bổ sung create-order API failure/ownership tests |
| TASK-012.02 | DONE | Bổ sung SQL duplicate create-order race |
| TASK-013.01 | BLOCKED | Chốt cancel-order state/API contract |
| TASK-013.02 | BLOCKED | Triển khai cancel-order theo contract đã chốt |
| TASK-014.01 | DONE | Chạy My Orders authorization/response regression |
| TASK-015.01 | BLOCKED | Chốt voucher schema/management contract |
| TASK-015.02 | BLOCKED | Triển khai voucher management sau gate |
| TASK-016.01 | BLOCKED | Chốt FR24 pricing/usage lifecycle |
| TASK-016.02 | BLOCKED | Triển khai server pricing + order integration |
| TASK-016.03 | BLOCKED | Triển khai atomic voucher usage và race tests |
| TASK-017.01 | BLOCKED | Chốt refund eligibility/request contract |
| TASK-017.02 | BLOCKED | Triển khai refund request sau gate |
| TASK-018.01 | BLOCKED | Chốt refund decision/settlement contract |
| TASK-018.02 | BLOCKED | Triển khai approve/reject và race tests sau gate |
| TASK-019.01 | BLOCKED | Chốt cancellation hook và quyền sở hữu |
| TASK-019.02 | BLOCKED | Triển khai cancellation cascade sau gate |
| TASK-020.01 | BLOCKED | Chốt sales metric/authorization contract |
| TASK-020.02 | BLOCKED | Triển khai sales statistics API sau gate |
| TASK-021.01 | BLOCKED | Chốt revenue formula/data-source contract |
| TASK-021.02 | BLOCKED | Triển khai revenue read model/API sau gate |
| TASK-022.01 | BLOCKED | Bổ sung purchase API flow có voucher |
| TASK-022.02 | BLOCKED | Bổ sung executable PaymentGate + SQL integration harness |
| TASK-023.01 | DONE | Bổ sung SQL concurrency matrix và hậu kiểm inventory |
| TASK-024.01 | DONE | Bổ sung SQL concurrent/repeated callback tests |
| TASK-024.02 | BLOCKED | Bổ sung HTTP gateway replay và metric regression |
| TASK-025.01 | BLOCKED | Chốt FR03 duration/counter policy |
| TASK-025.02 | BLOCKED | Bổ sung boundary/expiry lockout tests và sửa tối thiểu nếu RED |

## Evidence / decisions

- Setup: origin/main still 29a00cc; PR #45 open; Git identity configured, unchanged.
- `dotnet restore Backend/EventGO/EventGO.slnx` exit 0; 7 projects, 20 existing NuGet audit warnings (NU1902/NU1903), no dependency versions changed.
- `npm ci --no-audit --no-fund` exit 0; 513 packages, committed lockfile unchanged.
- Superpowers ledger: `.superpowers/sdd/2026-12-22-eventgo-implementation/progress.md`; workspace created via official script outside sandbox. TASK heading parser mismatch recorded; use preserved IDs and actual evidence.

## Next action

No executable approved task remains without Q02–Q08 spec/ownership input. Resume the exact BLOCKED row when its named prerequisite is supplied; read the recorded verification/commits first and do not re-plan or reimplement DONE tasks. Keep the Superpowers workspace for the incomplete plan; current user also permits normal GitHub publishing/merge of the verified tranche.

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

- Ruling: Q02 blocks choosing product TTL/sweep defaults, not testing existing explicit configuration. TASK-009.02 and 011 coverage may use controlled fixture duration/clock; no production values change. Q03 still blocks adopting a lockout duration.
- Ruling: TASK-012 coverage depends on verified existing reservation/SQL interfaces, not new cancellation/refund policies. TASK-024.01 may verify callback ledger/ticket idempotency without 021; revenue metric verification stays blocked.

- TASK-009.02: DONE — http-coverage.trx: ReservationsApiTests 10/10 PASS; explicit fixture TTL only, product policy Q02 still blocked. Coverage passed against existing implementation before any production changes; no manufactured RED.

- TASK-012.01: DONE — http-coverage.trx: OrderCreationApiTests 5/5 PASS; foreign/expired/cancelled/snapshot/duplicate HTTP behavior. Coverage passed against existing implementation before any production changes; no manufactured RED.

- TASK-011.02: DONE — worker-order.trx: ReservationExpirationWorkerTests 4/4 PASS; actual worker tick/scopes/error/cancellation. Coverage passed against existing implementation before any production changes; no manufactured RED.

- TASK-012.02: DONE — worker-order.trx: SqlServerOrderCreationTests 1/1 PASS; exactly one order, no second stock reservation. Coverage passed against existing implementation before any production changes; no manufactured RED.

- Test-only shared fixture ReservationApiTestHost lives in ReservationsApiTests.cs and is reused by OrderCreationApiTests; no existing team-owned fixture file was edited. New SQL fixture lives in SqlServerReservationExpirationTests.cs, uses existing SQL GUID-catalog helper; no production hook changes.

- TASK-011.01: DONE — sql-coverage.trx: expiry/payment SQL boundary -1ms/0/+1ms and paid-never-release 4/4 PASS. Existing implementation passed before any product change.

- TASK-023.01: DONE — sql-coverage.trx: 3 many-user/last-ticket/excess-demand cases plus reserve-release SQL race 4/4 PASS; near-expiry covered by 011.01, existing multi-item rollback covered by 010.01. Existing implementation passed before any product change.

- TASK-024.01: DONE — sql-coverage.trx: sequential and simultaneous valid signed HTTP callbacks against real SQL 2/2 PASS; order/payment/issued tickets/inventory exactly once, revenue API remains blocked. Existing implementation passed before any product change.

- TASK-009.01: BLOCKED — Q02: product hold duration/sweep policy missing. No new business value or foreign-module implementation was guessed.

- TASK-013.01: BLOCKED — Q04: allowed cancellation states and in-flight/late callback ownership. No new business value or foreign-module implementation was guessed.

- TASK-013.02: BLOCKED — Q04 and TASK-013.01 contract not defined. No new business value or foreign-module implementation was guessed.

- TASK-015.01: BLOCKED — Q05: voucher scope/currency/code rules missing. No new business value or foreign-module implementation was guessed.

- TASK-015.02: BLOCKED — TASK-015.01 schema/API contract missing. No new business value or foreign-module implementation was guessed.

- TASK-016.01: BLOCKED — Q05: FR24 formula, rounding and usage lifecycle missing. No new business value or foreign-module implementation was guessed.

- TASK-016.02: BLOCKED — TASK-015.02/016.01 unresolved. No new business value or foreign-module implementation was guessed.

- TASK-016.03: BLOCKED — TASK-016.01 atomic usage state machine and ownership hooks unresolved. No new business value or foreign-module implementation was guessed.

- TASK-017.01: BLOCKED — Q06: FR36/FR41 eligibility/cutoff/partial-refund allocation missing. No new business value or foreign-module implementation was guessed.

- TASK-017.02: BLOCKED — TASK-017.01 request schema/status contract missing. No new business value or foreign-module implementation was guessed.

- TASK-018.01: BLOCKED — Q06: decision vs settlement and resource permissions missing. No new business value or foreign-module implementation was guessed.

- TASK-018.02: BLOCKED — TASK-018.01 transition contract/shared-file permissions missing. No new business value or foreign-module implementation was guessed.

- TASK-019.01: BLOCKED — Q07: FR21 conflict with current guard; Event/Ticket/Payment owner agreement and exact edit permission absent. No new business value or foreign-module implementation was guessed.

- TASK-019.02: BLOCKED — TASK-019.01 hook/transaction contract blocked. No new business value or foreign-module implementation was guessed.

- TASK-020.01: BLOCKED — Q08: FR62/FR63 sold metric/state matrix/resource permissions missing. No new business value or foreign-module implementation was guessed.

- TASK-020.02: BLOCKED — TASK-020.01 exact metric contract missing. No new business value or foreign-module implementation was guessed.

- TASK-021.01: BLOCKED — Q08: gross/net/date/currency/voucher/refund formula missing. No new business value or foreign-module implementation was guessed.

- TASK-021.02: BLOCKED — TASK-016/018/019 and 021.01 authoritative ledger contract missing. No new business value or foreign-module implementation was guessed.

- TASK-022.01: BLOCKED — Voucher business-flow integration waits for FR24 and TASK-016.02. No new business value or foreign-module implementation was guessed.

- TASK-022.02: BLOCKED — Full requested real-gateway + voucher purchase journey waits for 016 and gateway test contract. No new business value or foreign-module implementation was guessed.

- TASK-024.02: BLOCKED — Revenue metric and real executable gateway journey depend on 021 and 022.02. No new business value or foreign-module implementation was guessed.

- TASK-025.01: BLOCKED — Q03: FR03 duration/counter-reset/concurrent-failure rules missing; 15 minutes in code is not a supplied spec. No new business value or foreign-module implementation was guessed.

- TASK-025.02: BLOCKED — TASK-025.01 exact FR03 timeline not confirmed. No new business value or foreign-module implementation was guessed.

## Current completion

17/40 tasks DONE; 23/40 BLOCKED by recorded business/spec/ownership gates. All safely executable approved task work has been attempted. Feasible tranche verified and reviewed; whole plan remains incomplete because 23 tasks are blocked. 12 tickets DONE / 4 PARTIAL / 9 BLOCKED.

## Independent review

Fresh read-only Superpowers reviewer read all 7 new test files and the whole candidate. No Critical; 1 Important coverage issue: fixed-clock boundary tests did not make conversion and expiry contend at the SQL operation. Added `Conversion_and_expiry_contend_after_payment_passes_precheck_before_deadline`: actual SQL U row lock, payment observed beyond precheck, clock advanced, expiry observed at real SQL operation, both blocked until lock release, coherent state asserted for either winner. Targeted test PASS 1/1 and final full suite PASS 338/338, 0 SKIP. No production bug/fix claimed; this is the approved coverage-only exception to RED, not an artificial failure.

Deferred minor: deterministic real-SQL service multi-item failure → no claim/partial stock → replenish → same-key retry case. Current reserve/cancel race covers retry conditionally, existing service retry is SQLite; do not claim the missing case is covered. Stale Next action was a required resume-tracking correction and has been updated.

Review rulings: business-policy/foreign-owner tasks remain BLOCKED as specified; executable PaymentGate+voucher journey remains BLOCKED; expiry semantics for a pre-deadline request waiting on a lock are not chosen (atomicity test accepts either coherent winner); full-suite result must come from actual TRX and is not supplied by the reviewer. Costs if these rulings are wrong: missing product policy/integration could change expected outcomes, so no deployment/feature completion claim is made.

## Final verification

- `dotnet build Backend/EventGO/EventGO.slnx --no-restore --verbosity minimal`: exit 0, 0 errors, 20 existing NuGet warnings; log `final-build.log` in the Superpowers workspace.
- `dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-build --no-restore --logger trx --results-directory <workspace>/results`, with the process-local integrated-auth SQL test target: **338 passed / 338 total, 0 failed, 0 skipped**. Evidence `results/final-regression.trx`, full log `final-regression.log`.
- Original suite before new tests: 296 non-SQL tests plus 11 existing SQL tests; 31 new cases now included. No production implementation changed because existing behavior passed coverage.
- Frontend final `npm run build`: exit 0, existing chunk-size warning. Final `npm test`: **33/33 passed**, 0 failed/skip. Earlier owned Vite smoke HTTP200 and process cleanup passed.
- New SQL row-lock review test: **1/1 pass** (`review-race.trx`); no second reviewer pass was dispatched, per Superpowers one-fix-pass workflow.
- Markdown/task consistency check: 40 unique task rows; 17 checked task IDs match plan/Epic checklists; 23 exact blockers; all local links resolve and fences balanced. `git diff --check` clean.
- Remaining limitations: Q02–Q08, one deferred minor deterministic SQL multi-item service rollback/retry test, and existing NuGet/analyzer/chunk warnings. No claim of completed voucher/refund/revenue/lockout policy or actual executable gateway purchase journey.

## Local commits and resume checkpoint

- `32e0d3e` — `docs(plan): record approved execution and verified baseline`.
- `0d5fcb9` — `test(reservation): verify HTTP contracts and SQL lifecycle races` (7 new test files / 31 cases; no production behavior changes).
- Final documentation checkpoint records these hashes and remaining gates. Current branch was renamed to `test/reservation-lifecycle`; the latest user instruction permits publishing/merge after checks. Test/build artifacts and Superpowers workspace remain ignored and preserved for this incomplete plan.

Execution stopped because every remaining planned task has an explicit spec/business/ownership blocker, not because tests failed or quota ran out. The next session should consume Q02–Q08 answers as available, unlock corresponding rows and continue the same plan; do not redo the 17 DONE tasks.

## Latest Git authorization and blocker proposals

User now authorizes publishing verified work and merging if checks allow it. The earlier no-push/no-PR/no-merge instruction applied to the prior session only. Renamed local branch to test/reservation-lifecycle without rewriting the three completed checkpoint commits; future branch/commit/PR names have no agent identity prefix/suffix. PR #45 remains another member's work and is not included.

[Q02–Q08 decisions](docs/superpowers/tracking/BLOCKER-DECISIONS.md) now lists the missing information, recommended defaults, exact money/count formulas and ownership boundaries for every gate. Every recommendation is PROPOSED, not approved; all 23 blocked task rows stay blocked until the appropriate business/file permission response arrives. Pre-publish full Backend regression passed 338/338 (0 skip), Frontend helper tests passed 33/33; no completed feature beyond the tested tranche is claimed.
