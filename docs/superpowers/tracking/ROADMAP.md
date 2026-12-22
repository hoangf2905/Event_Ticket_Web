# EventGO — Roadmap và tiến độ

Nguồn: [Page được giao](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57). Audit `main@29a00cc`, 2026-12-22. **APPROVED — execution checkpoint; xem [PROGRESS.md](../../../PROGRESS.md).**

## Kết quả

| Nội dung | Kết quả |
|---|---:|
| Epic | 5 |
| Ticket | 25 |
| Task sau phân rã | 40 |
| DONE | 12 |
| PARTIAL | 4 |
| TODO | 0 |
| BUG | 0 |
| BLOCKED | 9 |
| UNVERIFIED | 0 |

17/40 task đã có execution evidence, 23 task BLOCKED. Ticket totals: 12 DONE, 4 PARTIAL, 9 BLOCKED; riêng 011 giữ PARTIAL vì Q02 dù các test worker đã hoàn tất. 40 task gồm verification, coverage, contract và implementation; không phải 40 tính năng mới.

| Epic | Ticket | Trạng thái | Số task | Checklist |
|---|---|---|---:|---|
| 01 | 001–007 | 7 DONE | 7 | [EPIC-01](EPIC-01.md) |
| 02 | 008–011 | 2 DONE, 2 PARTIAL | 6 | [EPIC-02](EPIC-02.md) |
| 03 | 012–016 | 2 DONE, 3 BLOCKED | 10 | [EPIC-03](EPIC-03.md) |
| 04 | 017–021 | 5 BLOCKED | 10 | [EPIC-04](EPIC-04.md) |
| 05 | 022–025 | 1 DONE, 2 PARTIAL, 1 BLOCKED | 7 | [EPIC-05](EPIC-05.md) |

Mốc gốc trong Page: EPIC-01 01/10–18/10; EPIC-02 19/10–05/11; EPIC-03 06/11–23/11; EPIC-04 24/11–11/12; EPIC-05 12/12–31/12. Giữ làm thông tin kế hoạch được giao; audit này không tự đặt lại deadline hay tuyên bố các mốc trước đã hoàn thành.

Chi tiết code/endpoint/line và bằng chứng lệnh ở [AUDIT](AUDIT.md). Kế hoạch kỹ thuật: [implementation plan](../plans/2026-12-22-eventgo-implementation.md). [BUGS](BUGS.md) phân biệt lỗi đã xác nhận với test gap/risk.

File mới của phiên này: [AGENTS.md](../../../AGENTS.md), ROADMAP.md, [AUDIT.md](AUDIT.md), [BUGS.md](BUGS.md), [EPIC-01.md](EPIC-01.md), [EPIC-02.md](EPIC-02.md), [EPIC-03.md](EPIC-03.md), [EPIC-04.md](EPIC-04.md), [EPIC-05.md](EPIC-05.md) và [implementation plan](../plans/2026-12-22-eventgo-implementation.md). Không ghi đè tài liệu đã có.

## Ưu tiên và dependency

1. Q01/Q09: xác nhận quyền execution, dependencies, SQL test biệt lập và branch không ai giữ. TASK-001.01 là task đầu tiên: chứng minh build/start trước khi thêm code.
2. Kiểm chứng theo thứ tự 001 → 002 → 003 → 004 → 005 → 006 → 007 → 008; reuse existing tests, không viết lại chức năng đã có.
3. Sau Q02: 009 → 010 → 011 → 012 → 014; bổ sung đúng khoảng trống API/concurrency. Cần code change chỉ khi test RED hợp lệ và nằm trong scope.
4. Sau Q03 có thể làm 025 độc lập với vouchers/refunds. Sau Q04 làm 013; sau Q05 làm 015 → 016.
5. Sau Q06/Q07: 017 → 018 → 019; sau Q08: 020 → 021 (chờ 016/018/019 để định nghĩa đầy đủ metric).
6. 022 sau 016 + contract Payment/Ticket test; 023 dựa 009–013; 024 dựa 012 + payment callback. Chỉ phần chứng minh revenue cần 021. Chạy full regression cuối, review, cập nhật evidence rồi commit local theo quyền đã duyệt.

