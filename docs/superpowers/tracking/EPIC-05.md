# EPIC-05 — Checklist

**APPROVED — execution/checkpoints in [PROGRESS.md](../../../PROGRESS.md).** Nguồn nghiệp vụ: [Page](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57). [Audit](AUDIT.md) có file/line, kết quả lệnh và Q01–Q09. [Technical plan](../plans/2026-12-22-eventgo-implementation.md) có bước từng task. Owner: người dùng theo Page; không làm thay module nhóm.

## TICKET-022 — End-to-End Purchase Flow Testing

Status: PARTIAL (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 004/008/009/012/016; Payment/Ticket contracts; Q01/Q05
Related FR: —

### Current Implementation

API checkout test có FakePaymentGatewayClient/test operations; chưa voucher. Bằng chứng file/line: dòng TICKET-022 trong AUDIT.

### Requirements

Bù full flow và executable gateway + real SQL integration.

### Acceptance Criteria

Login→browse→hold→order→voucher→test payment→tickets; DB totals/usage/counters/status đúng.

### Implementation Tasks

- [ ] TASK-022.01 — Bổ sung purchase API flow có voucher
- [ ] TASK-022.02 — Bổ sung executable PaymentGate + SQL integration harness

### Files to Create

- `Backend/EventGO/EventGO.Tests/PurchaseFlowApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerPurchaseFlowTests.cs`

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/PurchaseFlowApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerPurchaseFlowTests.cs`
- `Backend/EventGO/EventGO.Tests/PaymentGateFlowTests.cs`

Assertions: Login→browse→hold→order→voucher→test payment→tickets; DB totals/usage/counters/status đúng. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~PurchaseFlowApiTests|FullyQualifiedName~SqlServerPurchaseFlowTests|FullyQualifiedName~PaymentGateFlowTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-023 — Concurrency & Overselling Testing

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 009/010/011/012/013; Q01/Q02/Q04
Related FR: —

### Current Implementation

SQL last-ticket/rollback/capacity tests có; many-users/boundary chưa đủ. Bằng chứng file/line: dòng TICKET-023 trong AUDIT.

### Requirements

Nhiều contexts đồng thời, đồng bộ điểm bắt đầu, DB assertions.

### Acceptance Criteria

Many-users/last-ticket/over-demand/reserve-release/near-expiry không oversell; multi-item fail không partial stock.

### Implementation Tasks

- [x] TASK-023.01 — Bổ sung SQL concurrency matrix và hậu kiểm inventory

### Files to Create

- `Backend/EventGO/EventGO.Tests/SqlServerReservationConcurrencyTests.cs`

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/SqlServerReservationConcurrencyTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerReservationProcedureTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerTicketAndTokenTests.cs`

Assertions: Many-users/last-ticket/over-demand/reserve-release/near-expiry không oversell; multi-item fail không partial stock. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~SqlServerReservationConcurrencyTests|FullyQualifiedName~SqlServerReservationProcedureTests|FullyQualifiedName~SqlServerTicketAndTokenTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-024 — Payment Callback Idempotency Testing

Status: PARTIAL (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 012; Payment/Ticket owners; 021 cho metric
Related FR: —

### Current Implementation

Sequential duplicate completion test có; chưa simultaneous HTTP/SQL callback. Bằng chứng file/line: dòng TICKET-024 trong AUDIT.

### Requirements

Bù SQL concurrent replay và actual gateway HTTP tests.

### Acceptance Criteria

1 terminal result; tickets đúng quantity; inventory chuyển 1 lần; revenue sau 021 không double count.

### Implementation Tasks

- [x] TASK-024.01 — Bổ sung SQL concurrent/repeated callback tests
- [ ] TASK-024.02 — Bổ sung HTTP gateway replay và metric regression

### Files to Create

- `Backend/EventGO/EventGO.Tests/SqlServerPaymentCallbackTests.cs`

### Files to Modify

- `Backend/EventGO/EventGO.Tests/SqlServerPurchaseFlowTests.cs`



### Test Cases

- `Backend/EventGO/EventGO.Tests/SqlServerPaymentCallbackTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerPurchaseFlowTests.cs`

Assertions: 1 terminal result; tickets đúng quantity; inventory chuyển 1 lần; revenue sau 021 không double count. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~SqlServerPaymentCallbackTests|FullyQualifiedName~SqlServerPurchaseFlowTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-025 — Account Lockout

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 004; Q03
Related FR: FR03

### Current Implementation

Identity 5 failures/15 phút; test lock thủ công. Bằng chứng file/line: dòng TICKET-025 trong AUDIT.

### Requirements

Chốt FR03; kiểm tra threshold/expiry/counter, không sửa rate limiter.

### Acceptance Criteria

5th failure khóa; 4th chưa khóa; correct password khi khóa bị từ chối; expiry/reset theo FR03; không dùng 429 thay lockout.

### Implementation Tasks

- [ ] TASK-025.01 — Chốt FR03 duration/counter policy (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-025.02 — Bổ sung boundary/expiry lockout tests và sửa tối thiểu nếu RED (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Tests/AccountLockoutApiTests.cs`

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi. Chỉ cân nhắc DependencyInjection.cs/AuthService.cs nếu FR03 đã chốt và regression RED chứng minh cần sửa; không thay rate limiter.

### Test Cases

- `Backend/EventGO/EventGO.Tests/AccountLockoutApiTests.cs`
- `Backend/EventGO/EventGO.Tests/AuthenticationApiTests.cs`

Assertions: 5th failure khóa; 4th chưa khóa; correct password khi khóa bị từ chối; expiry/reset theo FR03; không dùng 429 thay lockout. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~AccountLockoutApiTests|FullyQualifiedName~AuthenticationApiTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.
