# EventGO — Bug ledger

Audit source: `29a00cc`, 2026-12-22. Chưa có BUG-xxx được xác nhận bằng reproducer trong phạm vi phiên này.

| Loại | Ghi nhận | Xử lý |
|---|---|---|
| Environment | Thiếu NuGet assets và frontend tsc | Q01; không cài dependencies trong planning. |
| Tooling | Graphify uv trampoline không khởi chạy | Ghi giới hạn audit, không sửa global tooling. |
| Spec conflict / dependency | Cancel-event guard chặn sold/reserved nhưng TICKET-019 cần cascade | Q07, BLOCKED; không tự sửa Event owner. |
| Test gap / risk | Reserve/cancel race tài liệu đã ghi; SQL callback/worker race chưa có execution evidence | TASK-011.01, TASK-023.01, TASK-024.01; chỉ tạo BUG khi test có assertion tái hiện. |

Khi xác nhận lỗi, tạo mục `BUG-001` kế tiếp gồm: ticket gốc; spec/AC bị vi phạm; seed và request tối thiểu; command; expected/actual; assertion và DB hậu kiểm; file/line gây lỗi; owner; trạng thái; task sửa đã được duyệt. Nếu file thuộc thành viên khác, báo user và chờ chấp thuận đúng phần trước khi sửa.
