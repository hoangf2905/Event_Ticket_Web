# EPIC-03 — Checklist

**APPROVED — execution/checkpoints in [PROGRESS.md](../../../PROGRESS.md).** Nguồn nghiệp vụ: [Page](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57). [Audit](AUDIT.md) có file/line, kết quả lệnh và Q01–Q09. [Technical plan](../plans/2026-12-22-eventgo-implementation.md) có bước từng task. Owner: người dùng theo Page; không làm thay module nhóm.

## TICKET-012 — Create Order

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 009/010/011
Related FR: —

### Current Implementation

Snapshot/hold lock/unique ReservationId có sẵn; thiếu API/race coverage. Bằng chứng file/line: dòng TICKET-012 trong AUDIT.

### Requirements

Bù ownership/expiry/duplicate HTTP và concurrent SQL tests.

### Acceptance Criteria

Giá server; foreign hold 404; expired/closed không tạo; concurrent cùng hold tối đa 1 order, không reserve thêm.

### Implementation Tasks

- [x] TASK-012.01 — Bổ sung create-order API failure/ownership tests
- [x] TASK-012.02 — Bổ sung SQL duplicate create-order race

### Files to Create

- `Backend/EventGO/EventGO.Tests/OrderCreationApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerOrderCreationTests.cs`

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/OrderCreationApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerOrderCreationTests.cs`
- `Backend/EventGO/EventGO.Tests/ReservationFlowTests.cs`

Assertions: Giá server; foreign hold 404; expired/closed không tạo; concurrent cùng hold tối đa 1 order, không reserve thêm. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~OrderCreationApiTests|FullyQualifiedName~SqlServerOrderCreationTests|FullyQualifiedName~ReservationFlowTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-013 — Cancel Order

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 012; Q04; Payment owner
Related FR: —

### Current Implementation

Chưa có cancel-order; reservation DELETE không đồng bộ Order. Bằng chứng file/line: dòng TICKET-013 trong AUDIT.

### Requirements

Chốt states/callback contract rồi thêm cancellation.

### Acceptance Criteria

Sau Q04: auth/ownership, atomic Order+Reservation+stock, retry không double release; paid/expired đúng policy.

### Implementation Tasks

- [ ] TASK-013.01 — Chốt cancel-order state/API contract (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-013.02 — Triển khai cancel-order theo contract đã chốt (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Tests/OrderCancellationApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerOrderCancellationTests.cs`

### Files to Modify

- `Backend/EventGO/EventGO.Application/Orders/OrderContracts.cs`
- `Backend/EventGO/EventGO.Infrastructure/Orders/OrderService.cs`
- `Backend/EventGO/EventGO.API/Controllers/OrdersController.cs`

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi.

### Test Cases

- `Backend/EventGO/EventGO.Tests/OrderCancellationApiTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerOrderCancellationTests.cs`

Assertions: Sau Q04: auth/ownership, atomic Order+Reservation+stock, retry không double release; paid/expired đúng policy. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~OrderCancellationApiTests|FullyQualifiedName~SqlServerOrderCancellationTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-014 — My Orders API

