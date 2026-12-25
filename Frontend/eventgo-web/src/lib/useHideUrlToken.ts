import { useEffect } from "react";

/**
 * OWASP: trang nhận token qua liên kết email (đặt lại mật khẩu, xác nhận email)
 * không gửi Referer và xóa token khỏi thanh địa chỉ/lịch sử ngay khi đọc xong.
 */
export function useHideUrlToken() {
  useEffect(() => {
    const meta = document.createElement("meta");
    meta.name = "referrer";
    meta.content = "no-referrer";
    document.head.appendChild(meta);
    if (window.location.search) {
      window.history.replaceState(
        window.history.state,
        "",
        window.location.pathname,
      );
    }
    return () => meta.remove();
  }, []);
}
