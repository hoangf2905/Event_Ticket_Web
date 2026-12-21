const API_BASE_URL = (
    import.meta.env.VITE_API_BASE_URL ?? "http://localhost:5248/api"
).replace(/\/$/, "");

export const API_ORIGIN = API_BASE_URL.replace(/\/api$/i, "");

export function resolveMediaUrl(url?: string | null): string | undefined {
    if (!url || !url.trim()) return undefined;
    if (/^(https?:|blob:|data:)/i.test(url)) {
        return url;
    }
    return `${API_ORIGIN}${url.startsWith("/") ? "" : "/"}${url}`;
}

let accessToken: string | null = null;
let refreshToken: string | null = null;

type TokenRefreshListener = (accessToken: string, refreshToken: string) => void;
type AuthFailureListener = () => void;
type PasswordChangeRequiredListener = () => void;

let onTokenRefreshListener: TokenRefreshListener | null = null;
let onAuthFailureListener: AuthFailureListener | null = null;
let onPasswordChangeRequiredListener: PasswordChangeRequiredListener | null = null;

export function setAccessToken(token: string | null) {
    accessToken = token;
}

export function setRefreshToken(token: string | null) {
    refreshToken = token;
}

export function getAccessToken(): string | null {
    return accessToken;
}

export function getRefreshToken(): string | null {
    return refreshToken;
}

export function setAuthListeners(listeners: {
    onTokenRefresh?: TokenRefreshListener;
    onAuthFailure?: AuthFailureListener;
    /** Tài khoản còn dùng mật khẩu tạm: server chặn mọi API khác (UC01 luồng 6C). */
    onPasswordChangeRequired?: PasswordChangeRequiredListener;
}) {
    if (listeners.onTokenRefresh) onTokenRefreshListener = listeners.onTokenRefresh;
    if (listeners.onAuthFailure) onAuthFailureListener = listeners.onAuthFailure;
    if (listeners.onPasswordChangeRequired) {
        onPasswordChangeRequiredListener = listeners.onPasswordChangeRequired;
    }
}

export class ApiError extends Error {
    status: number;
    /** Mã lỗi server ({ error: { code } }), nếu có. */
    code?: string;
    /** Thân phản hồi lỗi đã parse, cho trang cần thêm trường (vd. soát vé). */
    body?: unknown;

    constructor(message: string, status: number, code?: string, body?: unknown) {
        super(message);
        this.name = "ApiError";
        this.status = status;
        this.code = code;
        this.body = body;
    }
}

export interface CustomRequestInit extends RequestInit {
    _isRetry?: boolean;
}

// Singleton promise mutex to ensure only ONE refresh request is in flight at any given time.
let refreshTokenPromise: Promise<string | null> | null = null;

/**
 * Đổi refresh token lấy access token mới. Dùng khi vai trò vừa thay đổi
 * (vd. yêu cầu làm Ban tổ chức được duyệt, UC22 bước 6) để nhận quyền mới
 * mà không phải đăng nhập lại. Trả null nếu không làm mới được.
 */
export async function refreshAccessToken(): Promise<string | null> {
    if (refreshTokenPromise) {
        return refreshTokenPromise;
    }

    refreshTokenPromise = (async () => {
        try {
            if (!refreshToken) {
                return null;
            }

            const response = await fetch(`${API_BASE_URL}/auth/refresh-token`, {
                method: "POST",
                headers: {
                    "Content-Type": "application/json",
                },
                body: JSON.stringify({ refreshToken }),
            });

            if (!response.ok) {
                return null;
            }

            const data = (await response.json()) as {
                accessToken?: string;
                refreshToken?: string;
            };

            if (data?.accessToken && data?.refreshToken) {
                accessToken = data.accessToken;
                refreshToken = data.refreshToken;
                onTokenRefreshListener?.(data.accessToken, data.refreshToken);
                return data.accessToken;
            }

            return null;
        } catch {
            return null;
        } finally {
            refreshTokenPromise = null;
        }
    })();

    return refreshTokenPromise;
}

export interface ApiResponse<T> {
    data: T;
    headers: Headers;
}