```mermaid
flowchart TD
  Q[Q01/Q09: environment và quyền execution] --> A[001–007: foundation / auth verification]
  A --> B[008–010: ticket types / reservations / SQL]
  H[Q02: hold policy] --> B
  B --> C[011: worker races]
  B --> D[012,014: orders]
  D --> E[Q04 → 013: cancel order]
  D --> F[Q05 → 015–016: voucher / pricing]
  D --> G[Q06 → 017–018: refunds]
  G --> I[Q07 → 019: cancellation integration]
  B --> J[Q08 → 020: sales stats]
  F --> K[021: revenue]
  G --> K
  I --> K
  J --> K
  A --> L[Q03 → 025: lockout coverage]
  F --> M[022: purchase integration]
  C --> N[023: SQL concurrency]
  E --> N
  D --> O[024: callback idempotency]
  K --> O
  M --> R[Regression / review / evidence]
  N --> R
  O --> R
  L --> R
```

Khả năng song song ở cấp ticket: 005/006/007 sau 004; 025 sau policy FR03; 013 và 015 sau order baseline; 020 sau metric contract có thể độc lập refund implementation. Chưa dispatch agents hoặc cho phép sửa song song shared DbContext, OrderService, migrations, DI. Mỗi dòng là khả năng sắp lịch, không phải yêu cầu làm song song hay giao lại phần người khác.

## Gates và kế hoạch branch/PR

- Implementation plan đã được duyệt; Các TASK bị Qxx chặn phải dừng tại gate; kế hoạch sẽ được bổ sung signature/schema/test giá trị nghiệp vụ sau khi có spec. Không dùng fixture thay quyết định của nhóm.
- Current branch: `test/reservation-lifecycle`. Các branch dự kiến sau khi gỡ business gates: `feature/order-cancellation`, `feature/voucher-pricing`, `feature/refund-integration`, `feature/event-statistics`, `test/purchase-concurrency`, `feature/account-lockout`. Không thêm agent prefix/suffix vào branch/commit/PR names.
- Chia logical commit theo task có deliverable độc lập; không commit test-only RED. Có thể gộp verification không đổi code thành evidence update. Mỗi PR tương ứng subsystem sau regression, mặc định draft **chỉ khi user yêu cầu tạo PR**.
- Dùng Git identity hiện có; không implementation commit trực tiếp main. User mới cho phép push/PR/merge phần đã verified nếu normal checks đạt; không force/admin bypass hoặc production deploy.
- Native execution được sử dụng theo dependency; 17 tasks verified, 23 business/spec/ownership-blocked. Production business logic không thay đổi trong tranche đã kiểm chứng.

## Còn bị chặn

User đã duyệt execution toàn kế hoạch; Q01/Q09 đã xử lý bằng branch local và test environment biệt lập. Q02–Q08 chưa có nội dung nghiệp vụ/quyền sửa cụ thể: xem từng task BLOCKED trong PROGRESS.md. Không tự suy ra policy từ approval. Không cần lập kế hoạch lại: tiếp tục đúng task sau khi dependency tương ứng được cung cấp.

Local checkpoints: `32e0d3e` (approved plan + baseline), `0d5fcb9` (31 coverage cases + lifecycle races). Final evidence: Backend338/338, Frontend33/33, builds pass; xem [PROGRESS](../../../PROGRESS.md) để tiếp tục.

Latest publishing preference: current branch `test/reservation-lifecycle`; push/PR/merge of verified tranche authorized subject to normal checks. Future branch names use test/ or feature/ without agent tags. See [Q02–Q08 proposed decisions](BLOCKER-DECISIONS.md); business approval is still pending.
