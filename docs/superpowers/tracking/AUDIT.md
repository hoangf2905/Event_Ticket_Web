# EventGO — Audit 2026-12-22

Nguồn yêu cầu: [Project Planning & Implementation](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57). Snapshot source: `29a00cc`, branch `main`. Đây là audit và kế hoạch nháp, chưa phê duyệt triển khai.

## Phạm vi và bằng chứng Git

- Working tree ban đầu sạch. `git fetch origin` thành công ngoài sandbox; `git rev-list --left-right --count HEAD...origin/main` trả `0 0`.
- `gh pr list --state open --json number,title,headRefName,baseRefName` trả `[]`. Đây chỉ là PR đang mở tại thời điểm kiểm tra, không chứng minh mọi branch đã hoàn tất.
- Có 36 remote branches. `feature/my-orders`, `feature/cancel-event`, `feature/paymentgate-dotnet`, `feature/account-profile-and-password` không có commit ngoài `main`.
- `feature/initial-project-setup`, `feature/auth-account-lifecycle`, `feature/reservation-order-flow`, `feature/reservation-idempotency` lần lượt còn 6/1/2/9 commit ngoài `main`; những commit đã xem thuộc lịch sử tháng 9. Không suy ra công việc đang được giữ chỉ từ số commit vì lịch sử có thể qua squash/history repair. Trước implementation cần đối chiếu patch và xác nhận không ai giữ task.
- Không tìm thấy AGENTS.md/CLAUDE.md/GEMINI.md, `docs/ai`, `docs/superpowers`, `.superpowers/sdd` hoặc `specs/*/tasks.md` trước phiên này. `Backend/docs/project-context` chỉ có `.gitignore`, không có backlog/spec. Root README chỉ 2 byte; README frontend có mô tả cũ rằng không có backend.
- Không thay source, spec cũ, branch hoặc Git identity. Tạo mới AGENTS.md để ghi nhận dự án nhóm/phạm vi theo yêu cầu phiên làm việc.

## Kiến trúc, công nghệ và quy ước

`Backend/EventGO/EventGO.slnx:1` gồm Domain, Application, Infrastructure, API, PaymentGate và Tests. Domain không tham chiếu project khác; Application → Domain; Infrastructure → Application + Domain; API → Application + Infrastructure. Business services hiện nằm trong Infrastructure, dùng Application interfaces/DTO, EF configurations riêng. Không có lý do audit để tái cấu trúc hoặc thêm repository framework.

- .NET target `net10.0`, ASP.NET Core/Identity/EF Core packages `10.0.12`; xUnit v3 `3.2.2`, test SDK `18.0.1`. SDK được lệnh build chọn là `11.0.100`; chưa chứng minh kết quả build target net10.0.
- SQL Server provider, rowversion, check constraints, unique indexes; migration đã có inventory, refresh token, idempotency và các module của nhóm.
- React `19.2.6`, Vite `8.0.13`, TypeScript `5.9.3` theo package.json; axios, Zustand, React Query, Tailwind và các UI packages có sẵn. Không thêm framework.
- C# nullable/implicit usings; async + CancellationToken; DTO records và DataAnnotations. API conventions khác nhau giữa module: auth `message/errors`, reservation/order nested `error.code`, ticket types có `code/message`. Giữ contract từng module, không sửa hàng loạt.
- Authentication dùng live account/security stamp validation; tổ chức được kiểm tra qua `IOrganizationAuthorizer.GetMembershipForEventAsync` (`Application/Authorization/IOrganizationAuthorizer.cs:25`). Các quyết định role toàn hệ thống thuộc thành viên khác.
- Worker hiện có reservation expiration, password reset queue, email outbox và admin bootstrap. Không khởi động ứng dụng với cấu hình thật trong audit.

Đường dẫn rút gọn dưới đây tính từ `Backend/EventGO/`: API = `EventGO.API`, APP = `EventGO.Application`, INF = `EventGO.Infrastructure`, DOM = `EventGO.Domain`, TEST = `EventGO.Tests`.

## Đối chiếu 25 ticket