Status: DONE (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P1
Dependencies: 012/004
Related FR: —

### Current Implementation

Own list/detail/latest payment có API tests. Bằng chứng file/line: dòng TICKET-014 trong AUDIT.

### Requirements

Chạy response/authorization regression hiện hữu.

### Acceptance Criteria

401 anonymous; user không thấy order người khác; items/latest-payment/sort đúng.

### Implementation Tasks

- [x] TASK-014.01 — Chạy My Orders authorization/response regression

### Files to Create

Không tạo source mới cho verification; chỉ bổ sung evidence vào tracking khi có kết quả.

### Files to Modify

Không sửa product code trong baseline task. Nếu test phát hiện BUG, ghi BUGS và xác nhận scope trước task sửa.



### Test Cases

- `Backend/EventGO/EventGO.Tests/OrdersApiTests.cs`

Assertions: 401 anonymous; user không thấy order người khác; items/latest-payment/sort đúng. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~OrdersApiTests
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Verification checkpoint: xem PROGRESS.md và Git log; baseline.trx OrdersApiTests 2/2 PASS: auth/ownership/items/latest-payment/sort. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-015 — Voucher Management

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P1
Dependencies: 012; Q05; organization authorization
Related FR: FR24 liên quan 016

### Current Implementation

Chưa có Voucher entity/service/API. Bằng chứng file/line: dòng TICKET-015 trong AUDIT.

### Requirements

2 loại giảm giá, thời hạn/limit; scope/validation cần chốt trước schema.

### Acceptance Criteria

Sau Q05: percent/fixed/lifetime/limit hợp lệ, cross-org denied; FE không ghi ownership/usage counter.

### Implementation Tasks

- [ ] TASK-015.01 — Chốt voucher schema/management contract (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-015.02 — Triển khai voucher management sau gate (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Domain/Entities/Voucher.cs`
- `Backend/EventGO/EventGO.Application/Vouchers/VoucherContracts.cs`
- `Backend/EventGO/EventGO.Infrastructure/Vouchers/VoucherService.cs`
- `Backend/EventGO/EventGO.Infrastructure/Persistence/Configurations/VoucherConfiguration.cs`
- `Backend/EventGO/EventGO.API/Controllers/VouchersController.cs`
- `Backend/EventGO/EventGO.Tests/VoucherManagementApiTests.cs`

### Files to Modify

- `Backend/EventGO/EventGO.Infrastructure/Persistence/EventGoDbContext.cs`
- `Backend/EventGO/EventGO.Infrastructure/DependencyInjection.cs`

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi.

### Test Cases

- `Backend/EventGO/EventGO.Tests/VoucherManagementApiTests.cs`

Assertions: Sau Q05: percent/fixed/lifetime/limit hợp lệ, cross-org denied; FE không ghi ownership/usage counter. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter FullyQualifiedName~VoucherManagementApiTests
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.

## TICKET-016 — Voucher Validation & Pricing

Status: BLOCKED (execution; actual evidence and remaining gates in PROGRESS.md)
Priority: P0
Dependencies: 015/012/013; Q05
Related FR: FR24

### Current Implementation

Order total chỉ sum snapshots; chưa voucher/usage claim. Bằng chứng file/line: dòng TICKET-016 trong AUDIT.

### Requirements

Server validation/pricing và atomic usage theo FR24.

### Acceptance Criteria

Expired/exhausted/invalid denied; không tin FE price; total >= 0; last-use tối đa 1 claim, rollback/retry không consume 2 lần.

### Implementation Tasks

- [ ] TASK-016.01 — Chốt FR24 pricing/usage lifecycle (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-016.02 — Triển khai server pricing + order integration (BLOCKED: cần gate/spec tương ứng)
- [ ] TASK-016.03 — Triển khai atomic voucher usage và race tests (BLOCKED: cần gate/spec tương ứng)

### Files to Create

- `Backend/EventGO/EventGO.Application/Vouchers/VoucherPricingContracts.cs`
- `Backend/EventGO/EventGO.Infrastructure/Vouchers/VoucherPricingService.cs`
- `Backend/EventGO/EventGO.Tests/VoucherPricingTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerVoucherUsageTests.cs`

### Files to Modify

- `Backend/EventGO/EventGO.Application/Orders/OrderContracts.cs`
- `Backend/EventGO/EventGO.Infrastructure/Orders/OrderService.cs`

Các source paths trên là phạm vi dự kiến, không phải quyền tạo/sửa. Schema, signatures, migration filename và status transitions chưa được đóng băng. Task .01 phải bổ sung từ spec được duyệt trước khi task implementation được thực thi. Nếu usage lifecycle cần đổi Payment/Worker implementation của thành viên khác, phải được duyệt đúng file trước.

### Test Cases

- `Backend/EventGO/EventGO.Tests/VoucherPricingTests.cs`
- `Backend/EventGO/EventGO.Tests/SqlServerVoucherUsageTests.cs`

Assertions: Expired/exhausted/invalid denied; không tin FE price; total >= 0; last-use tối đa 1 claim, rollback/retry không consume 2 lần. Test values còn thiếu policy phải lấy từ Qxx đã chốt, không suy ra từ fixture.

### Verification Commands

Chỉ chạy sau approval execution và đủ prerequisite. Backend từ repo root, frontend từ `Frontend/eventgo-web`.

```powershell
dotnet test Backend/EventGO/EventGO.Tests/EventGO.Tests.csproj --no-restore --filter 'FullyQualifiedName~VoucherPricingTests|FullyQualifiedName~SqlServerVoucherUsageTests'
```

### Definition of Done

AC có command/pass counts; SQL-required tests thực chạy, không SKIP; regression liên quan pass; spec/scope blockers đã gỡ; không còn BUG thuộc task. Checkbox chỉ cập nhật sau kiểm chứng.

### Commit History

Local baseline checkpoint: 32e0d3e; test additions await final regression/review checkpoint. Sau approval, ghi hash/message/verification cho logical commit. Không commit trực tiếp shared branch; verification không đổi source chỉ cần evidence update.