export async function apiWithHeaders<T>(
    path: string,
    options: CustomRequestInit = {},
): Promise<ApiResponse<T>> {
    const headers = new Headers(options.headers);

    if (options.body !== undefined && !(options.body instanceof FormData)) {
        headers.set("Content-Type", "application/json");
    }

    if (accessToken) {
        headers.set("Authorization", `Bearer ${accessToken}`);
    }

    let response: Response;

    try {
        response = await fetch(`${API_BASE_URL}${path}`, {
            ...options,
            headers,
        });
    } catch {
        throw new ApiError(
            "Không kết nối được API. Kiểm tra BE, địa chỉ API, HTTPS và CORS.",
            0,
        );
    }

    // Handle 401 Unauthorized with automatic refresh token rotation
    if (response.status === 401) {
        const isAuthEndpoint =
            path.includes("/auth/login") ||
            path.includes("/auth/refresh-token") ||
            path.includes("/auth/register");

        if (!isAuthEndpoint && !options._isRetry && refreshToken) {
            const newAccessToken = await refreshAccessToken();
            if (newAccessToken) {
                const retryHeaders = new Headers(options.headers);
                if (options.body !== undefined && !(options.body instanceof FormData)) {
                    retryHeaders.set("Content-Type", "application/json");
                }
                retryHeaders.set("Authorization", `Bearer ${newAccessToken}`);

                return apiWithHeaders<T>(path, {
                    ...options,
                    headers: retryHeaders,
                    _isRetry: true,
                });
            } else {
                // Refresh token expired or revoked - clear tokens and inform listeners
                accessToken = null;
                refreshToken = null;
                onAuthFailureListener?.();
            }
        }
    }

    const text = await response.text();
    let data: unknown = null;

    if (text) {
        try {
            data = JSON.parse(text);
        } catch {
            data = null;
        }
    }

    if (!response.ok) {
        const body = data as {
            message?: string;
            title?: string;
            errors?: string[] | Record<string, string[]>;
            error?: { code?: string };
        } | null;

        if (response.status === 403 && body?.error?.code === "PASSWORD_CHANGE_REQUIRED") {
            onPasswordChangeRequiredListener?.();
        }

        const errors = Array.isArray(body?.errors)
            ? body.errors
            : body?.errors
                ? Object.values(body.errors).flat()
                : [];

        const codeMessages: Record<string, string> = {
            INVENTORY_INSUFFICIENT: "Số lượng vé còn lại không đủ.",
            QUANTITY_LIMIT_EXCEEDED: "Số lượng vé vượt quá giới hạn tối đa cho mỗi đơn.",
            TICKET_TYPE_NOT_ON_SALE: "Hạng vé này hiện không trong thời gian mở bán.",
            EVENT_NOT_SALEABLE: "Sự kiện hiện chưa mở bán vé.",
            RESERVATION_EXPIRED: "Phiên giữ vé đã hết hạn. Vui lòng đặt lại.",
            RESERVATION_CONFIGURATION_MISSING: "Hệ thống chưa cấu hình thời gian giữ vé.",
            ALREADYCREATED: "Đơn hàng cho phiên giữ vé này đã tồn tại.",
            PASSWORD_CHANGE_REQUIRED: "Bạn cần đổi mật khẩu tạm trước khi tiếp tục.",
        };

        const errorCodeMessage = body?.error?.code
            ? codeMessages[body.error.code] ?? `Lỗi hệ thống (${body.error.code}).`
            : undefined;

        const fallback =
            response.status === 401
                ? "Phiên đăng nhập không hợp lệ hoặc đã hết hạn. Hãy đăng nhập lại."
                : `Yêu cầu thất bại (${response.status}).`;

        const message = [
            body?.message ?? body?.title ?? errorCodeMessage,
            ...errors,
        ].filter(Boolean).join("\n");

        throw new ApiError(message || fallback, response.status, body?.error?.code, data);
    }

    return { data: data as T, headers: response.headers };
}

export async function api<T>(
    path: string,
    options: CustomRequestInit = {},
): Promise<T> {
    const { data } = await apiWithHeaders<T>(path, options);
    return data;
}
