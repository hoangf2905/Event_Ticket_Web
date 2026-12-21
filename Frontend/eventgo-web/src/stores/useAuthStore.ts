import { create } from "zustand";
import { User } from "../types";
import {
  setAccessToken,
  setRefreshToken,
  setAuthListeners,
} from "../services/api";
import { getCurrentUser } from "../services/authService";
import { CHANGE_PASSWORD_PATH, syncRoleFromServer } from "../lib/roles";

interface AuthState {
  user: User | null;
  token: string | null;
  refreshToken: string | null;
  isAuthenticated: boolean;
  login: (user: User, token: string, refreshToken?: string) => void;
  setTokens: (token: string, refreshToken?: string) => void;
  updateUser: (updates: Partial<User>) => void;
  logout: () => void;
}

const TOKEN_KEY = "eventgo_access_token";
const REFRESH_TOKEN_KEY = "eventgo_refresh_token";
const USER_KEY = "eventgo_user";

const getSavedToken = (): string | null => {
  return localStorage.getItem(TOKEN_KEY);
};

const getSavedRefreshToken = (): string | null => {
  return localStorage.getItem(REFRESH_TOKEN_KEY);
};

const getSavedUser = (): User | null => {
  const data = localStorage.getItem(USER_KEY);
  if (!data) return null;
  try {
    return JSON.parse(data) as User;
  } catch {
    return null;
  }
};

const initialToken = getSavedToken();
const initialRefreshToken = getSavedRefreshToken();
const initialUser = getSavedUser();

if (initialToken) {
  setAccessToken(initialToken);
}
if (initialRefreshToken) {
  setRefreshToken(initialRefreshToken);
}

export const useAuthStore = create<AuthState>((set) => {
  // Listen for automatic token refresh or auth failure events from api.ts
  setAuthListeners({
    onTokenRefresh: (newAccessToken, newRefreshToken) => {
      localStorage.setItem(TOKEN_KEY, newAccessToken);
      localStorage.setItem(REFRESH_TOKEN_KEY, newRefreshToken);
      set({ token: newAccessToken, refreshToken: newRefreshToken });
      void syncSavedRole();
    },
    onAuthFailure: () => {
      localStorage.removeItem(TOKEN_KEY);
      localStorage.removeItem(REFRESH_TOKEN_KEY);
      localStorage.removeItem(USER_KEY);
      set({ user: null, token: null, refreshToken: null, isAuthenticated: false });
    },
    onPasswordChangeRequired: () => {
      // Server chặn mọi API tới khi đổi mật khẩu tạm: đưa người dùng sang trang đổi.
      useAuthStore.getState().updateUser({ mustChangePassword: true });
      if (window.location.pathname !== CHANGE_PASSWORD_PATH) {
        window.location.assign(CHANGE_PASSWORD_PATH);
      }
    },
  });

  return {
    user: initialUser,
    token: initialToken,
    refreshToken: initialRefreshToken,
    isAuthenticated: Boolean(initialToken && initialUser),

    login: (user: User, token: string, refreshToken?: string) => {
      localStorage.setItem(TOKEN_KEY, token);
      setAccessToken(token);

      if (refreshToken) {
        localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
        setRefreshToken(refreshToken);
      } else {
        localStorage.removeItem(REFRESH_TOKEN_KEY);
        setRefreshToken(null);
      }

      localStorage.setItem(USER_KEY, JSON.stringify(user));
      set({
        user,
        token,
        refreshToken: refreshToken ?? null,
        isAuthenticated: true,
      });
    },

    setTokens: (token: string, refreshToken?: string) => {
      localStorage.setItem(TOKEN_KEY, token);
      setAccessToken(token);

      if (refreshToken) {
        localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
        setRefreshToken(refreshToken);
        set({ token, refreshToken });
      } else {
        set({ token });
      }
    },

    updateUser: (updates: Partial<User>) => {
      set((state) => {
        if (!state.user) return state;
        const updatedUser: User = { ...state.user, ...updates };
        localStorage.setItem(USER_KEY, JSON.stringify(updatedUser));
        return { user: updatedUser };
      });
    },

    logout: () => {
      localStorage.removeItem(TOKEN_KEY);
      localStorage.removeItem(REFRESH_TOKEN_KEY);
      localStorage.removeItem(USER_KEY);
      setAccessToken(null);
      setRefreshToken(null);
      set({
        user: null,
        token: null,
        refreshToken: null,
        isAuthenticated: false,
      });
    },
  };
});

/**
 * Vai lưu ở trình duyệt có thể đã cũ (Admin vừa duyệt hoặc đổi vai, hay bản
 * trước suy vai Ban tổ chức từ tư cách thành viên tổ chức). Đọc lại vai hệ thống
 * từ server khi mở ứng dụng và sau mỗi lần làm mới token (UC22 bước 6).
 */
function syncSavedRole(): Promise<void> {
  let mustChangePassword = false;
  return syncRoleFromServer(
    async () => {
      const me = await getCurrentUser();
      mustChangePassword = Boolean(me.mustChangePassword);
      return me.systemRoles;
    },
    (role) => {
      const user = useAuthStore.getState().user;
      if (user?.role !== role || Boolean(user?.mustChangePassword) !== mustChangePassword) {
        useAuthStore.getState().updateUser({ role, mustChangePassword });
      }
    },
  );
}

if (initialToken && initialUser) {
  void syncSavedRole();
}
