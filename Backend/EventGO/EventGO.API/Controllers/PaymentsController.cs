using EventGO.API.Contracts;
using EventGO.API.Extensions;
using EventGO.Application.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

[ApiController]
[ProducesErrorResponseType(typeof(void))]
[Authorize]
[Route("api/payments")]
public sealed class PaymentsController : ControllerBase
{
    private readonly IPaymentService _paymentService;
    private readonly ISePayWebhookService _sePayWebhookService;

    public PaymentsController(
        IPaymentService paymentService,
        ISePayWebhookService sePayWebhookService)
    {
        _paymentService = paymentService;
        _sePayWebhookService = sePayWebhookService;
    }

    /// <summary>
    /// Tạo giao dịch thanh toán qua PaymentGate và trả về QR VietQR + thông tin tài khoản.
    /// </summary>
    [HttpPost("create")]
    [ProducesResponseType(typeof(CreatePaymentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> Create(
        [FromBody] CreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _paymentService.CreatePaymentAsync(userId, request, cancellationToken);
        return result.Error == PaymentOperationError.None
            ? StatusCode(StatusCodes.Status201Created, result.Data)
            : MapError(result);
    }

    /// <summary>
    /// Người dùng xác nhận đã quét mã QR thanh toán xong -> kích hoạt callback từ PaymentGate.
    /// </summary>
    [HttpPost("notify-paid")]
    [ProducesResponseType(typeof(NotifyPaidResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> NotifyPaid(
        [FromBody] NotifyPaidRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _paymentService.NotifyPaidAsync(userId, request, cancellationToken);
        return result.Error == PaymentOperationError.None
            ? Ok(result.Data)
            : MapError(result);
    }

    /// <summary>
    /// Webhook từ PaymentGate Simulator gọi ngược về để xác nhận giao dịch (xác thực X-Signature HMAC-SHA256).
    /// </summary>
    [AllowAnonymous]
    [HttpPost("callback")]
    [ProducesResponseType(typeof(PaymentStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Callback(
        [FromBody] PaymentGateWebhookRequest payload,
        [FromHeader(Name = "X-Signature")] string? signature,
        CancellationToken cancellationToken)
    {
        var result = await _paymentService.HandleWebhookAsync(payload, signature, cancellationToken);
        return result.Error == PaymentOperationError.None
            ? Ok(result.Data)
            : MapError(result);
    }

    /// <summary>
    /// Webhook tiền vào từ SePay (MB Bank, xác thực header Authorization: Apikey &lt;API_KEY&gt;).
    /// </summary>
    [AllowAnonymous]
    [HttpPost("webhooks/sepay")]
    [ProducesResponseType(typeof(SePayWebhookResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(SePayWebhookResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(SePayWebhookResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(SePayWebhookResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SePayWebhook(
        [FromBody] SePayWebhookRequest payload,
        [FromHeader(Name = "Authorization")] string? authorization,
        CancellationToken cancellationToken)
    {
        var result = await _sePayWebhookService.HandleWebhookAsync(
            payload,
            authorization,
            cancellationToken);
        return StatusCode(result.StatusCode, result.Body);
    }

    /// <summary>
    /// Kiểm tra trạng thái thanh toán theo orderId hoặc bookingId (OrderCode) cho frontend polling.
    /// </summary>
    [HttpGet("status/{orderOrBookingId}")]
    [ProducesResponseType(typeof(PaymentStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetStatus(
        string orderOrBookingId,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = await _paymentService.GetStatusAsync(userId, orderOrBookingId, cancellationToken);
        if (result.Error == PaymentOperationError.InvalidRequest)
        {
            return BadRequest(new MessageResponse(result.Message ?? "Mã đơn hàng không hợp lệ."));
        }

        return Ok(result.Data);
    }

    private IActionResult MapError<T>(PaymentOperationResult<T> result)
    {
        var message = result.Message ?? "Không thể xử lý yêu cầu thanh toán.";
        return result.Error switch
        {
            PaymentOperationError.InvalidRequest => BadRequest(new MessageResponse(message)),
            PaymentOperationError.InvalidSignature => Unauthorized(new MessageResponse(message)),
            PaymentOperationError.OrderNotFound or PaymentOperationError.PaymentNotFound =>
                NotFound(new MessageResponse(message)),
            PaymentOperationError.OrderNotPayable or PaymentOperationError.OrderExpired
                or PaymentOperationError.PaymentNotPending or PaymentOperationError.Conflict =>
                Conflict(new MessageResponse(message)),
            PaymentOperationError.EventNotSaleable => UnprocessableEntity(new MessageResponse(message)),
            PaymentOperationError.GatewayUnavailable or PaymentOperationError.GatewayRejected =>
                StatusCode(StatusCodes.Status502BadGateway, new MessageResponse(message)),
            _ => StatusCode(StatusCodes.Status500InternalServerError, new MessageResponse(message))
        };
    }
}