DONE chỉ dùng khi có đủ bằng chứng đáp ứng toàn ticket. UNVERIFIED nghĩa là code và tests có sẵn nhưng phiên này chưa chạy được; PARTIAL nghĩa là đã thấy khoảng trống cụ thể. BLOCKED ưu tiên khi đặc tả/quyền sở hữu ngăn lập implementation có thể thi hành. Không đồng nhất thiếu chức năng với BUG.

| Ticket | Status | Bằng chứng hiện trạng | Khoảng trống / bước tiếp |
|---|---|---|---|
| 001 | UNVERIFIED | `EventGO.slnx:1`; project references trong từng csproj | Có 4 layer; build/start chưa xác minh vì thiếu assets. TASK-001.01. |
| 002 | UNVERIFIED | `INF/Persistence/EventGoDbContext.cs:9`; `INF/Persistence/Configurations/TicketTypeConfiguration.cs:12`; `TEST/SqlServerReservationProcedureTests.cs:321` | Chưa chạy migration/connect trên SQL Server test; không apply DB phiên này. |
| 003 | UNVERIFIED | `Frontend/eventgo-web/package.json:8`; `src/main.tsx:1` | Có React/Vite; build thất bại thiếu tsc; chưa smoke dev server. 33 helper tests pass không đủ DoD. |
| 004 | UNVERIFIED | `API/Controllers/AuthController.cs:37,63`; `INF/Authentication/AuthService.cs:40,113`; `TEST/AuthenticationApiTests.cs:49,81` | Register/login/validation/role assignment có tests; chưa chạy backend. |
| 005 | UNVERIFIED | `API/Controllers/AuthController.cs:87,210`; `INF/Authentication/AuthService.cs:139,231`; `TEST/AuthenticationApiTests.cs:206` | Me/update allowlist có test; chưa chạy. Avatar/preferences không nằm trong yêu cầu ticket này. |
| 006 | UNVERIFIED | `API/Controllers/AuthController.cs:111,127,162`; `INF/Authentication/PasswordResetService.cs:126,167`; `TEST/PasswordResetApiTests.cs:124,162`; `TEST/SqlServerPasswordResetTests.cs:1` | Change/reset/single-use/session revocation có code/tests. Queue bị thay bằng inline queue trong API factory; không coi test đó là bằng chứng chạy worker/SMTP thật. |
| 007 | UNVERIFIED | `API/Controllers/AuthController.cs:25`; `INF/Authentication/RefreshTokenService.cs:26,37`; `TEST/TokenLifecycleTests.cs:31,66`; `TEST/SqlServerTicketAndTokenTests.cs:27` | Rotation/expiry/stamp có tests; SQL race/migration roundtrip chưa chạy. |
| 008 | UNVERIFIED | `API/Controllers/TicketTypesController.cs:14,23,31,40`; `INF/TicketTypes/TicketTypeService.cs:58,65,67`; `TEST/TicketTypeApiTests.cs:54,113`; `TEST/SqlServerTicketAndTokenTests.cs:60,90` | CRUD/status/giá/inventory guards có tests; chưa có execution evidence. |
| 009 | PARTIAL | `API/Controllers/ReservationsController.cs:20,39,57`; `INF/Reservations/ReservationService.cs:34,120,159`; `TEST/ReservationFlowTests.cs:301,349` | Duration không có default; cần xác nhận giá trị nghiệp vụ. Thiếu suite chuyên biệt API cho ownership/header/expiry, bên cạnh service tests và checkout happy path. |
| 010 | UNVERIFIED | `INF/Persistence/Migrations/20260920105552_AddReservationStoredProcedures.cs:15,35,108,178`; `TEST/SqlServerReservationProcedureTests.cs:21,109,164,194` | 4 procedures có transaction/locking, outer rollback nhiều item; chưa chạy SQL thật. Không viết lại procedures chỉ vì chưa xác minh. |
| 011 | PARTIAL | `INF/Reservations/ReservationExpirationWorker.cs:28`; `INF/Reservations/ReservationService.cs:329`; `TEST/ReservationFlowTests.cs:177`; `TEST/SqlServerReservationProcedureTests.cs:219` | Race expiry/payment hiện là SQLite/test operations; SQL transitions kiểm tra tuần tự. Thiếu race SQL và test lifecycle worker thực. |
| 012 | PARTIAL | `API/Controllers/OrdersController.cs:52`; `INF/Orders/OrderService.cs:26,119`; `INF/Persistence/Configurations/OrderConfiguration.cs:63`; `TEST/ReservationFlowTests.cs:87` | Snapshot/lock/unique reservation đã có; thiếu test create-order ownership/expired/duplicate tại API và concurrent SQL. |
| 013 | BLOCKED | `API/Controllers/OrdersController.cs:20,33,52` chỉ query/create; reservation DELETE ở controller khác | Chưa có cancel-order API/service. Không coi CancelReservation là hủy đơn; cần chốt trạng thái cho phép và callback đang bay (Q04). |
| 014 | UNVERIFIED | `API/Controllers/OrdersController.cs:20,33`; `INF/Orders/OrderService.cs:159,166`; `TEST/OrdersApiTests.cs:34,41` | Có auth, own-list/detail, latest payment và 404 người khác; chưa chạy. |
| 015 | BLOCKED | Không có Voucher entity/DbSet/service/controller trong checkout | Có yêu cầu 2 kiểu giảm giá, thời hạn, usage limit nhưng chưa chốt scope/currency/normalization; cần Q05 trước schema/contract. |
| 016 | BLOCKED | `INF/Orders/OrderService.cs:119` chỉ cộng snapshot; `APP/Orders/OrderContracts.cs:6` chưa có voucher | Thiếu FR24, rounding, điều kiện áp dụng, thời điểm giữ/tiêu usage và release (Q05). |
| 017 | BLOCKED | `DOM/Enums/TicketStatus.cs:3`, `DOM/Enums/OrderStatus.cs:3` chỉ enum; không có RefundRequest | Thiếu FR36/FR41 và chính sách eligibility/cutoff/partial refund (Q06). |
| 018 | BLOCKED | Không có refund approval API/service/history | Phụ thuộc 017, quyền BTC/Admin và ý nghĩa approval so với tiền thực về (Q06). |
| 019 | BLOCKED | `INF/Events/EventService.cs:584,608,613`; `Backend/docs/api/events.md` mục Cancel (UC16) | Hiện chặn cancel khi sold/reserved > 0 vì chưa có refunds. TICKET-019 yêu cầu xử lý vé/đơn khi hủy; cần FR21 và chủ Event/Ticket/Payment thống nhất hook + quyền sửa (Q07). |
| 020 | BLOCKED | TicketTypes có SoldQuantity; không có sales statistics controller/service | Thiếu FR62/FR63: đếm valid/used/cancelled/refunded, thời điểm và permission (Q08). SoldQuantity đơn lẻ không định nghĩa được metric. |
| 021 | BLOCKED | Order.TotalAmount và Payment.Status có sẵn; chưa có revenue API | Thiếu FR62/FR63, gross/net, voucher/refund/late payment/currency (Q08). Không cộng mọi Payment thành doanh thu. |
| 022 | PARTIAL | `TEST/PaymentGateFlowTests.cs:36,76` | API checkout → callback → tickets có test nhưng FakePaymentGatewayClient + test DB operations; không voucher, không browser E2E/real gateway. |
| 023 | PARTIAL | `TEST/SqlServerReservationProcedureTests.cs:164`; `TEST/SqlServerTicketAndTokenTests.cs:60`; `TEST/ReservationFlowTests.cs:231` | Có last-ticket/rollback/idempotent create tests, chưa chạy. Còn thiếu SQL many-users, reserve-release, payment sát expiry với final DB assertions. |
| 024 | PARTIAL | `TEST/ReservationFlowTests.cs:113`; `TEST/SqlServerReservationProcedureTests.cs:41`; `INF/Payments/PaymentCompletionService.cs:30,149` | Sequential repeated completion đã có; chưa có SQL simultaneous HTTP callbacks + full ledger/ticket/inventory assertions. Chưa có revenue API để chứng minh metric. |
| 025 | BLOCKED | `INF/DependencyInjection.cs:73` đặt 5 lần/15 phút; `INF/Authentication/AuthService.cs:126`; `TEST/AuthenticationApiTests.cs:81` | Test đang set lock thủ công, chưa test 4→5→locked→expiry. 5 lần có yêu cầu rõ; 15 phút trong code chưa phải FR03 đã xác nhận (Q03). |

