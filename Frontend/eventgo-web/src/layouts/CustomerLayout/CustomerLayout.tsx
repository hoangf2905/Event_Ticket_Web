import { useState, useEffect } from "react";
import { Link, Outlet, useNavigate, useSearchParams, useLocation } from "react-router-dom";
import { Ticket, User, Sparkles, Shield, Briefcase, Search, X, ChevronDown, LogOut, ShoppingBag, ScanLine } from "lucide-react";
import { useAuthStore } from "../../stores/useAuthStore";
import { ORGANIZER_APPLICATION_PATH } from "../../lib/roles";
import { ChatWidget } from "../../components/chat/ChatWidget";

const navCategories = [
  { label: "Âm nhạc", slug: "am-nhac", icon: "♫" },
  { label: "Sân khấu", slug: "san-khau", icon: "✦" },
  { label: "Thể thao", slug: "the-thao", icon: "⚽" },
  { label: "Hội thảo", slug: "hoi-thao", icon: "◫" },
  { label: "Điện ảnh", slug: "dien-anh", icon: "▶" },
  { label: "Workshop", slug: "workshop", icon: "✎" },
];

export const CustomerLayout = () => {
  const { user } = useAuthStore();
  const isOrganizer = user?.role === "Organizer";
  // Admin và Nhân viên check-in không đăng ký làm Ban tổ chức (BR12: mỗi tài khoản một vai).
  const canBecomeOrganizer = user?.role !== "Admin" && user?.role !== "CheckInStaff";
  const isCheckInStaff = user?.role === "CheckInStaff";
  const navigate = useNavigate();
  const location = useLocation();
  const [searchParams] = useSearchParams();
  const [searchQuery, setSearchQuery] = useState(searchParams.get("q") || "");

  useEffect(() => {
    setSearchQuery(searchParams.get("q") || "");
  }, [searchParams]);

  const handleSearchSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = searchQuery.trim();
    if (trimmed) {
      navigate(`/?q=${encodeURIComponent(trimmed)}`);
      requestAnimationFrame(() => {
        document.getElementById("events")?.scrollIntoView({ behavior: "smooth", block: "start" });
      });
    } else {
      navigate("/");
    }
  };

  const handleClearSearch = () => {
    setSearchQuery("");
    navigate("/");
  };

  const handleNavigateCategory = (slug: string) => {
    if (location.pathname === "/") {
      const el = document.getElementById(`category-${slug}`);
      if (el) {
        const yOffset = -120;
        const y = el.getBoundingClientRect().top + window.pageYOffset + yOffset;
        window.scrollTo({ top: y, behavior: "smooth" });
      }
    } else {
      navigate(`/#category-${slug}`);
    }
  };

  return (
    <div className="min-h-screen bg-[#0d1117] text-slate-100 flex flex-col font-sans">
      {/* Main Header */}
      <header className="sticky top-0 z-30 bg-[#0d1117]/95 backdrop-blur border-b border-slate-800/80">
        <div className="max-w-7xl mx-auto px-4 sm:px-6 h-16 flex items-center justify-between gap-4 lg:gap-6">
          {/* Left: Brand & Discover */}
          <div className="flex items-center gap-6 shrink-0">
            <Link to="/" className="text-xl font-bold tracking-tight text-white flex items-center gap-2 shrink-0 whitespace-nowrap">
              <span className="w-8 h-8 rounded-lg bg-emerald-500 flex items-center justify-center text-black font-extrabold text-sm">
                EG
              </span>
              <span>EventGO</span>
            </Link>

            <Link
              to="/"
              className="hidden lg:inline-flex items-center h-9 text-sm font-medium text-slate-300 hover:text-emerald-400 transition-colors whitespace-nowrap"
            >
              Khám phá
            </Link>
          </div>

          {/* Center: Search */}
          <form
            onSubmit={handleSearchSubmit}
            className="hidden md:flex relative items-center flex-1 min-w-0 max-w-md mx-auto"
          >
            <Search className="w-4 h-4 text-slate-400 absolute left-3.5 pointer-events-none" />
            <input
              type="text"
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              placeholder="Tìm sự kiện, địa điểm..."
              className="w-full h-9 bg-slate-900/90 border border-slate-700/80 hover:border-slate-600 focus:border-emerald-500 rounded-full pl-10 pr-8 text-xs text-white placeholder:text-slate-500 focus:outline-none transition-all shadow-inner"
            />
            {searchQuery && (
              <button
                type="button"
                onClick={handleClearSearch}
                className="absolute right-2.5 text-slate-400 hover:text-white transition-colors"
                title="Xóa tìm kiếm"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            )}
          </form>

          {/* Right: Navigation & Account Actions */}
          <div className="flex items-center gap-3 lg:gap-4 shrink-0">
            <nav className="hidden lg:flex items-center gap-5 text-sm font-medium text-slate-300">
              <Link
                to="/my-tickets"
                className="h-9 inline-flex items-center gap-1.5 hover:text-emerald-400 transition-colors whitespace-nowrap"
              >
                <Ticket className="w-4 h-4 text-emerald-400 shrink-0" />
                <span>Vé của tôi</span>
              </Link>
              <Link
                to="/my-orders"
                className="h-9 inline-flex items-center gap-1.5 hover:text-emerald-400 transition-colors whitespace-nowrap"
              >
                <ShoppingBag className="w-4 h-4 text-emerald-400 shrink-0" />
                <span>Đơn hàng</span>
              </Link>
              {isCheckInStaff && (
                <Link
                  to="/staff/check-in"
                  className="h-9 inline-flex items-center gap-1.5 text-slate-300 hover:text-emerald-400 transition-colors whitespace-nowrap"
                >
                  <ScanLine className="w-4 h-4 text-emerald-400 shrink-0" />
                  <span>Quét vé</span>
                </Link>
              )}
              {user?.role === "Admin" && (
                <Link
                  to="/admin"
                  className="h-9 inline-flex items-center gap-1.5 text-red-400 hover:text-red-300 transition-colors whitespace-nowrap"
                >
                  <Shield className="w-4 h-4 shrink-0" />
                  <span>Cổng Admin</span>
                </Link>
              )}
            </nav>

            <span className="hidden lg:block h-5 w-px bg-slate-800 shrink-0" aria-hidden="true" />

            <div className="flex items-center gap-2.5 shrink-0">
              {canBecomeOrganizer && (
                <Link
                  to={isOrganizer ? "/organizer/create-event" : ORGANIZER_APPLICATION_PATH}
                  className="hidden sm:inline-flex items-center justify-center gap-1.5 h-9 bg-emerald-500 hover:bg-emerald-400 text-slate-950 px-3.5 rounded-lg text-sm font-semibold transition-colors whitespace-nowrap"
                >
                  <Sparkles className="w-4 h-4 shrink-0" />
                  <span>{isOrganizer ? "Tạo sự kiện" : "Trở thành BTC"}</span>
                </Link>
              )}

              {user ? (
                <div className="relative group">
                  <Link
                    to="/account"
                    className="h-9 flex items-center gap-2 px-2.5 rounded-lg border border-slate-700/60 hover:bg-slate-800 text-slate-200 text-sm transition-colors whitespace-nowrap"
                  >
                    <div className="w-6 h-6 rounded-full bg-emerald-500/20 text-emerald-400 border border-emerald-500/30 flex items-center justify-center text-xs font-bold shrink-0">
                      {user.fullName ? user.fullName.charAt(0).toUpperCase() : <User className="w-3.5 h-3.5" />}
                    </div>
                    <span className="hidden sm:inline font-medium max-w-[120px] truncate">{user.fullName}</span>
                    <ChevronDown className="w-3.5 h-3.5 text-slate-400 group-hover:text-white transition-transform duration-200 group-hover:rotate-180 shrink-0" />
                  </Link>

                {/* User Dropdown Menu */}
                <div className="absolute right-0 top-full pt-2 w-56 opacity-0 invisible group-hover:opacity-100 group-hover:visible transition-all duration-200 z-50">
                  <div className="bg-slate-900 border border-slate-800 rounded-xl p-1.5 shadow-2xl shadow-black/60 text-sm space-y-0.5 backdrop-blur-md">
                    <div className="px-3 py-2 border-b border-slate-800/80 mb-1">
                      <p className="font-semibold text-white truncate">{user.fullName}</p>
                      <p className="text-xs text-slate-400 truncate">{user.email}</p>
                      <span className="inline-block mt-1 text-[10px] uppercase font-bold tracking-wider px-1.5 py-0.5 rounded bg-emerald-500/10 text-emerald-400 border border-emerald-500/20">
                        {user.role}
                      </span>
                    </div>

                    <Link
                      to="/account"
                      className="flex items-center gap-2.5 px-3 py-2 rounded-lg text-slate-300 hover:text-white hover:bg-slate-800 transition-colors"
                    >
                      <User className="w-4 h-4 text-emerald-400" />
                      <span>Thông tin tài khoản</span>
                    </Link>

                    <Link
                      to="/my-tickets"
                      className="flex items-center gap-2.5 px-3 py-2 rounded-lg text-slate-300 hover:text-white hover:bg-slate-800 transition-colors"
                    >
                      <Ticket className="w-4 h-4 text-emerald-400" />
                      <span>Vé của tôi</span>
                    </Link>

                    <Link
                      to="/my-orders"
                      className="flex items-center gap-2.5 px-3 py-2 rounded-lg text-slate-300 hover:text-white hover:bg-slate-800 transition-colors"
                    >
                      <ShoppingBag className="w-4 h-4 text-emerald-400" />
                      <span>Đơn hàng của tôi</span>
                    </Link>

                    {isCheckInStaff && (
                      <Link
                        to="/staff/check-in"
                        className="flex items-center gap-2.5 px-3 py-2 rounded-lg text-slate-300 hover:text-white hover:bg-slate-800 transition-colors"
                      >
                        <ScanLine className="w-4 h-4 text-emerald-400" />
                        <span>Quét vé</span>
                      </Link>
                    )}

                    {canBecomeOrganizer && (
                      <Link
                        to={isOrganizer ? "/organizer" : ORGANIZER_APPLICATION_PATH}
                        className="flex items-center gap-2.5 px-3 py-2 rounded-lg text-slate-300 hover:text-white hover:bg-slate-800 transition-colors"
                      >
                        <Briefcase className="w-4 h-4 text-emerald-400" />
                        <span>{isOrganizer ? "Kênh ban tổ chức" : "Đăng ký làm Ban tổ chức"}</span>
                      </Link>
                    )}

                    {user.role === "Admin" && (
                      <Link
                        to="/admin"
                        className="flex items-center gap-2.5 px-3 py-2 rounded-lg text-red-300 hover:text-red-200 hover:bg-red-500/10 transition-colors"
                      >
                        <Shield className="w-4 h-4 text-red-400" />
                        <span>Cổng quản trị Admin</span>
                      </Link>
                    )}

                    <div className="border-t border-slate-800/80 my-1"></div>

                    <button
                      onClick={() => {
                        useAuthStore.getState().logout();
                        navigate("/");
                      }}
                      className="w-full flex items-center gap-2.5 px-3 py-2 rounded-lg text-red-400 hover:text-red-300 hover:bg-red-500/10 transition-colors text-left font-medium"
                    >
                      <LogOut className="w-4 h-4" />
                      <span>Đăng xuất</span>
                    </button>
                  </div>
                </div>
              </div>
              ) : (
                <div className="flex items-center gap-2">
                  <Link
                    to="/login"
                    className="h-9 inline-flex items-center px-3 rounded-lg text-sm font-medium text-slate-300 hover:text-white hover:bg-slate-800/80 transition-colors whitespace-nowrap"
                  >
                    Đăng nhập
                  </Link>
                  <Link
                    to="/register"
                    className="h-9 inline-flex items-center px-3.5 rounded-lg text-sm font-semibold bg-emerald-500 hover:bg-emerald-400 text-slate-950 transition-colors whitespace-nowrap"
                  >
                    Đăng ký
                  </Link>
                </div>
              )}
            </div>
          </div>
        </div>
      </header>

      {/* Main Page Content */}
      <main className="flex-1">
        <Outlet />
      </main>

      {/* Footer */}
      <footer className="border-t border-slate-800 bg-[#090d12] text-slate-400 text-sm py-10 mt-16">
        <div className="max-w-7xl mx-auto px-4 grid grid-cols-1 md:grid-cols-4 gap-8">
          <div>
            <div className="font-bold text-white text-base mb-3 flex items-center gap-2">
              <span className="w-6 h-6 rounded bg-emerald-500 flex items-center justify-center text-black font-extrabold text-xs">
                EG
              </span>
              EventGO
            </div>
            <p className="text-xs text-slate-400 leading-relaxed">
              Nền tảng đặt vé, quản lý sự kiện và giải pháp check-in chuyên nghiệp cho cộng đồng.
            </p>
          </div>

          <div>
            <h2 className="font-semibold text-slate-200 mb-3 text-xs uppercase tracking-wider">Khách hàng</h2>
            <ul className="space-y-2 text-xs">
              <li><Link to="/" className="hover:text-emerald-400">Khám phá sự kiện</Link></li>
              <li><Link to="/my-tickets" className="hover:text-emerald-400">Vé của tôi</Link></li>
              <li><Link to="/my-orders" className="hover:text-emerald-400">Đơn hàng của tôi</Link></li>
              <li><Link to="/account" className="hover:text-emerald-400">Tài khoản</Link></li>
            </ul>
          </div>

          <div>
            <h2 className="font-semibold text-slate-200 mb-3 text-xs uppercase tracking-wider">Ban tổ chức</h2>
            <ul className="space-y-2 text-xs">
              {isOrganizer ? (
                <>
                  <li><Link to="/organizer" className="hover:text-emerald-400">Kênh ban tổ chức</Link></li>
                  <li><Link to="/organizer/create-event" className="hover:text-emerald-400">Đăng ký sự kiện mới</Link></li>
                  <li><Link to="/staff/check-in" className="hover:text-emerald-400">Ứng dụng soát vé</Link></li>
                </>
              ) : (
                <li><Link to={ORGANIZER_APPLICATION_PATH} className="hover:text-emerald-400">Đăng ký làm Ban tổ chức</Link></li>
              )}
            </ul>
          </div>

          <div>
            <h2 className="font-semibold text-slate-200 mb-3 text-xs uppercase tracking-wider">Hệ thống</h2>
            <ul className="space-y-2 text-xs">
              <li><Link to="/admin" className="hover:text-emerald-400">Quản trị viên (Admin)</Link></li>
              <li><span className="text-slate-500">Phiên bản: 1.0.0 (EventGO Web)</span></li>
            </ul>
          </div>
        </div>
      </footer>

      <ChatWidget />
    </div>
  );
};
