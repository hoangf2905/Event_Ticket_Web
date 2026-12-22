# EPIC-01 — Checklist

**APPROVED — execution/checkpoints in [PROGRESS.md](../../../PROGRESS.md).** Nguồn nghiệp vụ: [Page](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57). [Audit](AUDIT.md) có file/line, kết quả lệnh và Q01–Q09. [Technical plan](../plans/2026-12-22-eventgo-implementation.md) có bước từng task. Owner: người dùng theo Page; không làm thay module nhóm.

## TICKET-001 — Backend Clean Architecture

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: Q01/Q09
Related FR: —

### Current Implementation

4 layer đã tồn tại; build dừng vì thiếu assets. Bằng chứng file/line: dòng TICKET-001 trong AUDIT.

### Requirements

Kiểm chứng build/start, không scaffold lại.

### Acceptance Criteria

Build exit 0; host start; references đúng chiều.

### Implementation Tasks

- [x] TASK-001.01 — Build/start baseline hiện hữu

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/HealthCheckApiTests.cs`
- `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`

Assertions: Build exit 0; host start; references đúng chiều. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet build Backend/EventGO/EventGO.slnx --no-restore
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~HealthCheckApiTests|FullyQualifiedName~AuthenticationApiTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; solution build exit 0 (24 existing warnings); foundation.trx 21/21 PASS, API host/health/auth start verified. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-002 — Database & EF Core

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 001; Q01
Related FR: —

### Current Implementation

DbContext/configurations/migrations/SQL test factory có sẵn. Bằng chứng file/line: dòng TICKET-002 trong AUDIT.

### Requirements

Chạy existing migration tests trên SQL test biệt lập.

### Acceptance Criteria

Deploy từ DB rỗng; constraints/procedures và migration roundtrip pass.

### Implementation Tasks

- [x] TASK-002.01 — Kiểm chứng schema/migration hiện hữu trên SQL Server test

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/SqlServerReservationProcedureTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerTicketAndTokenTests.cs`

Assertions: Deploy từ DB rỗng; constraints/procedures và migration roundtrip pass. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~SqlServerReservationProcedureTests|FullyQualifiedName~SqlServerTicketAndTokenTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; sql-baseline.trx 7/7 PASS, 0 SKIP on confirmed local SQL Express GUID test catalogs; migrations/procedures and refresh roundtrip. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-003 — Frontend Foundation

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 001; Q01
Related FR: —

### Current Implementation

React/Vite có sẵn; 33 helper tests pass; build thiếu tsc. Bằng chứng file/line: dòng TICKET-003 trong AUDIT.

### Requirements

Build/start hiện tại, không sửa UI/layout/routing.

### Acceptance Criteria

Build exit 0; dev localhost trả HTML; helper tests pass.

### Implementation Tasks

- [x] TASK-003.01 — Kiểm chứng build/dev server frontend

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Frontend/eventgo-web/src/lib/*.test.ts`

Assertions: Build exit 0; dev localhost trả HTML; helper tests pass. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
npm run build
npm test
npm run dev -- --host 127.0.0.1
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; npm build exit 0 (existing >500kB chunk warning); npm test 33/33; owned Vite HTTP200/src/main.tsx, process stopped. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-004 — Register & Login API

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 001/002
Related FR: —

### Current Implementation

Identity register/login và tests có sẵn. Bằng chứng file/line: dòng TICKET-004 trong AUDIT.

### Requirements

Chạy success/invalid/duplicate/inactive/locked regression.

### Acceptance Criteria

HTTP/role Customer/validation/transaction assertions pass.

### Implementation Tasks

- [x] TASK-004.01 — Chạy register/login regression hiện hữu

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`

Assertions: HTTP/role Customer/validation/transaction assertions pass. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~AuthenticationApiTests
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; baseline.trx AuthenticationApiTests all PASS; foundation.trx 21/21 including register/login. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-005 — User Profile API

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P1
Dependencies: 004
Related FR: —

### Current Implementation

GET/PUT me và allowlist FullName/PhoneNumber có test. Bằng chứng file/line: dòng TICKET-005 trong AUDIT.

### Requirements

Kiểm chứng auth, validation, allowlist.

### Acceptance Criteria

Anonymous 401; owner xem/sửa; không leak hash/stamp hoặc ghi roles/activity từ request.

### Implementation Tasks

- [x] TASK-005.01 — Chạy profile allowlist/authorization regression

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`

Assertions: Anonymous 401; owner xem/sửa; không leak hash/stamp hoặc ghi roles/activity từ request. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~Me_and_profile_update_enforce_auth_and_allowlist
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; baseline.trx Me_and_profile_update_enforce_auth_and_allowlist PASS. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-006 — Password Management

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 004/005; Q01
Related FR: —

### Current Implementation

Change/reset/single-use/session revocation và SQL race test có sẵn. Bằng chứng file/line: dòng TICKET-006 trong AUDIT.

### Requirements

Chạy password regression hiện hữu; không làm lại email.

### Acceptance Criteria

Weak/mismatch không consume; expired/reused bị từ chối; reset đồng thời đúng 1 winner; sessions cũ vô hiệu.

### Implementation Tasks

- [x] TASK-006.01 — Chạy password management regression và SQL race hiện hữu

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`
- `Backend/EventGO/EventGO.Tests/PasswordResetApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerPasswordResetTests.cs`

Assertions: Weak/mismatch không consume; expired/reused bị từ chối; reset đồng thời đúng 1 winner; sessions cũ vô hiệu. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~PasswordReset|FullyQualifiedName~AuthenticationApiTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; baseline.trx AuthenticationApiTests/PasswordResetApiTests PASS; sql-baseline.trx SqlServerPasswordResetTests PASS (single-winner real SQL). Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-007 — Refresh Token

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 004/006
Related FR: —

### Current Implementation

Rotation/absolute expiry/stamp và SQL race test có sẵn. Bằng chứng file/line: dòng TICKET-007 trong AUDIT.

### Requirements

Kiểm chứng current token service.

### Acceptance Criteria

Reused token bị từ chối; expiry không kéo dài; concurrent đúng 1 successor; logout/password revoke.

### Implementation Tasks

- [x] TASK-007.01 — Chạy token lifecycle/SQL rotation regression

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/TokenLifecycleTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerTicketAndTokenTests.cs`

Assertions: Reused token bị từ chối; expiry không kéo dài; concurrent đúng 1 successor; logout/password revoke. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~TokenLifecycleTests|FullyQualifiedName~Concurrent_refresh'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; baseline.trx TokenLifecycleTests PASS; sql-baseline.trx concurrent refresh + migration roundtrip PASS. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.