## Kiểm chứng đã thực sự chạy

| Lệnh / kiểm tra | Kết quả và giới hạn |
|---|---|
| `git fetch origin` | Thành công ngoài sandbox. Lần trong sandbox bị chặn ghi FETCH_HEAD; không phải lỗi repo. |
| `gh pr list --state open ...` | Thành công ngoài sandbox, không có PR mở. |
| `graphify update --help` trong và ngoài sandbox | Đều lỗi `uv trampoline failed to canonicalize script path`. Không có graph, không cài lại, không gọi hosted service. Dependency audit dựa trên references/code trực tiếp, không có EXTRACTED/INFERRED graph evidence. |
| `dotnet build Backend/EventGO/EventGO.slnx --no-restore --verbosity quiet` | Lần đầu lỗi registry telemetry do sandbox. Chạy lại với process-local `DOTNET_CLI_TELEMETRY_OPTOUT=1` đi tới build, lỗi NETSDK1004 thiếu `EventGO.API/obj/project.assets.json`. Không restore vì Page chưa cho cài package. Chưa đến compiler nên không kết luận source build lỗi. |
| `npm run build` tại `Frontend/eventgo-web` | Exit 1: `'tsc' is not recognized`. Dependencies chưa sẵn; không kết luận code TypeScript sai. |
| `npm test` tại `Frontend/eventgo-web` | Exit 0, 33 tests pass, 0 fail, 0 skip, Node v24.19.0. Các helper tests về chat/check-in/roles/password reset; không chứng minh 25 backend tickets. |
| Backend test / SQL Server migration / smoke API | Chưa chạy: thiếu assets; SQL tests tự migrate/create/drop DB, không thuộc quyền phiên lập kế hoạch. Không đọc connection string thật hoặc secret. |

