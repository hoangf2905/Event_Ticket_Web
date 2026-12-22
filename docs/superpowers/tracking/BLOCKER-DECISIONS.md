# Q02–Q08 — thông tin cần chốt và phương án đề xuất

**PROPOSED — chưa được phê duyệt nghiệp vụ.** Tài liệu này trả lời yêu cầu liệt kê blocker và đề xuất cách gỡ; không sửa spec gốc và không tự áp dụng các giá trị dưới đây vào code. Người dùng có thể cung cấp FR/BR/UC gốc, hoặc chấp thuận/sửa từng Q để trở thành quyết định của task tương ứng.

## Q02 — thời hạn giữ vé và lịch nhả vé

**Task chặn:** TASK-009.01; dependency chính sách của TICKET-011/023.

**Hiện trạng:** ReservationOptions không có default Duration/SweepInterval. Test fixtures dùng các giá trị khác nhau, không phải chính sách đã được giao.

**Cần cung cấp:** thời hạn hold, sweep interval, có gia hạn/grace period không, và admission rule khi request/payment đang chờ lock mà hold hết hạn.

**Đề xuất:** hold 10 phút tính từ server tạo reservation, sweep mỗi 15 giây; không tự gia hạn khi mở lại checkout/tạo order. Hợp lệ khi `now < ExpiresAt`; đúng ExpiresAt là hết hạn. Backend kiểm tra lại hiệu lực tại mutation cuối sau khi chờ lock; frontend chỉ hiển thị countdown. Chu kỳ sweep không phải cam kết reclaim trong đúng 15 giây khi có backlog. Callback muộn đi theo Q04/Q06, không tự cấp vé sau khi inventory đã được nhả.

**Gỡ chặn khi:** xác nhận các giá trị và boundary/grace rule trên, hoặc cung cấp rule thay thế từ spec.

## Q03 — Account Lockout / FR03

**Task chặn:** TASK-025.01/02.

**Hiện trạng:** code đã cấu hình 5 lần sai và 15 phút; test trước đây chủ yếu khóa thủ công, chưa có bộ threshold/expiry theo FR03 được chốt.

**Cần cung cấp:** FR03 hoặc quyết định về thời gian khóa, cách đếm sai, observation window nếu có, reset counter khi đăng nhập thành công/hết khóa/reset-password, và yêu cầu đồng thời.

**Đề xuất:** giữ ngưỡng 5 lần sai liên tiếp và khóa 15 phút đang có; đếm theo tài khoản, qua nhiều request/IP, không dùng số lần 429 làm counter. Chưa thêm rolling observation window: đếm từ lần thành công hoặc mở khóa gần nhất. Đăng nhập thành công/reset-password hợp lệ hoặc bắt đầu chu kỳ mới sau hết khóa đưa counter về 0. Request trong lúc khóa không kéo dài khóa hoặc tăng counter. Test các request đồng thời để tránh mất lượt đếm; không thêm account enumeration qua response. Không sửa rate limiter do thành viên khác sở hữu.

