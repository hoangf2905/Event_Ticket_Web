# EventGO Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kiểm chứng phần hiện hữu, bù coverage và hoàn thiện đúng 25 ticket được giao, sau khi kế hoạch/spec được duyệt.

**Architecture:** Giữ Domain/Application/Infrastructure/API và các contracts đang chạy. Business services tiếp tục ở Infrastructure, DTO/interfaces ở Application, persistence configurations riêng. Tích hợp Event/Payment/Ticket qua hook được chủ module chấp thuận, không tái triển khai module nhóm.

**Tech Stack:** net10.0, ASP.NET Core/Identity/EF Core 10.0.12, SQL Server, xUnit v3 3.2.2; React 19.2.6, Vite 8.0.13, TypeScript 5.9.3.

**Spec:** [Page được người dùng giao](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57), 25 tickets; existing [authentication API](../../../Backend/docs/api/authentication.md), [ticket types](../../../Backend/docs/api/ticket-types.md), [reservation idempotency](../../../Backend/docs/api/reservation-idempotency.md), [events](../../../Backend/docs/api/events.md), [organization authorization](../../../Backend/docs/api/organization-authorization.md). Đây là nguồn có sẵn, không sửa spec trong task. FR còn thiếu/xung đột phải qua gates trong [AUDIT](../tracking/AUDIT.md).

**Status:** APPROVED. User authorized continuous execution, tests and local commits. 17/40 tasks verified; 23 BLOCKED by missing policy/ownership gates. Final full Backend 338/338 (SQL included), frontend33/33; independent review Important coverage fix verified. Checkpoint in [PROGRESS.md](../../../PROGRESS.md).

## Global Constraints

- “Chưa sửa source code.” “Chưa cài package.” “Chưa chạy Migration.” “Chưa thay đổi Database.” “Chưa commit hoặc push.” Giới hạn của phiên planning trước; user đã cho phép execution/restore/test/local commit trong phiên tiếp theo. Không dùng approval để tự đặt policy còn thiếu.
- “Không tự ý mở rộng phạm vi hoặc làm thay công việc của thành viên khác.”
- “Không sử dụng database giả lập để kết luận tính đúng đắn của SQL Server Stored Procedure và concurrency.”
- “Không được đánh dấu hoàn thành nếu chưa có bằng chứng kiểm chứng thực tế.”
- “Never swallow errors or fall back to mock data to fake a working feature. Fail loudly.”
- Không production/staging DB; không real payment/refund. Không đọc/in secrets hay `.env` thật; không global config/tool install.
- Sau approval chỉ làm task đã duyệt; local commit dùng existing identity; shared branch, branch/worktree creation và foreign-owned edits vẫn phải có quyền rõ. Không push/PR/merge/deploy tự động.
- Threshold lockout **5** là yêu cầu rõ; duration **15 phút** chỉ đang tồn tại trong code, chưa chốt FR03. Hold TTL, refund và revenue policy chưa được phép tự đặt.
- Không thêm dependency/framework/abstraction nếu current stack xử lý được. Không sửa migration lịch sử; migration mới chỉ sau schema duyệt, tool sinh filename và ghi exact filename vào task trước review.

## Review Focus

1. Cùng Idempotency-Key nhưng khác payload/owner hoặc retry sau rollback: stock/claim không sai — TASK-009.02/010.01/023.01.
2. Callback/expiry/cancel sát boundary hoặc đang chờ lock: chỉ một terminal outcome theo spec — TASK-011.01/012.02/013.02/023.01/024.01.
3. Voucher last-use, free order, rounding, rollback và retry: server total không âm và usage đúng — TASK-016.02/016.03/022.01.
4. Partial refund/cancellation và nhiều payment attempts: revenue không double count, không đánh refunded khi mới cần hoàn — TASK-018.02/019.02/021.02/024.02.
5. Locked account đúng mật khẩu, sau expiry hoặc successful login: đúng FR03 và không nhầm 429 với lockout — TASK-025.02.

## Chọn cách thực hiện và phạm vi file

Ưu tiên verification-first trên implementation hiện hữu. Viết lại modules từ đầu tạo trùng code và đụng phần nhóm; vá feature ngay trước baseline che mất lỗi môi trường. Vì vậy dùng baseline → coverage → confirmed fixes/features → real integration. Native execution tuần tự được đề xuất do shared OrderService/DbContext/DI; không yêu cầu sub-agents hoặc tạo worktree trong planning.

File map, create/modify/test từng ticket nằm trong EPIC-01…05. Các file ở task gate là **candidate scope**; không tạo source cho đến khi policy/interface đã chốt. Các verification-only task chỉ cập nhật evidence. Nếu phải sửa test fixture chung thuộc owner khác để tích hợp, liệt kê exact path/change và xin quyền đúng phần trước.

## Quy tắc chạy và checkpoint

Backend commands từ repo root; frontend từ `Frontend/eventgo-web`. Chạy đúng test filter và kiểm tra matched > 0; 0 tests hoặc SQL skipped không hoàn thành task. `EVENTGO_TEST_SQLSERVER` phải được cấu hình riêng bằng cơ chế secrets hiện hữu, không in giá trị. Q01 phải cho phép tạo/migrate/drop catalog GUID test trước khi chạy SQL suites.

Với task verification: chạy existing commands; không cần viết test giả RED. Với task coverage code đã đúng: test-first có thể GREEN ngay, ghi rõ đây là coverage, không sửa implementation để tạo RED. Với feature/fix: test fail đúng AC → minimal implementation → same test pass → regression. Branching logic mới phải có test cho từng outcome. Root-cause debugging nếu fail; tạo BUG-xxx có owner trước sửa, không tiếp tục mở rộng scope.

Commit checkpoint sau mỗi deliverable xanh, có thể gộp task liên quan; stage từng path hiện tại, xem staged diff, kiểm tra không có secrets/artifacts/changes của người khác. `git diff --check`, review AC và update EPIC/AUDIT bằng command evidence rồi mới local commit khi đã có quyền. Không commit tests RED. Message gợi ý: `test(auth): verify account lifecycle`, `test(reservation): verify SQL expiry races`, `feat(order): cancel orders atomically`, `feat(voucher): validate pricing and usage`, `feat(refund): process approved refund decisions`, `feat(statistics): expose event metrics`, `test(payment): verify concurrent callback idempotency`.

## Task order

Thứ tự/parallelism/gates ở [ROADMAP](../tracking/ROADMAP.md). Trong tài liệu này task group theo ticket để tra cứu; không đánh số tài liệu là quyền bỏ qua dependencies.

## TICKET-001 — Backend Clean Architecture

Status DONE; dependencies: Q01/Q09. Checklist/file map: [EPIC-01](../tracking/EPIC-01.md). Related FR: —.

### TASK-001.01 — Build/start baseline hiện hữu

**Goal:** Build/start current solution.

**Files/components:** `Backend/EventGO/EventGO.Tests/HealthCheckApiTests.cs`; `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`. Các foundation files hiện hữu ở bảng AUDIT cũng là input, không phải yêu cầu sửa.

**Interfaces:** Không có source deliverable mới. Consumes solution/project references; produces command evidence, SDK/target và số tests đã chạy. Nếu compiler/test fail, ghi BUG với log không secrets, không tự thêm feature.

