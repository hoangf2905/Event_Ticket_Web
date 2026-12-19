"""
PaymentGate Simulator — Entry point.
Khởi động:
    cd Backend/PaymentGate
    python -m uvicorn main:app --host 0.0.0.0 --port 8001 --reload
API docs: http://localhost:8001/docs
"""

from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware
from router import router

app = FastAPI(
    title="EventGO PaymentGate Simulator",
    description="Giả lập cổng thanh toán (VNPay/MoMo/VietQR). HMAC-SHA256 + Webhook",
    version="1.0.0",
)

app.add_middleware(
    CORSMiddleware,
    allow_origins=[
        "http://localhost:5248",
        "http://127.0.0.1:5248",
        "https://localhost:7166",
        "http://localhost:5173",
        "http://127.0.0.1:5173",
    ],
    allow_methods=["*"],
    allow_headers=["*"],
)

app.include_router(router)


@app.get("/health", tags=["Health"])
async def health():
    return {"service": "PaymentGate Simulator", "status": "ok"}
