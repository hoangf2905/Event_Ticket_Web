"""
Cấu hình cho PaymentGate Simulator (EventGO).
- PAYMENTGATE_SECRET: khóa HMAC-SHA256 dùng chung với EventGO.API.
- MAIN_BACKEND_CALLBACK_URL: URL webhook bắn ngược về EventGO.API.
"""

from pydantic_settings import BaseSettings, SettingsConfigDict


class PaymentGateSettings(BaseSettings):
    PAYMENTGATE_SECRET: str = "paymentgate_super_secret_42"
    MAIN_BACKEND_CALLBACK_URL: str = "http://localhost:5248/api/payments/callback"

    BANK_ID: str = "MB"
    BANK_ACCOUNT_NAME: str = "TRINH NGOC HOANG"
    BANK_ACCOUNT_NUMBER: str = "0353910608"

    model_config = SettingsConfigDict(
        env_file=".env",
        env_file_encoding="utf-8",
        extra="ignore",
    )


settings = PaymentGateSettings()
