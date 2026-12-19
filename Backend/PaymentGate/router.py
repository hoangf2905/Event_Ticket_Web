"""
PaymentGate Simulator — Router chính.
  POST /api/paymentgate/createbuildpayment
      - Xác thực HMAC-SHA256 + timestamp <= 5 phút
      - Trả thông tin tài khoản ảo + build_id
  POST /api/paymentgate/callback
      - Kích hoạt bởi EventGO.API khi user báo "đã thanh toán"
      - Sinh chữ ký mới -> HTTP POST Webhook ngược về EventGO.API
"""

import hashlib
import hmac
import logging
import time
import uuid
import httpx
from fastapi import APIRouter, Header, HTTPException, status
from config import settings
from schemas import (
    CallbackTriggerRequest,
    CreatePaymentRequest,
    CreatePaymentResponse,
    WebhookPayload,
)

logger = logging.getLogger("paymentgate")
router = APIRouter(prefix="/api/paymentgate", tags=["paymentgate"])

_transactions: dict[str, dict] = {}


def _sign(data: str, secret: str) -> str:
    return hmac.new(
        key=secret.encode("utf-8"),
        msg=data.encode("utf-8"),
        digestmod=hashlib.sha256,
    ).hexdigest()


def _verify_request_signature(
    booking_id: str,
    amount: int,
    timestamp: int,
    received_sig: str,
    secret: str,
) -> bool:
    expected = _sign(f"{booking_id}|{amount}|{timestamp}", secret)
    return hmac.compare_digest(expected, received_sig.lower())


@router.post(
    "/createbuildpayment",
    response_model=CreatePaymentResponse,
    status_code=status.HTTP_201_CREATED,
)
async def create_build_payment(
    payload: CreatePaymentRequest,
    x_signature: str = Header(..., alias="X-Signature"),
):
    if abs(int(time.time()) - payload.timestamp) > 300:
        raise HTTPException(400, detail="Timestamp hết hạn (quá 5 phút).")

    if not _verify_request_signature(
        payload.booking_id,
        payload.amount,
        payload.timestamp,
        x_signature,
        settings.PAYMENTGATE_SECRET,
    ):
        logger.warning("Chữ ký không hợp lệ, booking_id=%s", payload.booking_id)
        raise HTTPException(401, detail="Chữ ký HMAC-SHA256 không hợp lệ")

    build_id = f"PG-{uuid.uuid4().hex[:12].upper()}"
    _transactions[build_id] = {
        "booking_id": payload.booking_id,
        "amount": payload.amount,
        "created_at": int(time.time()),
    }
    logger.info("Tạo giao dịch: build_id=%s booking_id=%s", build_id, payload.booking_id)
    return CreatePaymentResponse(
        build_id=build_id,
        bank_id=settings.BANK_ID,
        account_name=settings.BANK_ACCOUNT_NAME,
        account_number=settings.BANK_ACCOUNT_NUMBER,
    )


@router.post("/callback", status_code=status.HTTP_200_OK)
async def trigger_callback(payload: CallbackTriggerRequest):
    tx = _transactions.get(payload.build_id)
    if not tx:
        raise HTTPException(404, detail=f"build_id '{payload.build_id}' không tồn tại")

    ts_now = int(time.time())
    webhook_body = WebhookPayload(
        build_id=payload.build_id,
        booking_id=tx["booking_id"],
        amount=tx["amount"],
        status="SUCCESS",
        timestamp=ts_now,
    )
    sig_data = (
        f"{webhook_body.build_id}|{webhook_body.booking_id}|"
        f"{webhook_body.amount}|{webhook_body.status}|{webhook_body.timestamp}"
    )
    signature = _sign(sig_data, settings.PAYMENTGATE_SECRET)

    try:
        async with httpx.AsyncClient(timeout=10, follow_redirects=True) as client:
            resp = await client.post(
                settings.MAIN_BACKEND_CALLBACK_URL,
                json=webhook_body.model_dump(),
                headers={"X-Signature": signature},
            )
            resp.raise_for_status()
            logger.info("Webhook gửi thành công -> HTTP %d", resp.status_code)
    except httpx.HTTPError as exc:
        logger.error("Webhook thất bại: %s", exc)
        raise HTTPException(502, detail=f"Không thể bắn Webhook: {exc}")

    return {"message": "Đã kích hoạt Webhook thành công", "build_id": payload.build_id}