Đã đọc package scripts/test factories trước khi chạy. Hai Context7 requests (library rồi docs) dùng thư viện docs chính thức `/dotnet/entityframework.docs`. npx tải CLI tạm theo đúng lệnh Context7 được người dùng yêu cầu; không cài dependencies dự án hoặc công cụ global. Tài liệu [Choosing a testing strategy](https://github.com/dotnet/entityframework.docs/blob/main/entity-framework/core/testing/choosing-a-testing-strategy.md) xác nhận provider SQLite không chứng minh raw SQL/provider-specific behavior của SQL Server. Kế hoạch giữ SQLite cho HTTP/business tests và SQL Server test biệt lập cho stored procedures/locking; không thêm repository abstraction chỉ để test.

## Vấn đề cần xác nhận / gates

| ID | Cần xác nhận | Ticket / tác động |
|---|---|---|
| Q01 | Sau khi duyệt kế hoạch có cho restore NuGet/npm ci và chạy test trên SQL Server local/test biệt lập không? Xác nhận instance không phải staging/production, không gửi secrets vào chat. | 001–014, 022–025; hiện chỉ có frontend helper execution evidence. |
| Q02 | Thời hạn giữ vé và sweep interval chính thức? Code không có default, fixture dùng nhiều giá trị khác nhau. | 009/011/023; không dùng 5/10 phút trong fixture làm spec. |
| Q03 | FR03: khóa bao lâu, reset counter khi login thành công/hết khóa/đổi mật khẩu ra sao; có cần tính đồng thời không? | 025. Có thể giữ 15 phút hiện tại chỉ khi được xác nhận. Không thay rate limiter. |
| Q04 | Cancel order cho chỉ PendingPayment hay cả trạng thái khác, retry trả gì, hết hạn xử lý sao, payment đang mở/tiền về sau hủy ai xử lý? | 013; cần contract với Payment owner, không tự làm refund. |
| Q05 | Cung cấp FR24: voucher event hay organization; chuẩn hóa code, tiền tệ, rounding/cap/minimum, stacking, per-user limit nếu có, thời điểm claim/consume/release, free order và cancel/expire. Không mặc định có các điều kiện chưa được yêu cầu. | 015/016/021/022. |
| Q06 | Cung cấp FR36/FR41: cutoff, vé Used, partial/full, ai duyệt, approval vs đã trả tiền, reject/retry, inventory có restock không, phân bổ discount cho từng vé. | 017/018/019/021. Không gọi cổng hoàn tiền thực. |
| Q07 | Cung cấp FR21 và chấp thuận contract/sửa chính xác file của chủ Event/Ticket/Payment để cho phép cancellation cascade. | 019. Tạm chặn ở guard hiện hành, không ghi đè module nhóm. |
| Q08 | Cung cấp FR62/FR63: sold count và revenue gross/net; voucher/refund/used/void/late payment, date range/timezone, currency, permission, event không có sales trả gì. | 020/021/024. |
| Q09 | Khi sang execution: ai đang giữ các task/branch lịch sử, nhánh gốc và quyền tạo branch? Đề xuất `codex/` bên ROADMAP, chưa tạo. | Tránh làm trùng hoặc commit lên main. |

Không sửa spec để tự giải quyết các câu hỏi. Đưa câu trả lời có thẩm quyền vào tài liệu task/plan; nếu cần đổi spec, chủ spec phải cung cấp bản được duyệt trước implementation.

## Rủi ro và phân loại lỗi

- Chưa có BUG nghiệp vụ được chứng minh bằng execution trong phiên này; xem [BUGS.md](BUGS.md). Không biến environment failure thành product bug.
- `Backend/docs/api/events.md` đã ghi nhận race giữa đọc Event.Status và inventory lock khi reserve/cancel. Đây là rủi ro đã được tài liệu thừa nhận, cần SQL reproducer ở TASK-023.01; chưa tự báo đã tái hiện.
- Order create đọc expiry trước khi chờ lock; payment cũng chụp `now` trước transaction. Cần boundary/race test, không tự kết luận sai khi chưa có policy và reproducer.
- Reservation expiry/cancel procedures chỉ cập nhật Reservation/inventory; enum Order.Expired/Cancelled không tạo thành luồng order cancellation. Cần kiểm tra contract 013, không mở rộng 011 tự động.
- Worker tắt khi SweepInterval <= 0; ExpireDueAsync xử lý tối đa 100/lượt và chưa có worker lifecycle tests. Không suy ra worker đang chạy trong môi trường thật.
- PaymentCompletionService có sequential idempotency + re-read khi converted; chưa chứng minh concurrent callback và metric revenue. Fake gateway không thay thế executable PaymentGate.
- Schema TicketStatus chỉ Valid/Used/Cancelled, Order/Payment có Refunded nhưng chưa model refund request/partial amounts. Không thêm status/sửa constraint trước khi chốt FR và quyền sở hữu.

## Kiểm tra bộ tài liệu

Đã chạy kiểm tra cấu trúc Markdown bằng Python: đủ 25 ticket, 40 task ID duy nhất trong plan khớp 40 checklist items của Epic; đủ 10 mục bắt buộc mỗi ticket; local Markdown links tồn tại; code fences cân bằng; không có thay đổi tracked source. Đây chỉ là verification của tài liệu. Task implementation vẫn chưa chạy; chưa có local commit hay thay đổi DB.

## Execution update (initial audit above is historical)

User approved autonomous execution. Current branch codex/eventgo-verification; baseline documentation/evidence committed locally as 32e0d3e. Dependency restore and both builds succeeded; frontend 33/33 + dev smoke200; baseline non-SQL296/296, foundation21/21 and relevant SQL7/7 pass. New coverage scopes HTTP15/15, worker/order5/5, SQL10/10 pass. Final full-suite regression PASS 338/338 with 0 skipped, including real SQL; frontend final build/tests 33/33 pass. Independent review Important coverage finding was addressed by an additional real SQL U-lock contention test (1/1 pass), then the full suite was rerun. One minor deterministic SQL service rollback/retry test remains deferred.

SQL target was confirmed local SQL Express with integrated authentication and permission to create databases; all SQL mutations are through existing GUID-catalog test helpers, not application DBs. A new PR #45 (Admin order lookup) belongs to another member; no changes made to that module. Q02–Q08 remain unresolved; see root PROGRESS.md for each blocked task. No product business logic, package versions, historical migrations or other members implementation was changed.

Existing restore/build warnings NU1902/NU1903 and test analyzer warnings are retained and reported, not suppressed. Upgrading dependency versions is outside this plan and requires a scoped follow-up; no cryptographic analysis was performed.
