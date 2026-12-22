# EPIC-04 — Checklist

**APPROVED — execution/checkpoints in [PROGRESS.md](../../../PROGRESS.md).** Nguồn nghiệp vụ: [Page](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57). [Audit](AUDIT.md) có file/line, kết quả lệnh và Q01–Q09. [Technical plan](../plans/2026-12-22-eventgo-implementation.md) có bước từng task. Owner: người dùng theo Page; không làm thay module nhóm.

## TICKET-017 — Refund Request

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P1
Dependencies: 012/014/016; Q06
Related FR: FR41, FR36

### Current Implementation

Có Ticket/Order/Payment enums; chưa refund request model/API. Bằng chứng file/line: dòng TICKET-017 trong AUDIT.

### Requirements

Chốt eligibility/cutoff/partial-full trước implementation.

### Acceptance Criteria

Chỉ chủ vé hợp lệ gửi; không duplicate active request; boundary/Used/Cancelled theo FR36/41.

### Implementation Tasks

- [ ] TASK-017.01 — Chốt refund eligibility/request contract (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-017.02 — Triển khai refund request sau gate (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Domain/Entities/RefundRequest.cs`
- `Backend/EventGO/EventGO.Application/Refunds/RefundContracts.cs`
- `Backend/EventGO/EventGO.Infrastructure/Refunds/RefundRequestService.cs`
- `Backend/EventGO/EventGO.Infrastructure/Persistence/Configurations/RefundRequestConfiguration.cs`
- `Backend/EventGO/EventGO.API/Controllers/RefundsController.cs`
- `Backend/EventGO/EventGO.Tests/RefundRequestApiTests.cs`

### Files to Modify

- `Backend/EventGO/EventGO.Infrastructure/Persistence/EventGoDbContext.cs`
- `Backend/EventGO/EventGO.Infrastructure/DependencyInjection.cs`

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi.

### Test Cases

- `Backend/EventGO/EventGO.Tests/RefundRequestApiTests.cs`

Assertions: Chỉ chủ vé hợp lệ gửi; không duplicate active request; boundary/Used/Cancelled theo FR36/41. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~RefundRequestApiTests
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-018 — Refund Approval

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P1
Dependencies: 017; Q06; Ticket/Payment owners
Related FR: FR41, FR36

### Current Implementation

Chưa có approve/reject/history service. Bằng chứng file/line: dòng TICKET-018 trong AUDIT.

### Requirements

Chốt permission và approval vs actual settlement.

### Acceptance Criteria

Authorized only; compare-and-set; retry/concurrent approval không double refund; ticket/order consistent.

### Implementation Tasks

- [ ] TASK-018.01 — Chốt refund decision/settlement contract (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-018.02 — Triển khai approve/reject và race tests sau gate (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Infrastructure/Refunds/RefundApprovalService.cs`
- `Backend/EventGO/EventGO.Tests/RefundApprovalApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerRefundApprovalTests.cs`

### Files to Modify

- `Backend/EventGO/EventGO.Application/Refunds/RefundContracts.cs`
- `Backend/EventGO/EventGO.API/Controllers/RefundsController.cs`
- `Backend/EventGO/EventGO.Infrastructure/DependencyInjection.cs`

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi.

### Test Cases

- `Backend/EventGO/EventGO.Tests/RefundApprovalApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerRefundApprovalTests.cs`

Assertions: Authorized only; compare-and-set; retry/concurrent approval không double refund; ticket/order consistent. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~RefundApprovalApiTests|FullyQualifiedName~SqlServerRefundApprovalTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-019 — Event Cancellation Handling

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 017/018; Q07; Event/Ticket/Payment owners
Related FR: FR21

### Current Implementation

EventService.CancelAsync chặn sold/reserved; chưa cascade. Bằng chứng file/line: dòng TICKET-019 trong AUDIT.

### Requirements

Chốt hook/scope; tích hợp, không làm lại event lifecycle.

### Acceptance Criteria

Vé void, order refund-needed theo FR21; retry/race không lệch; không gọi refund gateway thực.

### Implementation Tasks

- [ ] TASK-019.01 — Chốt cancellation hook và quyền sở hữu (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-019.02 — Triển khai cancellation cascade sau gate (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Application/Events/EventCancellationContracts.cs`
- `Backend/EventGO/EventGO.Infrastructure/Refunds/EventCancellationHandler.cs`
- `Backend/EventGO/EventGO.Tests/EventCancellationRefundTests.cs`

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi. EventService.cs, Ticket/Payment entities/configurations và lifecycle tests của thành viên khác là approval gate, chưa thuộc Files to Modify được phép.

### Test Cases

- `Backend/EventGO/EventGO.Tests/EventCancellationRefundTests.cs`
- `Backend/EventGO/EventGO.Tests/EventLifecycleApiTests.cs`

Assertions: Vé void, order refund-needed theo FR21; retry/race không lệch; không gọi refund gateway thực. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~EventCancellationRefundTests|FullyQualifiedName~EventLifecycleApiTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-020 — Ticket Sales Statistics API

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P1
Dependencies: 008/012; Q08; refund/cancel metric contract
Related FR: FR62, FR63

### Current Implementation

Có SoldQuantity/Ticket/Order; chưa statistics API. Bằng chứng file/line: dòng TICKET-020 trong AUDIT.

### Requirements

Chốt metric/resource permission trước read model.

### Acceptance Criteria

Zero-sales/status matrix theo FR62/63; cross-org denied; không tự dùng raw SoldQuantity làm metric.

### Implementation Tasks

- [ ] TASK-020.01 — Chốt sales metric/authorization contract (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-020.02 — Triển khai sales statistics API sau gate (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Application/Statistics/EventStatisticsContracts.cs`
- `Backend/EventGO/EventGO.Infrastructure/Statistics/EventStatisticsService.cs`
- `Backend/EventGO/EventGO.API/Controllers/EventStatisticsController.cs`
- `Backend/EventGO/EventGO.Tests/TicketSalesStatisticsApiTests.cs`

### Files to Modify

- `Backend/EventGO/EventGO.Infrastructure/DependencyInjection.cs`

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi.

### Test Cases

- `Backend/EventGO/EventGO.Tests/TicketSalesStatisticsApiTests.cs`

Assertions: Zero-sales/status matrix theo FR62/63; cross-org denied; không tự dùng raw SoldQuantity làm metric. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~TicketSalesStatisticsApiTests
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-021 — Revenue Statistics API

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P1
Dependencies: 016/018/019/020; Q08; Payment contract
Related FR: FR62, FR63

### Current Implementation

Có TotalAmount/Payment; chưa revenue API/refund amount source. Bằng chứng file/line: dòng TICKET-021 trong AUDIT.

### Requirements

Chốt gross/net/date/currency và authoritative ledger.

### Acceptance Criteria

Voucher/refund/failed/pending/cancel/late payment đúng FR; callback không double count; không trộn currency.

### Implementation Tasks

- [ ] TASK-021.01 — Chốt revenue formula/data-source contract (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-021.02 — Triển khai revenue read model/API sau gate (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Tests/RevenueStatisticsApiTests.cs`

### Files to Modify

- `Backend/EventGO/EventGO.Application/Statistics/EventStatisticsContracts.cs`
- `Backend/EventGO/EventGO.Infrastructure/Statistics/EventStatisticsService.cs`
- `Backend/EventGO/EventGO.API/Controllers/EventStatisticsController.cs`

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi.

### Test Cases

- `Backend/EventGO/EventGO.Tests/RevenueStatisticsApiTests.cs`

Assertions: Voucher/refund/failed/pending/cancel/late payment đúng FR; callback không double count; không trộn currency. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~RevenueStatisticsApiTests
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.