15 phút là đề xuất giữ implementation hiện tại, không phải một thời lượng bắt buộc do OWASP quy định. [OWASP Authentication Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html#account-lockout) phân biệt threshold, observation window và duration, đồng thời yêu cầu cân bằng bảo vệ tài khoản với nguy cơ người khác cố tình khóa tài khoản đó.

**Gỡ chặn khi:** xác nhận duration/counter/window/reset/concurrency rules hoặc gửi FR03. Khi có khác biệt với framework behavior, dùng regression RED trước khi sửa tối thiểu AuthService/config thuộc assigned scope.

## Q04 — hủy đơn / cancellation state machine

**Task chặn:** TASK-013.01/02.

**Hiện trạng:** có hủy Reservation nhưng chưa có hủy Order đồng bộ; Order/Payment có các trạng thái terminal nhưng chưa có contract cho payment đang mở hoặc tiền về sau hủy.

**Cần cung cấp:** các trạng thái được hủy, ai hủy, response khi retry/expired/paid, và ai ghi nhận/xử lý callback tới sau hủy.

**Đề xuất:** chủ đơn chỉ hủy PendingPayment đang còn hạn; Paid chuyển qua refund, không qua cancel. Hủy và nhả Reservation/inventory trong một transaction; retry đơn đã Cancelled trả kết quả idempotent, không nhả vé lần hai. Paid/Expired hoặc trạng thái không hợp lệ trả conflict theo API contract đã chốt. Không giả định cancel đơn đã hủy được chuyển khoản đang diễn ra ngoài hệ thống. Tiền về sau hủy không cấp vé: ghi nhận tiền đã nhận để đối soát/cần hoàn theo Q06, không bỏ callback hoặc báo đã hoàn khi chưa có bằng chứng. Phần callback cần contract/phạm vi của Payment owner.

**Gỡ chặn khi:** đồng ý state/response matrix và cơ chế xử lý tiền đến muộn; xác nhận chủ module Payment và phạm vi hook được sửa nếu cần.

## Q05 — voucher / FR24

**Task chặn:** TASK-015.01/02, TASK-016.01/02/03 và purchase integration của 022.

**Hiện trạng:** chưa có Voucher model/usage lifecycle; order hiện tính tổng từ giá snapshot giữ vé. Page yêu cầu percentage/fixed, thời hạn/limit nhưng chưa định nghĩa các chính sách còn lại.

**Cần cung cấp:** FR24 hoặc chốt scope voucher, currency/rounding/cap, điều kiện áp dụng, stacking/per-user limits nếu có, thời điểm giữ/tiêu/nhả lượt, free orders và refund interaction.

**Đề xuất phase đầu:** voucher theo event; code trim + uppercase và unique trong event; VND, giảm percentage `0 < percent <= 100` hoặc fixed amount dương. Một order tối đa một voucher; chưa thêm minimum spend, stacking hoặc per-user limit nếu không có FR yêu cầu. Khoảng hiệu lực `[StartsAt, EndsAt)`.

Với subtotal S tính hoàn toàn từ snapshot Backend: percentage discount = `min(S, Round(S × percent / 100, 0, AwayFromZero))`; fixed discount = `min(S, fixedAmount)`; total = `S − discount`. Tổng không âm. Ví dụ S=100005 đồng, giảm 10% thì discount=10001 đồng và total=90004 đồng. Đây là rounding đề xuất cho VND, cần chốt nếu sản phẩm hỗ trợ tiền tệ khác.

Giữ quota voucher khi tạo order; tiêu lượt khi payment hoàn tất; cancel/expire nhả quota chưa tiêu đúng một lần. Tổng quota đang giữ + đã dùng không vượt UsageLimit khi concurrent. Retry cùng order không chiếm thêm lượt. Order giá 0 vẫn đi qua completion/idempotency hiện hữu. Sau thanh toán, refund không tự khôi phục lượt voucher. Lưu pricing snapshot để thay voucher sau này không đổi đơn cũ.

**Gỡ chặn khi:** phê duyệt hoặc sửa từng rule trên; cung cấp spec nếu có minimum spend/cap/per-user/stacking khác. Hook Payment/Worker chỉ sửa đúng phần được phép.

## Q06 — yêu cầu/duyệt hoàn vé / FR36, FR41

**Task chặn:** TASK-017.01/02, TASK-018.01/02; dependency của cancellation/revenue.

**Hiện trạng:** chưa có refund request/settlement model. Ticket hiện chỉ có Valid/Used/Cancelled; Order/Payment có Refunded nhưng chưa có partial-refund ledger.

**Cần cung cấp:** eligibility/cutoff, Used tickets, hoàn theo vé hay toàn đơn, mức hoàn sau voucher/phí, người duyệt, ai xác nhận tiền đã hoàn, restock và allocation discount.

**Đề xuất:** khách gửi cho từng vé hoặc nhóm vé thuộc mình, chưa Used; yêu cầu trước giờ bắt đầu ít nhất 24 giờ. Hoàn toàn bộ số tiền thực trả của từng vé được chọn, chưa hỗ trợ hoàn một phần giá trị trong cùng một vé. Voucher được phân bổ tỷ lệ trên vé; rounding chênh lệch được phân bổ ổn định để tổng tiền refund không vượt số thực trả. BTC Owner/Manager đúng event hoặc PlatformAdmin được duyệt/từ chối.

Tách Pending → Approved/Rejected khỏi Settled (đã chi hoàn). Sau Approved, vé không được check-in; chỉ đánh tiền Refunded/Settled khi Admin xác nhận hoàn thủ công hoặc adapter có xác nhận hợp lệ. Không xây cổng refund thực trong scope này. Mọi retry/approve đồng thời chỉ có một quyết định/một khoản hoàn hợp lệ. Restock đúng một lần nếu event vẫn mở bán và vé đã vô hiệu; event đã hủy không trở lại mở bán. Chưa xác nhận số 24 giờ/fee/settlement thì không tự áp dụng.

**Gỡ chặn khi:** chốt cutoff, phạm vi hoàn, số tiền/fees/discount allocation, decision-vs-settlement và restock; xác nhận có cần thao tác xác nhận hoàn thủ công trong refund API hay không.

## Q07 — hủy event có sales / FR21 và quyền sửa

**Task chặn:** TASK-019.01/02; callback/cancellation integration liên quan Q04/Q06.

**Hiện trạng:** EventService.CancelAsync và events.md chủ ý chặn khi có vé giữ/bán vì refund chưa tồn tại. TICKET-019 yêu cầu xử lý chính trường hợp này, nên phải thống nhất spec và hook với nhóm.

**Cần cung cấp:** FR21, người phụ trách Event/Ticket/Payment và quyền sửa cụ thể; các rule xử lý active holds, vé đã bán/đã Used và callback đang chờ.

**Đề xuất:** giữ nguyên luồng lifecycle của Event, chỉ thêm cancellation hook: đóng event, hủy active holds, vô hiệu vé liên quan và tạo refund-needed cho số tiền cần hoàn theo Q06. Xử lý idempotent; event chỉ được phản hồi cancellation thành công khi dữ liệu đồng bộ theo transaction/recovery contract đã chốt. Không đánh mọi order thành Refunded ngay khi mới tạo refund-needed.

Phạm vi xin phép tối thiểu để chốt thiết kế: chỉnh đúng hook/guard `CancelAsync` trong `Backend/EventGO/EventGO.Infrastructure/Events/EventService.cs`, contract liên quan trong `EventGO.Application/Events/EventContracts.cs` nếu cần, và các cancellation assertions trong `EventGO.Tests/EventLifecycleApiTests.cs`. Handler/refund models/tests mới thuộc assigned tasks. Chỉ xin mở rộng sang `EventGO.Infrastructure/Payments/PaymentService.cs`/`PaymentCompletionService.cs` nếu callback contract thực sự cần sửa; phải chỉ rõ thay đổi trước, không coi quyền sửa hook Event là quyền sửa cả Payment/Ticket module.

**Gỡ chặn khi:** FR21 và Q06 được chốt; user/owner cho phép đúng file và phần thay đổi cần thiết. Có thể để owner tự thêm hook nếu không muốn sửa trực tiếp.

## Q08 — thống kê vé và doanh thu / FR62, FR63

**Task chặn:** TASK-020.01/02, TASK-021.01/02, phần metric của TASK-024.02.

**Cần cung cấp:** định nghĩa sold/void/refunded/used, gross/net, ngày ghi nhận/timezone, currencies, permissions, xử lý pending refunds/late money và zero-sales.

**Đề xuất:** báo riêng số vé đã phát hành từ sale hợp lệ, Used, vô hiệu và hoàn; net sold = tổng vé bán hợp lệ trừ số vé đã vô hiệu, đếm distinct ticket để tránh trừ hai lần khi vừa hủy event vừa refund. Check-in không làm giảm số vé đã bán. Không dùng SoldQuantity đơn lẻ làm số liệu lịch sử.

Với order được chấp nhận thanh toán, kể cả sau đó hoàn: gross sales = tổng giá snapshot trước voucher; collected revenue = gross sales − discount; refunds paid = tổng tiền refund đã Settled; net revenue = collected revenue − refunds paid. Approval/refund-needed chưa chi tiền được báo thành khoản chờ hoàn riêng, chưa trừ như đã chi. Mỗi order/payment/refund được tính đúng một lần; các payment attempts không tạo sale trùng. Tiền về muộn cho order đã hủy/hết hạn là khoản cần đối soát/cần hoàn, không ghi sale revenue. Không cộng các currency khác nhau thành một tổng.

Lưu timestamp UTC, nhận filter timezone Asia/Ho_Chi_Minh cho giao diện; sale theo PaidAt, refund theo SettledAt. BTC Owner/Manager chỉ event của tổ chức mình; PlatformAdmin theo contract riêng được chốt; event không có sales trả số 0. Nếu filter theo kỳ, report collected/refunded theo thời điểm phát sinh trong kỳ; không ngầm lấy cohort ngày tạo order.

**Gỡ chặn khi:** xác nhận metric và permission/time/currency matrix, đặc biệt period-vs-cohort và tiền hoàn đã chi hay mới được duyệt.

## Cách trả lời để tiếp tục

Có thể gửi FR/BR/UC gốc hoặc trả lời từng dòng `Q02: đồng ý/sửa ...` đến `Q08: đồng ý/sửa ...`. Q07 cần ghi riêng phạm vi file/owner được phép sửa. Chấp thuận Git push/merge và quy tắc tên nhánh không thay thế approval các business rules trong tài liệu này.