- [x] **Step 2 — Verify/test first:** Đọc slnx và csproj; xác nhận Q01/Q09. Sau quyền restore: dotnet restore từ committed project definitions; build solution --no-restore; chạy HealthCheckApiTests và AuthenticationApiTests để chứng minh API host tạo được. Không dùng cấu hình/SQL thật.
- [x] **Step 4 — Verify:** Build exit 0; matching tests > 0, failed=0; API WebApplicationFactory host khởi tạo. Host test không chứng minh SQL connectivity; phần đó là 002.

```powershell
dotnet restore Backend/EventGO/EventGO.slnx
dotnet build Backend/EventGO/EventGO.slnx --no-restore --verbosity minimal
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~HealthCheckApiTests|FullyQualifiedName~AuthenticationApiTests"
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-002 — Database & EF Core

Status DONE; dependencies: 001; Q01. Checklist/file map: [EPIC-01](../tracking/EPIC-01.md). Related FR: —.

### TASK-002.01 — Kiểm chứng schema/migration hiện hữu trên SQL Server test

**Goal:** Verify real SQL schema/migrations.

**Files/components:** `Backend/EventGO/EventGO.Tests/SqlServerReservationProcedureTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerTicketAndTokenTests.cs`. Các foundation files hiện hữu ở bảng AUDIT cũng là input, không phải yêu cầu sửa.

**Interfaces:** Consumes existing EventGoDbContext/configurations/migrations. Produces evidence current migrations deploy đúng. Không sửa migration lịch sử hoặc model snapshot để né lỗi.

- [x] **Step 2 — Verify/test first:** Sau Q01, dùng SqlServerProcedureTestDatabase.CreateAsync đã có (mỗi test catalog GUID). Xác nhận nơi chạy được dành riêng cho test; không in connection string; không dùng DB mặc định của app. Chạy schema/procedure, token roundtrip suites.
- [x] **Step 4 — Verify:** Tests matched > 0 và skipped=0; procedure existence, constraints, data preservation/roundtrip assertions pass. Thiếu EVENTGO_TEST_SQLSERVER là BLOCKED, không coi skip là pass.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~SqlServerReservationProcedureTests|FullyQualifiedName~SqlServerTicketAndTokenTests"
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-003 — Frontend Foundation

Status DONE; dependencies: 001; Q01. Checklist/file map: [EPIC-01](../tracking/EPIC-01.md). Related FR: —.

### TASK-003.01 — Kiểm chứng build/dev server frontend

**Goal:** Verify frontend foundation.

**Files/components:** `Frontend/eventgo-web/src/lib/*.test.ts`. Các foundation files hiện hữu ở bảng AUDIT cũng là input, không phải yêu cầu sửa.

**Interfaces:** Consumes package-lock.json/vite.config.ts/src/main.tsx. Produces build log, dev HTTP status, process cleanup evidence; không sửa UI/routing/auth store.

- [x] **Step 2 — Verify/test first:** Đọc lại package scripts; sau Q01 chạy npm ci từ committed lock, build, tests. Start Vite --host 127.0.0.1 trong process quản lý được; GET localhost:5173 trả HTML; dừng đúng process mình mở. Nếu port bận, báo, không kill process của người khác.
- [x] **Step 4 — Verify:** Build exit 0; helpers baseline không regress; dev response HTTP 200. Lệnh dev chạy dài: test HTTP ở terminal khác rồi stop process.

```powershell
npm ci
npm run build
npm test
npm run dev -- --host 127.0.0.1
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-004 — Register & Login API

Status DONE; dependencies: 001/002. Checklist/file map: [EPIC-01](../tracking/EPIC-01.md). Related FR: —.

### TASK-004.01 — Chạy register/login regression hiện hữu

**Goal:** Register/login regression.

**Files/components:** `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`.

**Interfaces:** Consumes POST /api/auth/register và /login; existing AuthService.RegisterAsync/LoginAsync. Produces evidence default Customer assignment/validation/neutral auth responses.

- [x] **Step 2 — Verify/test first:** Chạy tests Register_handles_success_duplicate_and_validation và Login_handles_success_wrong_unknown_inactive_and_locked trong AuthenticationApiTests; đọc assertions full role/invalid/inactive/locked, không chỉ HTTP 200.
- [x] **Step 4 — Verify:** Tests có matching cases và 0 fail; duplicate không tạo account thứ hai; wrong/unknown/inactive/locked 401. Không thêm register/login implementation mới.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~AuthenticationApiTests
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-005 — User Profile API

Status DONE; dependencies: 004. Checklist/file map: [EPIC-01](../tracking/EPIC-01.md). Related FR: —.

### TASK-005.01 — Chạy profile allowlist/authorization regression

**Goal:** Profile regression.

**Files/components:** `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`.

**Interfaces:** Consumes GET/PUT /api/auth/me, AuthService.UpdateProfileAsync. Produces allowlist evidence; avatar/preferences không thuộc assigned requirement.

- [x] **Step 2 — Verify/test first:** Chạy Me_and_profile_update_enforce_auth_and_allowlist. Kiểm tra assertions auth, response fields và database state sau request extra role/status fields.
- [x] **Step 4 — Verify:** Anonymous 401; fullName/phone cập nhật; protected fields/hash/stamp không bị leak/ghi từ client.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~Me_and_profile_update_enforce_auth_and_allowlist
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-006 — Password Management

Status DONE; dependencies: 004/005; Q01. Checklist/file map: [EPIC-01](../tracking/EPIC-01.md). Related FR: —.

### TASK-006.01 — Chạy password management regression và SQL race hiện hữu

**Goal:** Password regression.

**Files/components:** `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`; `Backend/EventGO/EventGO.Tests/PasswordResetApiTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerPasswordResetTests.cs`.

**Interfaces:** Consumes change/forgot/reset endpoints và PasswordResetService.ResetAsync. Produces regression evidence. Inline queue/fake email chỉ adapter trong test, không phải chứng minh delivery/worker thật.

- [x] **Step 2 — Verify/test first:** Chạy AuthenticationApiTests, PasswordResetApiTests, SqlServerPasswordResetTests. Xác minh weak/mismatch không consume token; expired/reused/superseded từ chối; reset revoke sessions và single winner SQL.
- [x] **Step 4 — Verify:** Tests pass và SQL skipped=0; không log raw token hoặc URL reset thật.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~PasswordReset|FullyQualifiedName~AuthenticationApiTests'
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-007 — Refresh Token

Status DONE; dependencies: 004/006. Checklist/file map: [EPIC-01](../tracking/EPIC-01.md). Related FR: —.

### TASK-007.01 — Chạy token lifecycle/SQL rotation regression

**Goal:** Refresh rotation regression.

**Files/components:** `Backend/EventGO/EventGO.Tests/TokenLifecycleTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerTicketAndTokenTests.cs`.

**Interfaces:** Consumes IRefreshTokenService.RefreshAsync; produces absolute-expiry, stamp/revocation, single-successor evidence.

- [x] **Step 2 — Verify/test first:** Chạy TokenLifecycleTests và Concurrent_refresh_has_exactly_one_successor_and_migration_roundtrip_preserves_existing_data. Không viết lại rotation đã có.
- [x] **Step 4 — Verify:** Reuse rejected, successor absolute expiry không tăng, logout/password/inactive/locked rejected, SQL race exactly one successor.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~TokenLifecycleTests|FullyQualifiedName~Concurrent_refresh'
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-008 — Ticket Type Management

Status DONE; dependencies: 002/004; authorization hiện hữu. Checklist/file map: [EPIC-02](../tracking/EPIC-02.md). Related FR: —.

### TASK-008.01 — Chạy ticket type API và SQL mutation regression

**Goal:** Ticket type regression.

**Files/components:** `Backend/EventGO/EventGO.Tests/TicketTypeApiTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerTicketAndTokenTests.cs`.

**Interfaces:** Consumes SaveTicketTypeRequest và TicketTypeService CreateAsync/UpdateAsync/SetStatusAsync. Produces permission/validation/race evidence.

- [x] **Step 2 — Verify/test first:** Chạy TicketTypeApiTests và SQL capacity-update/disable-vs-reserve tests. Đọc assertions inventory/snapshot/ownership, không sửa broader authorization.
- [x] **Step 4 — Verify:** Stock invariants và price history còn nguyên; tests > 0, SQL skipped=0.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~TicketTypeApiTests|FullyQualifiedName~Concurrent_capacity|FullyQualifiedName~Disabling_and_reserving'
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-009 — Ticket Reservation API

Status PARTIAL; dependencies: 008; Q02. Checklist/file map: [EPIC-02](../tracking/EPIC-02.md). Related FR: —.

### TASK-009.01 — Chốt hold policy và chạy service baseline

**Goal:** Hold policy + service baseline.

**Files/components:** `Backend/EventGO/EventGO.Tests/ReservationsApiTests.cs`.

**Interfaces:** Consumes IReservationService.CreateAsync(Guid userId, string? idempotencyKey, CreateReservationRequest request, CancellationToken ct), ReservationOptions. Produces verified baseline và exact policy values cho .02.

- [ ] **Step 2 — Verify/test first:** Ghi Q02 thành giá trị duration/sweep và source được duyệt trong task; nếu chưa có, dừng phần config. Chạy ReservationFlowTests hiện hữu để kiểm chứng snapshots/idempotency/rollback. Không lấy duration 5 hoặc 10 phút của fixture làm chính sách.
- [ ] **Step 4 — Verify:** Spec nguồn và config mapping rõ; existing regression pass. Chưa có Q02: chỉ ghi readiness, không đánh task xong.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~ReservationFlowTests|FullyQualifiedName~ReservationsApiTests'
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-009.02 — Bổ sung reservation HTTP contract tests

**Goal:** Reservation HTTP coverage.

**Files/components:** `Backend/EventGO/EventGO.Tests/ReservationsApiTests.cs`.

**Interfaces:** Consumes interfaces .01 và GET/DELETE /api/reservations/{id}. Produces HTTP tests; không mock ReservationService. Header thiếu/empty/>128 → 400; mismatched same key → 409; foreign owner → 404; closed hold không được release lần hai.

- [x] **Step 2 — Verify/test first:** Tạo ReservationsApiTests.cs dùng existing AuthApiFactory + TestReservationDatabaseOperations chỉ cho HTTP contract. Cases: Reservations_require_authentication, Foreign_owner_cannot_read_or_cancel, Invalid_key_and_payload_leave_stock_unchanged, Duplicate_request_returns_same_reservation, Expires_at_boundary_returns_expired. Dùng controlled clock hiện hữu; nếu cần override clock chỉ trong test host.
- [x] **Step 4 — Verify:** Assertions có response và DB counters; TTL equality: response.ExpiresAt == clock.UtcNow + approvedDuration. Tests có thể GREEN ngay vì bổ sung coverage; không cố làm RED bằng sửa logic đúng.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~ReservationsApiTests
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
Ví dụ assertions cho `Invalid_key_and_payload_leave_stock_unchanged` (fixture đã có stock):

```csharp
Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
Assert.Equal(before.ReservedQuantity, after.ReservedQuantity);
Assert.Equal(before.SoldQuantity, after.SoldQuantity);
Assert.Equal(0, reservationRowsForRequest);
```

**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-010 — Atomic Reservation Stored Procedure

Status DONE; dependencies: 002/009. Checklist/file map: [EPIC-02](../tracking/EPIC-02.md). Related FR: —.

### TASK-010.01 — Chạy SQL procedure atomicity/rollback suite hiện hữu

**Goal:** SQL procedure regression.

**Files/components:** `Backend/EventGO/EventGO.Tests/SqlServerReservationProcedureTests.cs`.

**Interfaces:** Consumes dbo.ReserveInventory/ExpireReservation/CancelReservation/ConvertReservation và current outer transaction. Produces real SQL atomicity evidence.

- [x] **Step 2 — Verify/test first:** Chạy existing procedures/last-ticket/multi-item rollback/duplicate-create suites. Kiểm tra assertions bằng context mới sau transaction kết thúc, không dựa tracked entities.
- [x] **Step 4 — Verify:** Exactly one last-ticket success; rollback first successful item khi second fail; idempotent transitions không mutate lần hai; skipped=0.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~SqlServerReservationProcedureTests
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-011 — Reservation Expiration Worker

Status PARTIAL; dependencies: 009/010; Q02; Payment contract. Checklist/file map: [EPIC-02](../tracking/EPIC-02.md). Related FR: —.

### TASK-011.01 — Bổ sung SQL expiry/payment races

**Goal:** SQL expiry/payment race coverage.

**Files/components:** `Backend/EventGO/EventGO.Tests/SqlServerReservationExpirationTests.cs`; `Backend/EventGO/EventGO.Tests/ReservationExpirationWorkerTests.cs`.

**Interfaces:** Consumes IReservationExpirationService.ExpireDueAsync(ct), IPaymentCompletionService.CompleteVerifiedPaymentAsync(paymentId, providerTransactionId, ct). Produces SQL regression; không sửa payment owner khi fail.

- [x] **Step 2 — Verify/test first:** Tạo SqlServerReservationExpirationTests.cs, reuse SqlServerProcedureTestDatabase. Seed hold/order/payment hợp lệ; context riêng cho ExpireDueAsync và CompleteVerifiedPaymentAsync; release start gate cùng lúc. Cases: Paid_conversion_is_never_released, Simultaneous_expiry_and_conversion_preserve_inventory, Repeated_expiry_releases_once. Test trước/đúng/sau ExpiresAt dựa Q02 và current late-payment error contract.
- [x] **Step 4 — Verify:** Final state chỉ 1 winner: converted→sold quantity q/reserved0/tickets q; expired→sold0/reserved0/no tickets. Không mất/nhả vé đã trả hợp lệ. Khác late-payment policy được ghi gate, không tự refund.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~SqlServerReservationExpirationTests
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
Ví dụ assertions của `Paid_conversion_is_never_released` sau conversion hợp lệ và sweep:

```csharp
Assert.Equal(ReservationStatus.Converted, reservation.Status);
Assert.Equal(0, inventory.ReservedQuantity);
Assert.Equal(quantity, inventory.SoldQuantity);
Assert.Equal(quantity, issuedTickets.Count);
Assert.Equal(0, expiredBySweep);
```

**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-011.02 — Bổ sung worker lifecycle test

**Goal:** Actual BackgroundService lifecycle.

**Files/components:** `Backend/EventGO/EventGO.Tests/SqlServerReservationExpirationTests.cs`; `Backend/EventGO/EventGO.Tests/ReservationExpirationWorkerTests.cs`.

**Interfaces:** Consumes BackgroundService.StartAsync/StopAsync và ExpireDueAsync; produces lifecycle/diagnostic tests. Spy chỉ chứng minh scheduling, SQL correctness thuộc .01.

- [x] **Step 2 — Verify/test first:** Tạo ReservationExpirationWorkerTests.cs start/stop chính ReservationExpirationWorker với IServiceScopeFactory test và spy expiration adapter (không mock inventory business logic). Interval test ngắn chỉ fixture; TaskCompletionSource/chờ có timeout để quan sát tick, không sleep dài. Cases: Positive_interval_invokes_expiration, Disabled_interval_does_not_sweep, Sweep_failure_is_logged_and_next_tick_runs, Stop_cancels_without_later_sweeps.
- [x] **Step 4 — Verify:** Observed ticks/scopes và Error log được assert; clean cancellation trong timeout; không gọi external email/bootstrap. Không thêm production timer abstraction nếu không cần.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~ReservationExpirationWorkerTests
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-012 — Create Order

Status DONE; dependencies: 009/010/011. Checklist/file map: [EPIC-03](../tracking/EPIC-03.md). Related FR: —.

### TASK-012.01 — Bổ sung create-order API failure/ownership tests

**Goal:** Create-order HTTP coverage.

**Files/components:** `Backend/EventGO/EventGO.Tests/OrderCreationApiTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerOrderCreationTests.cs`.

**Interfaces:** Consumes POST /api/orders/CreateOrderRequest, IOrderService.CreateAsync. Produces owner/expiry/snapshot/unique API assertions.

- [x] **Step 2 — Verify/test first:** Tạo OrderCreationApiTests.cs: Cannot_create_order_for_foreign_hold, Expired_or_closed_hold_creates_no_order, Duplicate_order_is_conflict, Client_total_cannot_override_snapshot. Seed q=2/unitPriceSnapshot=250000 chỉ fixture; gửi extra totalAmount=1 và assert server total=500000. Không mock OrderService.
- [x] **Step 4 — Verify:** Foreign hold 404; expired/closed conflict, no new rows; duplicate conflict, exactly 1 order; inventory không reserve lần nữa.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~OrderCreationApiTests
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
Ví dụ assertions của `Client_total_cannot_override_snapshot` với fixture 2 vé, snapshot 250000 và extra client totalAmount=1:

```csharp
Assert.Equal(HttpStatusCode.Created, response.StatusCode);
Assert.Equal(500000m, persistedOrder.TotalAmount);
Assert.Equal(2, persistedItems.Sum(x => x.Quantity));
Assert.Equal(reservedBeforeCreate, inventory.ReservedQuantity);
```

**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-012.02 — Bổ sung SQL duplicate create-order race

**Goal:** Concurrent order creation SQL.

**Files/components:** `Backend/EventGO/EventGO.Tests/OrderCreationApiTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerOrderCreationTests.cs`.

**Interfaces:** Consumes OrderService.CreateAsync và dbo reservation lock. Produces proof DB unique claim/transaction. Nếu lỗi event lifecycle/callback owner khác, tạo BUG và báo trước sửa.

- [x] **Step 2 — Verify/test first:** Tạo SqlServerOrderCreationTests.cs, reuse SQL fixture; 2 contexts/gate gọi CreateAsync cùng hold. Case Concurrent_create_for_same_hold_creates_one_order; verify unique index + quantity + persisted order-items. Chạy snapshot service regression cùng suite.
- [x] **Step 4 — Verify:** 1 success, 1 AlreadyCreated hoặc conflict đã contract hóa; Orders count=1, item sums chính xác, stock giữ nguyên, không unhandled exception bị bỏ qua.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~SqlServerOrderCreationTests|FullyQualifiedName~ReservationFlowTests"
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
Ví dụ assertions của `Concurrent_create_for_same_hold_creates_one_order`:

```csharp
Assert.Single(results, x => x.Error == OrderError.None);
Assert.Equal(1, persistedOrders.Count);
Assert.Equal(reservedBeforeCreate, inventory.ReservedQuantity);
Assert.Equal(soldBeforeCreate, inventory.SoldQuantity);
```

**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-013 — Cancel Order

Status BLOCKED; dependencies: 012; Q04; Payment owner. Checklist/file map: [EPIC-03](../tracking/EPIC-03.md). Related FR: —.

### TASK-013.01 — Chốt cancel-order state/API contract

**Goal:** Cancel-order contract gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-03.md`.

**Interfaces:** Output là contract task được duyệt; chưa tạo method/state mới. Nếu đụng PaymentService.cs/PaymentCompletionService.cs, cần session approval đúng file. Không sửa specs để tự chọn chính sách.

- [ ] **Step 2 — Resolve contract:** Dừng implementation tới khi Q04 xác định allowed states, response codes, retry idempotency, expire/cancel ordering và payment đang mở. Đề xuất route POST /api/orders/{orderId}/cancel để duyệt, không coi đã chấp thuận. Ghi exact request/response/result enum/method signature vào task, resource-owner rules và 2 race outcomes được cho phép.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Đã có bảng trạng thái, test examples, endpoint/signature và quyền phạm vi rõ; còn unknown → BLOCKED.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-013.02 — Triển khai cancel-order theo contract đã chốt

**Goal:** Cancel-order implementation after gate.

**Files/components:** `Backend/EventGO/EventGO.Tests/OrderCancellationApiTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerOrderCancellationTests.cs`; `Backend/EventGO/EventGO.Application/Orders/OrderContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Orders/OrderService.cs`; `Backend/EventGO/EventGO.API/Controllers/OrdersController.cs`.

**Interfaces:** Map files ở EPIC-03. Không sửa historic CancelReservation procedure; nếu cần thay SQL, tạo migration mới sau approval, ghi filename do tool sinh vào task trước review. Không tự đồng bộ order expiry ngoài scope.

- [ ] **Step 2 — Verify/test first:** BLOCKED bởi .01. Viết OrderCancellationApiTests và SqlServerOrderCancellationTests trước: foreign owner, allowed state, terminal state, retry, simultaneous payment/cancel, atomic rollback. Sau RED hợp lệ mới thêm method đúng signature .01 vào OrderContracts/OrderService/OrdersController; transaction đồng bộ order + reservation release theo lock order đã chốt.
- [ ] **Step 4 — Verify:** GREEN + DB assertions release đúng 1 lần; paid/callback outcomes đúng .01. Sau đó order/reservation/payment integration regression; lỗi module khác không tự sửa.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~OrderCancellationApiTests|FullyQualifiedName~SqlServerOrderCancellationTests"
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-014 — My Orders API

Status DONE; dependencies: 012/004. Checklist/file map: [EPIC-03](../tracking/EPIC-03.md). Related FR: —.

### TASK-014.01 — Chạy My Orders authorization/response regression

**Goal:** My-orders regression.

**Files/components:** `Backend/EventGO/EventGO.Tests/OrdersApiTests.cs`.

**Interfaces:** Consumes GetMineAsync(Guid userId, ct), GetByIdAsync(Guid userId, Guid orderId, ct). Produces current DTO/client integration evidence; không thêm Admin global search.

- [x] **Step 2 — Verify/test first:** Chạy OrdersApiTests hiện hữu; kiểm tra own list/detail, latest payment, status strings, sort và 404 missing/foreign.
- [x] **Step 4 — Verify:** Existing tests pass; list không chứa order của Bob trong Alice response; latest payment được chọn đúng.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~OrdersApiTests
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-015 — Voucher Management

Status BLOCKED; dependencies: 012; Q05; organization authorization. Checklist/file map: [EPIC-03](../tracking/EPIC-03.md). Related FR: FR24 liên quan 016.

### TASK-015.01 — Chốt voucher schema/management contract

**Goal:** Voucher management contract gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-03.md`.

**Interfaces:** Output là management contract đã duyệt, bao gồm auth qua existing IOrganizationAuthorizer. Source paths ở EPIC-03 là đề xuất, không phải schema đã chốt.

- [ ] **Step 2 — Resolve contract:** Q05: xác nhận scope event/organization, code uniqueness/normalization, percent/fixed precision/range/currency, time boundary và usage limit. Ghi authoritative spec + exact DTO, schema/indexes, endpoint/signatures và examples vào task. Không tự thêm stacking/per-user/minimum rules nếu FR không yêu cầu.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Unknown fields/constraints không còn; có migration plan/data migration impact và test examples được chốt.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-015.02 — Triển khai voucher management sau gate

**Goal:** Voucher management after gate.

**Files/components:** `Backend/EventGO/EventGO.Domain/Entities/Voucher.cs`; `Backend/EventGO/EventGO.Application/Vouchers/VoucherContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Vouchers/VoucherService.cs`; `Backend/EventGO/EventGO.Infrastructure/Persistence/Configurations/VoucherConfiguration.cs`; `Backend/EventGO/EventGO.API/Controllers/VouchersController.cs`; `Backend/EventGO/EventGO.Tests/VoucherManagementApiTests.cs`; `Backend/EventGO/EventGO.Infrastructure/Persistence/EventGoDbContext.cs`; `Backend/EventGO/EventGO.Infrastructure/DependencyInjection.cs`.

**Interfaces:** Files dự kiến ở EPIC-03. Chỉ signature/schema xuất ra từ .01 được dùng; không có default chính sách ngầm. Không sửa organization authorization implementation.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01. TDD VoucherManagementApiTests: percent/fixed valid, invalid range/time/limit, duplicate normalized code đúng scope, staff/cross-org/inactive organization. Implement đúng approved Voucher model/config/service/controller, wire DI/DbSet; sinh migration mới và review generated SQL.
- [ ] **Step 4 — Verify:** RED trước implementation, GREEN sau; real SQL migration/unique constraints verified; FE không update usage counter/owner.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~VoucherManagementApiTests
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-016 — Voucher Validation & Pricing

Status BLOCKED; dependencies: 015/012/013; Q05. Checklist/file map: [EPIC-03](../tracking/EPIC-03.md). Related FR: FR24.

### TASK-016.01 — Chốt FR24 pricing/usage lifecycle

**Goal:** FR24 pricing and usage gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-03.md`.

**Interfaces:** Output: exact pricing API/service signatures, persisted snapshots/usage schema, transaction boundary + lock order, và các hook cần Payment/Worker owner duyệt. Không suy ra thời điểm consume từ tên enum.

- [ ] **Step 2 — Resolve contract:** Q05 cần FR24 đầy đủ. Chốt subtotal source=reservation snapshot hiện hữu; policy về rounding/cap/currency/eligibility, usage reservation/consume/release events, cancellation/expiry retry, free order. Ghi expected calculation examples có exact decimal values từ spec và error contract.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Đã chốt formula, examples, usage state machine, rollback/retry và integration ownership; nếu chưa rõ, .02/.03 vẫn BLOCKED.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-016.02 — Triển khai server pricing + order integration

**Goal:** Server pricing after gate.

**Files/components:** `Backend/EventGO/EventGO.Application/Vouchers/VoucherPricingContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Vouchers/VoucherPricingService.cs`; `Backend/EventGO/EventGO.Tests/VoucherPricingTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerVoucherUsageTests.cs`; `Backend/EventGO/EventGO.Application/Orders/OrderContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Orders/OrderService.cs`.

**Interfaces:** Map files EPIC-03; dùng chính signatures .01. Contract additive nếu nhóm duyệt; không sửa Checkout UI. Không thêm điều kiện voucher ngoài FR24.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01 và 015.02. Viết VoucherPricingTests + HTTP price-tampering case theo calculation examples .01; implement VoucherPricingService và order request integration, lưu approved pricing snapshot. Assert TotalAmount == serverComputedTotal và >=0; không bind client price/discount.
- [ ] **Step 4 — Verify:** Examples exact decimal pass, invalid/expired/scope/exhausted rejected; snapshot giữ nguyên khi voucher definition sau đó đổi.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~VoucherPricingTests
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-016.03 — Triển khai atomic voucher usage và race tests

**Goal:** Atomic voucher usage after gate.

**Files/components:** `Backend/EventGO/EventGO.Application/Vouchers/VoucherPricingContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Vouchers/VoucherPricingService.cs`; `Backend/EventGO/EventGO.Tests/VoucherPricingTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerVoucherUsageTests.cs`; `Backend/EventGO/EventGO.Application/Orders/OrderContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Orders/OrderService.cs`.

**Interfaces:** Nếu cần entity usage riêng hoặc schema thay đổi, .01 phải có exact file/model trước execution. Payment/Worker paths chỉ sửa sau permission. Business math không mock.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01/.02 và quyền hook. Tạo SqlServerVoucherUsageTests, last-use q=1 với nhiều contexts; rollback failure, repeat same order, cancel/expire/payment ordering theo state machine được duyệt. Implement atomic claim/unique binding trong cùng transaction có hiệu lực của order theo .01; không read-check-increment rời transaction.
- [ ] **Step 4 — Verify:** Usage không vượt limit; rollback không làm mất lượt; retry không double consume; counters và order total đồng nhất sau race; SQL skipped=0.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~SqlServerVoucherUsageTests
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-017 — Refund Request

Status BLOCKED; dependencies: 012/014/016; Q06. Checklist/file map: [EPIC-04](../tracking/EPIC-04.md). Related FR: FR41, FR36.

### TASK-017.01 — Chốt refund eligibility/request contract

**Goal:** Refund request contract gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-04.md`.

**Interfaces:** Output refund request contract được duyệt; chưa tự thêm RefundRequest statuses vào shared enums. Nếu cần Ticket/Payment schema, list đúng file và xin scope trước.

- [ ] **Step 2 — Resolve contract:** Q06/FR36/FR41: chốt eligibility/cutoff/timezone/used tickets, partial-vs-full, owner, duplicate policy, discount allocation và yêu cầu giữ/restock inventory. Ghi exact model/status/DTO/endpoints + calculation examples vào task.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Eligibility matrix và 1 duplicate concurrency example rõ; không đặt một số ngày cutoff mặc định.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-017.02 — Triển khai refund request sau gate

**Goal:** Refund request after gate.

**Files/components:** `Backend/EventGO/EventGO.Domain/Entities/RefundRequest.cs`; `Backend/EventGO/EventGO.Application/Refunds/RefundContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Refunds/RefundRequestService.cs`; `Backend/EventGO/EventGO.Infrastructure/Persistence/Configurations/RefundRequestConfiguration.cs`; `Backend/EventGO/EventGO.API/Controllers/RefundsController.cs`; `Backend/EventGO/EventGO.Tests/RefundRequestApiTests.cs`; `Backend/EventGO/EventGO.Infrastructure/Persistence/EventGoDbContext.cs`; `Backend/EventGO/EventGO.Infrastructure/DependencyInjection.cs`.

**Interfaces:** Files EPIC-04. Không trả tiền hoặc đánh Payment.Refunded chỉ vì tạo request. Signature/money allocation phải xuất từ .01.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01. TDD RefundRequestApiTests: owner/foreign, valid/used/cancelled, cutoff before/at/after, duplicate request và DB uniqueness race. Implement RefundRequest/config/contracts/service/controller/DI đúng approved schema; migration mới, không sửa lịch sử.
- [ ] **Step 4 — Verify:** 1 eligible request được persist; invalid tạo0 row; duplicate không tạo2 active requests; SQL unique/race verified khi spec dùng constraint.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~RefundRequestApiTests
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-018 — Refund Approval

Status BLOCKED; dependencies: 017; Q06; Ticket/Payment owners. Checklist/file map: [EPIC-04](../tracking/EPIC-04.md). Related FR: FR41, FR36.

### TASK-018.01 — Chốt refund decision/settlement contract

**Goal:** Refund decision contract gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-04.md`.

**Interfaces:** Output state transition/permission matrix + monetary ledger source cho 021; không tự gọi cổng refund thực.

- [ ] **Step 2 — Resolve contract:** Sau 017 và Q06, xác nhận BTC/Admin roles trong resource scope; transition approve/reject/settle, partial amounts và inventory. Chốt decision API/result/signature, hooks Ticket/Order/Payment và ai sở hữu từng file; không đồng nhất approve với tiền đã chuyển.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Có exact atomic update set, replay semantics, approval-vs-settlement policy và granted scope.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-018.02 — Triển khai approve/reject và race tests sau gate

**Goal:** Refund approval after gate.

**Files/components:** `Backend/EventGO/EventGO.Infrastructure/Refunds/RefundApprovalService.cs`; `Backend/EventGO/EventGO.Tests/RefundApprovalApiTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerRefundApprovalTests.cs`; `Backend/EventGO/EventGO.Application/Refunds/RefundContracts.cs`; `Backend/EventGO/EventGO.API/Controllers/RefundsController.cs`; `Backend/EventGO/EventGO.Infrastructure/DependencyInjection.cs`.

**Interfaces:** Files EPIC-04; shared entity/status/config modifications phải được task .01 liệt kê và session cho phép trước. Không thêm fake success refund gateway.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01. TDD RefundApprovalApiTests và SqlServerRefundApprovalTests: manager/admin/cross-org denied, reject, repeat, simultaneous approve/reject, partial/full theo .01, rollback. Implement RefundApprovalService và routes đúng contract; cập nhật Ticket/Order chỉ ở hook được duyệt.
- [ ] **Step 4 — Verify:** Exactly one decision; no repeated refund amount; order/tickets/ledger trạng thái nhất quán theo Q06; counters không tự restock ngoài policy.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~RefundApprovalApiTests|FullyQualifiedName~SqlServerRefundApprovalTests"
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-019 — Event Cancellation Handling

Status BLOCKED; dependencies: 017/018; Q07; Event/Ticket/Payment owners. Checklist/file map: [EPIC-04](../tracking/EPIC-04.md). Related FR: FR21.

### TASK-019.01 — Chốt cancellation hook và quyền sở hữu

**Goal:** Cancellation integration gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-04.md`.

**Interfaces:** Output exact cancellation hook signature + state/retry/atomicity contract và quyền chỉnh shared files. Nếu chưa được sửa guard, không có đường tích hợp hợp lệ; giữ BLOCKED.

- [ ] **Step 2 — Resolve contract:** Đối chiếu FR21 với EventService.CancelAsync sold/reserved guard và events.md. Cần Q07 xác nhận hủy có sales, hook sync/async, transaction/retry, active holds, paid/used tickets, late callback. Liệt kê EventService.cs, EventContracts.cs, EventLifecycleApiTests.cs và Ticket/Payment files thực sự cần sửa để xin permission từng phần.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Chủ Event/Ticket/Payment đồng ý contract; user cho phép đúng thay đổi file trong session; FR21 không xung đột.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-019.02 — Triển khai cancellation cascade sau gate

**Goal:** Cancellation cascade after gate.

**Files/components:** `Backend/EventGO/EventGO.Application/Events/EventCancellationContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Refunds/EventCancellationHandler.cs`; `Backend/EventGO/EventGO.Tests/EventCancellationRefundTests.cs`.

**Interfaces:** Source mới EPIC-04; EventService.cs và shared tests chỉ sửa theo list được chấp thuận .01. Không ngầm dùng OrderStatus.Refunded thay marker refund-needed.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01 và refund nền. TDD EventCancellationRefundTests với active holds, paid/used tickets và pending payments theo FR21; retry/rollback/cancel-vs-book/pay. Implement EventCancellationHandler và hook đúng .01, marks refund-needed và invalidates tickets; không tái triển khai lifecycle.
- [ ] **Step 4 — Verify:** Không còn vé hợp lệ trái FR21; marks refund-needed đúng scope; replay không double mark/refund/release; SQL race + lifecycle regression pass.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~EventCancellationRefundTests|FullyQualifiedName~EventLifecycleApiTests"
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-020 — Ticket Sales Statistics API

Status BLOCKED; dependencies: 008/012; Q08; refund/cancel metric contract. Checklist/file map: [EPIC-04](../tracking/EPIC-04.md). Related FR: FR62, FR63.

### TASK-020.01 — Chốt sales metric/authorization contract

**Goal:** Sales statistics contract gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-04.md`.

**Interfaces:** Output exact DTO/route/signature và status matrix expected counts. Không tự chọn admin access hoặc cộng refunded khi chưa FR.

- [ ] **Step 2 — Resolve contract:** Q08/FR62/FR63: chốt sold definition cho Valid/Used/Cancelled/Refunded, event scope, permission, zero sales và date/time filters nếu có. Đối chiếu Ticket rows, OrderItems.Quantity và SoldQuantity để chọn authoritative source.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Metric matrix + permission + response contract đủ cho Dashboard owner tích hợp; không sửa dashboard UI.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-020.02 — Triển khai sales statistics API sau gate

**Goal:** Sales statistics after gate.

**Files/components:** `Backend/EventGO/EventGO.Application/Statistics/EventStatisticsContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Statistics/EventStatisticsService.cs`; `Backend/EventGO/EventGO.API/Controllers/EventStatisticsController.cs`; `Backend/EventGO/EventGO.Tests/TicketSalesStatisticsApiTests.cs`; `Backend/EventGO/EventGO.Infrastructure/DependencyInjection.cs`.

**Interfaces:** Files EPIC-04. Consumes approved metric/permission .01 và existing IOrganizationAuthorizer; produces versioned/additive API contract gửi trong docs, không gửi message người khác.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01. TDD TicketSalesStatisticsApiTests với tổ chức A/B, event zero-sales và mixed statuses theo matrix. Implement EventStatisticsContracts/Service/Controller + DI. SQL aggregates/read-only, không mutate stock.
- [ ] **Step 4 — Verify:** Assert exact seeded expected counts; 401/403/404 đúng contract; SQL provider translation verified.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~TicketSalesStatisticsApiTests
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-021 — Revenue Statistics API

Status BLOCKED; dependencies: 016/018/019/020; Q08; Payment contract. Checklist/file map: [EPIC-04](../tracking/EPIC-04.md). Related FR: FR62, FR63.

### TASK-021.01 — Chốt revenue formula/data-source contract

**Goal:** Revenue contract gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-04.md`.

**Interfaces:** Output exact decimal formula/examples + joins/cardinality và authorization; không mặc định một succeeded payment = một order revenue nếu policy không nói vậy.

- [ ] **Step 2 — Resolve contract:** Q08: chốt gross/net, date basis/timezone, currencies, voucher snapshots, paid/failed/pending/late/refund-needed/settled partial refunds; một ví dụ có nhiều payment attempts trên 1 order. Chốt data source chỉ từ approved ledger và response/signature.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Có reconciliation example cùng 016/018/019 và expected revenue sau callback replay; không còn phép tính dựa vào guessed policy.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-021.02 — Triển khai revenue read model/API sau gate

**Goal:** Revenue API after gate.

**Files/components:** `Backend/EventGO/EventGO.Tests/RevenueStatisticsApiTests.cs`; `Backend/EventGO/EventGO.Application/Statistics/EventStatisticsContracts.cs`; `Backend/EventGO/EventGO.Infrastructure/Statistics/EventStatisticsService.cs`; `Backend/EventGO/EventGO.API/Controllers/EventStatisticsController.cs`.

**Interfaces:** Map EPIC-04. Query read model không cộng duplicate Payment rows; không đổi payment recording implementation thuộc owner khác.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01 và upstream data model. TDD RevenueStatisticsApiTests: multiple attempts one order, voucher, refunds, cancellation, zero sales, currencies/boundary và foreign event. Thêm method/route đúng .01 vào shared statistics files.
- [ ] **Step 4 — Verify:** Exact monetary examples pass SQL; revenue không đổi khi callback replay; auth/status/date/currency đúng .01; frontend contract documented.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~RevenueStatisticsApiTests
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-022 — End-to-End Purchase Flow Testing

Status PARTIAL; dependencies: 004/008/009/012/016; Payment/Ticket contracts; Q01/Q05. Checklist/file map: [EPIC-05](../tracking/EPIC-05.md). Related FR: —.

### TASK-022.01 — Bổ sung purchase API flow có voucher

**Goal:** Purchase API journey with voucher.

**Files/components:** `Backend/EventGO/EventGO.Tests/PurchaseFlowApiTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerPurchaseFlowTests.cs`.

**Interfaces:** Consumes approved public contracts của 004/008/009/012/016 và payment/ticket endpoints hiện có. Không mock pricing/reservation/order logic.

- [ ] **Step 2 — Verify/test first:** Sau FR24 implemented, tạo PurchaseFlowApiTests dùng real business services/HTTP, controlled gateway adapter hiện hữu. Đi register/login → GET events/detail/type → reserve with key → create/apply voucher theo approved API → create payment/callback → mine tickets. Giữ rõ test-double boundaries.
- [ ] **Step 4 — Verify:** Assert server totals/discount usage, issued quantity, order/payment/reservation statuses và counters trực tiếp DB; negative invalid voucher/expired hold flow không issue ticket.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~PurchaseFlowApiTests
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-022.02 — Bổ sung executable PaymentGate + SQL integration harness

**Goal:** Real PaymentGate + SQL journey.

**Files/components:** `Backend/EventGO/EventGO.Tests/PurchaseFlowApiTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerPurchaseFlowTests.cs`.

**Interfaces:** Test scaffolding có thể bổ sung helper file exact path EventGO.Tests/PurchaseFlowTestHost.cs trong task trước execution review; không sửa PaymentGate production code để giả hoàn tất. Nếu PaymentGate chưa có sandbox trigger hợp lệ, giữ BLOCKED và phối hợp owner.

- [ ] **Step 2 — Verify/test first:** Sau Q01 và owner test contract, tạo SqlServerPurchaseFlowTests với API test host dùng isolated SQL catalog và executable EventGO.PaymentGate host (chỉ loopback). Dùng test-generated keys/fixtures, external bank/VietQR network chỉ khi test mode contract cho phép; không gửi giao dịch thật. Chạy actual HttpPaymentGatewayClient, không FakePaymentGatewayClient/TestReservationDatabaseOperations.
- [ ] **Step 4 — Verify:** Full journey pass qua HTTP executable gateway và dbo procedures, final DB assertions, no skipped tests; terminate only owned test hosts. Đây là business E2E qua API; browser UI automation chỉ thêm khi được giao, không tự cài framework.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~SqlServerPurchaseFlowTests
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-023 — Concurrency & Overselling Testing

Status DONE; dependencies: 009/010/011/012/013; Q01/Q02/Q04. Checklist/file map: [EPIC-05](../tracking/EPIC-05.md). Related FR: —.

### TASK-023.01 — Bổ sung SQL concurrency matrix và hậu kiểm inventory

**Goal:** SQL concurrency matrix.

**Files/components:** `Backend/EventGO/EventGO.Tests/SqlServerReservationConcurrencyTests.cs`.

**Interfaces:** Consumes current SQL procedures/services và Q02/Q04 outcomes. Candidate race reservation/event-cancel ghi trong events.md: chỉ tái hiện sau Q07/owner test contract, lỗi xác nhận ghi BUG owner.

- [x] **Step 2 — Verify/test first:** Tạo SqlServerReservationConcurrencyTests; barrier và contexts độc lập, bounded timeout, stable seeds, assert sau các task kết thúc. Cases Many_users_for_limited_stock, Two_users_for_last_ticket, Excess_demand_rolls_back, Reserve_and_release_race, Payment_at_expiry_boundary. Reuse 010/011/012/013 fixtures, không nhân đôi tests đã có.
- [x] **Step 4 — Verify:** Every final row: reserved>=0, sold>=0, reserved+sold<=total; sum successful quantities matches stock; no partial claims/duplicate orders. Tại expiry outcomes theo spec; không assert SQLite như SQL proof.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~SqlServerReservationConcurrencyTests|FullyQualifiedName~SqlServerReservationProcedureTests|FullyQualifiedName~SqlServerTicketAndTokenTests"
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
Assertions hậu kiểm chung cho mọi inventory row sau matrix (ngoài outcome cụ thể từng case):

```csharp
Assert.All(inventories, x =>
{
    Assert.True(x.ReservedQuantity >= 0);
    Assert.True(x.SoldQuantity >= 0);
    Assert.True((long)x.ReservedQuantity + x.SoldQuantity <= x.TotalQuantity);
});
```

**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-024 — Payment Callback Idempotency Testing

Status PARTIAL; dependencies: 012; Payment/Ticket owners; 021 cho metric. Checklist/file map: [EPIC-05](../tracking/EPIC-05.md). Related FR: —.

### TASK-024.01 — Bổ sung SQL concurrent/repeated callback tests

**Goal:** SQL callback replay/concurrency.

**Files/components:** `Backend/EventGO/EventGO.Tests/SqlServerPaymentCallbackTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerPurchaseFlowTests.cs`.

**Interfaces:** Consumes existing POST /api/payments/callback và real completion/SQL operations. Không sửa PaymentService/PaymentCompletionService khi phát hiện lỗi ngoài scope.

- [x] **Step 2 — Verify/test first:** Tạo SqlServerPaymentCallbackTests, seed real SQL order/payment/hold. Gửi sequential replay rồi đồng thời nhiều signed HTTP callback hợp lệ cho cùng transaction; dùng current signing helper chỉ để interoperability, không đổi algorithm. Context riêng/request, start gate; test same/different provider IDs theo contract đã chốt.
- [x] **Step 4 — Verify:** 1 paid order/payment result, correct issued count & unique codes, reserved→sold đúng1 lần; no duplicate final state. Concurrent response nào được phép phải theo existing contract hoặc owner-confirmed; không nuốt HTTP500.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~SqlServerPaymentCallbackTests
```

- [x] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
Ví dụ assertions sau nhiều callback cùng payment, fixture duy nhất một order/payment:

```csharp
Assert.Equal(OrderStatus.Paid, order.Status);
Assert.Equal(PaymentStatus.Succeeded, payment.Status);
Assert.Equal(ReservationStatus.Converted, reservation.Status);
Assert.Equal(quantity, tickets.Count);
Assert.Equal(tickets.Count, tickets.Select(x => x.TicketCode).Distinct().Count());
Assert.Equal(quantity, inventory.SoldQuantity);
Assert.Equal(0, inventory.ReservedQuantity);
```

**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-024.02 — Bổ sung HTTP gateway replay và metric regression

**Goal:** Executable gateway replay + metric.

**Files/components:** `Backend/EventGO/EventGO.Tests/SqlServerPaymentCallbackTests.cs`; `Backend/EventGO/EventGO.Tests/SqlServerPurchaseFlowTests.cs`.

**Interfaces:** Consumes actual gateway callback contract + approved statistics route; produces integration evidence không giả metric bằng count Payment.

- [ ] **Step 2 — Verify/test first:** Mở rộng SqlServerPurchaseFlowTests từ 022.02: actual gateway repeat/concurrent callback path và query revenue sau mỗi replay. Doanh thu assertion chỉ sau 021; chưa 021 vẫn có thể chạy ledger/ticket part nhưng không đánh toàn task DONE.
- [ ] **Step 4 — Verify:** Actual HTTP replay không issue/revenue trùng; failed/pending attempts không đổi metric theo Q08; full journey regression giữ GREEN. Bug payment/ticket report cho user, không tự fix.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~SqlServerPaymentCallbackTests|FullyQualifiedName~SqlServerPurchaseFlowTests"
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## TICKET-025 — Account Lockout

Status BLOCKED; dependencies: 004; Q03. Checklist/file map: [EPIC-05](../tracking/EPIC-05.md). Related FR: FR03.

### TASK-025.01 — Chốt FR03 duration/counter policy

**Goal:** FR03 gate.

**Files/components:** `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; `docs/superpowers/tracking/EPIC-05.md`.

**Interfaces:** Output exact Identity settings và test timelines từ FR03. Không sửa rate limiter, không dùng sleep 15 phút trong test; expiry test có thể đặt persisted LockoutEnd quá khứ thay vì chờ thực.

- [ ] **Step 2 — Resolve contract:** Q03 chốt lock duration, sequential/concurrent failure policy, successful login reset, lock expiry reset và reset-password interaction. Threshold 5 do Page cố định; duration 15 phút code hiện tại là candidate, chưa được xác nhận.
- [ ] **Step 3 — Update task after approval:** Bổ sung exact file paths, signatures/schema, expected test assertions và command từ quyết định có thẩm quyền vào task implementation liên quan; giữ BLOCKED nếu chưa đủ. Không sửa spec hoặc tự chọn business values.
- [ ] **Step 4 — Verify:** Được xác nhận exact duration/counter policy; .02 có expected assertions không còn guessed values.

**Verification:** Đối chiếu spec/decision và tính đầy đủ của task downstream; không có test source để chạy ở contract gate.

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
### TASK-025.02 — Bổ sung boundary/expiry lockout tests và sửa tối thiểu nếu RED

**Goal:** Lockout threshold/expiry tests.

**Files/components:** `Backend/EventGO/EventGO.Tests/AccountLockoutApiTests.cs`.

**Interfaces:** If tests GREEN ngay, chỉ bổ sung coverage. Nếu RED hợp lệ, sửa tối thiểu approved Identity config/AuthService branch; có tên file/scope trong BUG. Không bypass auth/rate-limit middleware hoặc nới test assertion.

- [ ] **Step 2 — Verify/test first:** BLOCKED .01. Tạo AccountLockoutApiTests: Four_failures_do_not_lock, Fifth_failure_locks, Correct_password_during_lock_is_denied, Expired_lock_allows_login, Successful_login_resets_counter theo FR03. Gửi request thật SignInManager; đọc AccessFailedCount/LockoutEnd qua new scope. Giữ số request mỗi case dưới rate-limit existing để không biến test thành 429.
- [ ] **Step 4 — Verify:** Lockout threshold 5 và configured duration khớp FR03; 401 while locked; expiry/success reset đúng; persisted counts asserted. Regression account APIs pass, không chấp nhận 429 như lockout.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter "FullyQualifiedName~AccountLockoutApiTests|FullyQualifiedName~AuthenticationApiTests|FullyQualifiedName~PasswordResetApiTests"
```

- [ ] **Review/checkpoint:** Kiểm tra AC, output/skip và scope; cập nhật evidence, commit theo quy tắc chung.
Assertions của `Fifth_failure_locks` và password đúng trong khóa; duration lấy từ FR03 sau Q03. Không assert AccessFailedCount=5 vì Identity có thể reset counter khi lập lock:

```csharp
Assert.NotNull(savedUser.LockoutEnd);
Assert.True(savedUser.LockoutEnd > beforeFifthAttempt);
Assert.InRange(savedUser.LockoutEnd.Value,
    beforeFifthAttempt + approvedDuration,
    afterFifthAttempt + approvedDuration);
Assert.Equal(HttpStatusCode.Unauthorized, correctPasswordWhileLocked.StatusCode);
```

**Completion condition:** Expected ở bước Verify đạt bằng chứng thực; AC trong Epic và gates của ticket đều thỏa.
## Final verification and handoff

Sau task cuối của tranche đã duyệt: build solution/frontend, chạy backend regression (SQL-inclusive chỉ khi Q01 còn hiệu lực), frontend helper tests; đối chiếu từng AC/FR trong EPIC và tất cả 40 task với evidence. Không đánh hết ticket DONE khi chỉ tranche verification xong. Review riêng order/callback/refund/statistics joins và shared-file ownership. Không có permission PR/push thì dừng ở local changes/commits được duyệt.

Planning self-review phải kiểm tra: đủ 25 tickets/40 IDs, mỗi task có goal/files/interfaces/steps/command/expected/done gate; 5 Review Focus có owner test; không có task viết lại phần hiện hữu; thiếu spec có Qxx explicit. Đây là review tài liệu, không chứng minh implementation correctness. User duyệt kế hoạch trước execution, theo yêu cầu Page.
