from pydantic import BaseModel, Field


class CreatePaymentRequest(BaseModel):
    booking_id: str = Field(..., min_length=1, description="Mã đơn hàng / đặt chỗ duy nhất")
    amount: int = Field(..., gt=0, description="Số tiền (VNĐ), phải > 0")
    timestamp: int = Field(..., description="Unix timestamp (giây)")


class CallbackTriggerRequest(BaseModel):
    build_id: str = Field(..., min_length=1, description="ID giao dịch tại PaymentGate")


class CreatePaymentResponse(BaseModel):
    build_id: str
    bank_id: str
    account_name: str
    account_number: str
    message: str = "Giao dịch được tạo thành công"


class WebhookPayload(BaseModel):
    build_id: str
    booking_id: str
    amount: int
    status: str = "SUCCESS"
    timestamp: int
