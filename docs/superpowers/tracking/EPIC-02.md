# EPIC-02 — Checklist

**APPROVED — execution/checkpoints in [PROGRESS.md](../../../PROGRESS.md).** Nguồn nghiệp vụ: [Page](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57). [Audit](AUDIT.md) có file/line, kết quả lệnh và Q01–Q09. [Technical plan](../plans/2026-12-22-eventgo-implementation.md) có bước từng task. Owner: người dùng theo Page; không làm thay module nhóm.

## TICKET-008 — Ticket Type Management

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 002/004; authorization hiện hữu
Related FR: —

### Current Implementation

CRUD/status/price lock/capacity guards và SQL tests có sẵn. Bằng chứng file/line: dòng TICKET-008 trong AUDIT.

### Requirements

Kiểm chứng quản lý giá, lượng, quyền và snapshots.

### Acceptance Criteria

Cross-org denied; total >= sold + reserved; price history không đổi; currency/validation/races pass.

### Implementation Tasks

- [x] TASK-008.01 — Chạy ticket type API và SQL mutation regression

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/TicketTypeApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerTicketAndTokenTests.cs`

Assertions: Cross-org denied; total >= sold + reserved; price history không đổi; currency/validation/races pass. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~TicketTypeApiTests|FullyQualifiedName~Concurrent_capacity|FullyQualifiedName~Disabling_and_reserving'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; baseline.trx TicketTypeApiTests PASS; sql-baseline.trx capacity/disable races PASS. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-009 — Ticket Reservation API

Status: PARTIAL (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 008; Q02
Related FR: —

### Current Implementation

Create/get/cancel/idempotency có sẵn; Duration không default. Bằng chứng file/line: dòng TICKET-009 trong AUDIT.

### Requirements

Chốt hold policy, kiểm chứng service và bù HTTP tests.

### Acceptance Criteria

Invalid/duplicate không trừ thêm stock; same key/body cùng id; foreign owner 404; expiry theo config đã duyệt.

### Implementation Tasks

- [ ] TASK-009.01 — Chốt hold policy và chạy service baseline
- [x] TASK-009.02 — Bổ sung reservation HTTP contract tests

### Files to Create

- `Backend/EventGO/EventGO.Tests/ReservationsApiTests.cs`

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/ReservationFlowTests.cs`
- `Backend/EventGO/EventGO.Tests/ReservationsApiTests.cs`

Assertions: Invalid/duplicate không trừ thêm stock; same key/body cùng id; foreign owner 404; expiry theo config đã duyệt. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~ReservationFlowTests|FullyQualifiedName~ReservationsApiTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-010 — Atomic Reservation Stored Procedure

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 002/009
Related FR: —

### Current Implementation

4 dbo procedures và SQL tests có sẵn. Bằng chứng file/line: dòng TICKET-010 trong AUDIT.

### Requirements

Kiểm chứng atomicity/rollback trên SQL Server thật.

### Acceptance Criteria

Exactly 1 last-ticket winner; lỗi multi-item rollback; counters không âm/oversell.

### Implementation Tasks

- [x] TASK-010.01 — Chạy SQL procedure atomicity/rollback suite hiện hữu

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/SqlServerReservationProcedureTests.cs`

Assertions: Exactly 1 last-ticket winner; lỗi multi-item rollback; counters không âm/oversell. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~SqlServerReservationProcedureTests
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; sql-baseline.trx SqlServerReservationProcedureTests 3/3 PASS incl last-ticket/rollback/idempotent transitions. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-011 — Reservation Expiration Worker

Status: PARTIAL (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 009/010; Q02; Payment contract
Related FR: —

### Current Implementation

Worker/ExpireDueAsync có sẵn; race test hiện SQLite. Bằng chứng file/line: dòng TICKET-011 trong AUDIT.

### Requirements

Bù SQL expiry/payment race và actual worker lifecycle test.

### Acceptance Criteria

Converted không bị release; expire/retry đúng 1 lần; worker tick/cancel/error được kiểm chứng.

### Implementation Tasks

- [x] TASK-011.01 — Bổ sung SQL expiry/payment races
- [x] TASK-011.02 — Bổ sung worker lifecycle test

### Files to Create

- `Backend/EventGO/EventGO.Tests/SqlServerReservationExpirationTests.cs`
- `Backend/EventGO/EventGO.Tests/ReservationExpirationWorkerTests.cs`

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/SqlServerReservationExpirationTests.cs`
- `Backend/EventGO/EventGO.Tests/ReservationExpirationWorkerTests.cs`

Assertions: Converted không bị release; expire/retry đúng 1 lần; worker tick/cancel/error được kiểm chứng. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~SqlServerReservationExpirationTests|FullyQualifiedName~ReservationExpirationWorkerTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

Q02 remains open for product hold/sweep settings; both worker verification tasks are complete on explicit fixture settings. Ticket stays PARTIAL until that dependency is confirmed.
