import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import {
  AlertCircle,
  ArrowUpRight,
  Bot,
  Calendar,
  MapPin,
  MessageSquareText,
  RotateCcw,
  SendHorizontal,
  Sparkles,
  X,
} from "lucide-react";
import { sendChatMessage } from "../../services/chatService";
import { ApiError } from "../../services/api";
import {
  CHAT_MAX_MESSAGE_LENGTH,
  SUGGESTED_CHAT_QUESTIONS,
  buildChatHistory,
  formatChatEventDate,
  formatChatEventPrice,
  validateChatMessage,
  type ChatTimelineItem,
} from "../../lib/chat";

function createMessageId(prefix: string): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return `${prefix}-${crypto.randomUUID()}`;
  }
  return `${prefix}-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
}

/** Hiển thị text an toàn và in đậm các đoạn **...** mà không dùng innerHTML. */
function FormattedReplyText({ text }: { text: string }) {
  const parts = text.split(/(\*\*[^*]+\*\*)/g);
  return (
    <span className="whitespace-pre-wrap break-words leading-relaxed">
      {parts.map((part, index) => {
        if (part.startsWith("**") && part.endsWith("**") && part.length > 4) {
          return (
            <strong key={index} className="font-semibold text-white">
              {part.slice(2, -2)}
            </strong>
          );
        }
        return <span key={index}>{part}</span>;
      })}
    </span>
  );
}

export const ChatWidget = () => {
  const [isOpen, setIsOpen] = useState(false);
  const [input, setInput] = useState("");
  const [messages, setMessages] = useState<ChatTimelineItem[]>([]);
  const [isLoading, setIsLoading] = useState(false);

  const messagesEndRef = useRef<HTMLDivElement | null>(null);
  const textareaRef = useRef<HTMLTextAreaElement | null>(null);

  useEffect(() => {
    if (!isOpen) return;
    const focusTimer = window.setTimeout(() => {
      textareaRef.current?.focus();
    }, 50);

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        setIsOpen(false);
      }
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => {
      window.clearTimeout(focusTimer);
      window.removeEventListener("keydown", handleKeyDown);
    };
  }, [isOpen]);

  useEffect(() => {
    if (!isOpen) return;
    messagesEndRef.current?.scrollIntoView({ behavior: "smooth" });
  }, [messages, isLoading, isOpen]);

  // Tự điều chỉnh chiều cao ô nhập liệu tối đa ~110px.
  useEffect(() => {
    const el = textareaRef.current;
    if (!el) return;
    el.style.height = "auto";
    el.style.height = `${Math.min(el.scrollHeight, 110)}px`;
  }, [input]);

  const submitMessage = async (
    rawText: string,
    options?: { retryErrorId?: string; baseMessages?: ChatTimelineItem[] },
  ) => {
    if (isLoading) return;
    const validation = validateChatMessage(rawText);
    if (!validation.ok) return;

    const cleanMessage = validation.value;
    const isRetry = Boolean(options?.retryErrorId);
    const previousMessages = options?.baseMessages ?? messages;
    const history = buildChatHistory(previousMessages);

    if (isRetry) {
      setMessages((prev) => prev.filter((item) => item.id !== options?.retryErrorId));
    } else {
      const userItem: ChatTimelineItem = {
        id: createMessageId("user"),
        role: "user",
        content: cleanMessage,
      };
      setMessages((prev) => [...prev, userItem]);
      setInput("");
    }

    setIsLoading(true);
    try {
      const response = await sendChatMessage({
        message: cleanMessage,
        history,
      });

      const assistantItem: ChatTimelineItem = {
        id: createMessageId("assistant"),
        role: "assistant",
        content: response.reply,
        suggestedEvents: response.suggestedEvents,
      };
      setMessages((prev) => [...prev, assistantItem]);
    } catch (error) {
      const errorMessage =
        error instanceof ApiError
          ? error.message
          : "Không thể kết nối tới trợ lý AI. Vui lòng thử lại sau.";

      const errorItem: ChatTimelineItem = {
        id: createMessageId("error"),
        role: "assistant",
        content: errorMessage,
        isError: true,
        retryMessage: cleanMessage,
      };
      setMessages((prev) => [...prev, errorItem]);
    } finally {
      setIsLoading(false);
    }
  };

  const handleRetry = (errorItem: ChatTimelineItem) => {
    if (!errorItem.retryMessage || isLoading) return;
    const errorIndex = messages.findIndex((item) => item.id === errorItem.id);
    // Loại bỏ bubble lỗi và tin nhắn user ngay trước nó khỏi history để không bị gửi trùng.
    const priorMessages =
      errorIndex > 0 && messages[errorIndex - 1].role === "user"
        ? messages.slice(0, errorIndex - 1)
        : messages.slice(0, Math.max(0, errorIndex));

    void submitMessage(errorItem.retryMessage, {
      retryErrorId: errorItem.id,
      baseMessages: priorMessages,
    });
  };

  const handleFormSubmit = (event: React.FormEvent) => {
    event.preventDefault();
    void submitMessage(input);
  };

  const handleTextareaKeyDown = (event: React.KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === "Enter" && !event.shiftKey) {
      event.preventDefault();
      void submitMessage(input);
    }
  };

  const handleReset = () => {
    if (isLoading) return;
    setMessages([]);
    setInput("");
    textareaRef.current?.focus();
  };

  const handleEventClick = () => {
    if (window.innerWidth < 640) {
      setIsOpen(false);
    }
  };

  const canSend = !isLoading && input.trim().length > 0 && input.trim().length <= CHAT_MAX_MESSAGE_LENGTH;

  return (
    <>
      {isOpen && (
        <section
          aria-label="Trợ lý AI EventGO"
          className="fixed inset-x-3 bottom-20 sm:left-auto sm:right-5 sm:bottom-20 sm:w-[400px] h-[72vh] max-h-[600px] sm:h-[580px] z-40 flex flex-col rounded-2xl bg-[#11161d] border border-slate-700/80 shadow-2xl shadow-black/70 overflow-hidden"
        >
          {/* Header */}
          <div className="flex items-center justify-between gap-3 px-4 py-3 bg-[#0d1117] border-b border-slate-800/90 shrink-0">
            <div className="flex items-center gap-2.5 min-w-0">
              <div className="w-9 h-9 rounded-xl bg-emerald-500/15 border border-emerald-500/30 text-emerald-400 flex items-center justify-center shrink-0">
                <Bot className="w-5 h-5" />
              </div>
              <div className="min-w-0">
                <div className="flex items-center gap-1.5">
                  <h2 className="text-sm font-bold text-white truncate">Trợ lý AI EventGO</h2>
                  <span
                    className="w-2 h-2 rounded-full bg-emerald-400 shrink-0"
                    title="Sẵn sàng hỗ trợ"
                  />
                </div>
                <p className="text-[11px] text-slate-400 truncate">
                  Tư vấn sự kiện đang mở &amp; chính sách đặt vé
                </p>
              </div>
            </div>

            <div className="flex items-center gap-1 shrink-0">
              {messages.length > 0 && (
                <button
                  type="button"
                  onClick={handleReset}
                  disabled={isLoading}
                  title="Cuộc trò chuyện mới"
                  aria-label="Cuộc trò chuyện mới"
                  className="p-2 rounded-lg text-slate-400 hover:text-white hover:bg-slate-800 disabled:opacity-40 transition-colors cursor-pointer"
                >
                  <RotateCcw className="w-4 h-4" />
                </button>
              )}
              <button
                type="button"
                onClick={() => setIsOpen(false)}
                title="Đóng trợ lý AI"
                aria-label="Đóng trợ lý AI"
                className="p-2 rounded-lg text-slate-400 hover:text-white hover:bg-slate-800 transition-colors cursor-pointer"
              >
                <X className="w-4 h-4" />
              </button>
            </div>
          </div>

          {/* Messages */}
          <div className="flex-1 overflow-y-auto px-4 py-4 space-y-4">
            {messages.length === 0 ? (
              <div className="space-y-4">
                <div className="flex items-start gap-2.5">
                  <div className="w-7 h-7 rounded-lg bg-emerald-500/15 border border-emerald-500/25 text-emerald-400 flex items-center justify-center shrink-0 mt-0.5">
                    <Sparkles className="w-3.5 h-3.5" />
                  </div>
                  <div className="bg-slate-800/90 border border-slate-700/60 text-slate-100 rounded-2xl rounded-tl-sm px-3.5 py-2.5 text-sm leading-relaxed">
                    Xin chào! Tôi là trợ lý AI của <strong className="text-white">EventGO</strong>. Bạn cần tìm sự kiện đang mở bán hay hỏi về cách đặt vé, thanh toán VietQR và mã QR check-in?
                  </div>
                </div>

                <div className="pl-9 space-y-2">
                  <p className="text-[11px] font-medium uppercase tracking-wider text-slate-400">
                    Gợi ý nhanh
                  </p>
                  <div className="flex flex-col gap-2">
                    {SUGGESTED_CHAT_QUESTIONS.map((question) => (
                      <button
                        key={question}
                        type="button"
                        disabled={isLoading}
                        onClick={() => void submitMessage(question)}
                        className="text-left text-xs text-slate-200 bg-slate-900/90 hover:bg-slate-800 border border-slate-700/70 hover:border-emerald-500/50 rounded-xl px-3 py-2.5 transition-colors cursor-pointer disabled:opacity-50"
                      >
                        {question}
                      </button>
                    ))}
                  </div>
                </div>
              </div>
            ) : (
              messages.map((item) => {
                if (item.role === "user") {
                  return (
                    <div key={item.id} className="flex justify-end">
                      <div className="max-w-[82%] bg-emerald-500 text-slate-950 font-medium rounded-2xl rounded-tr-sm px-3.5 py-2.5 text-sm whitespace-pre-wrap break-words leading-relaxed shadow-sm">
                        {item.content}
                      </div>
                    </div>
                  );
                }

                if (item.isError) {
                  return (
                    <div key={item.id} className="flex items-start gap-2.5">
                      <div className="w-7 h-7 rounded-lg bg-red-500/15 border border-red-500/30 text-red-400 flex items-center justify-center shrink-0 mt-0.5">
                        <AlertCircle className="w-3.5 h-3.5" />
                      </div>
                      <div className="max-w-[85%] bg-red-500/10 border border-red-500/30 text-red-100 rounded-2xl rounded-tl-sm px-3.5 py-2.5 text-sm space-y-2">
                        <p className="leading-relaxed break-words">{item.content}</p>
                        {item.retryMessage && (
                          <button
                            type="button"
                            disabled={isLoading}
                            onClick={() => handleRetry(item)}
                            className="inline-flex items-center gap-1.5 text-xs font-semibold text-red-200 hover:text-white underline underline-offset-2 cursor-pointer disabled:opacity-50"
                          >
                            <RotateCcw className="w-3 h-3" />
                            Thử lại
                          </button>
                        )}
                      </div>
                    </div>
                  );
                }

                return (
                  <div key={item.id} className="space-y-2.5">
                    <div className="flex items-start gap-2.5">
                      <div className="w-7 h-7 rounded-lg bg-emerald-500/15 border border-emerald-500/25 text-emerald-400 flex items-center justify-center shrink-0 mt-0.5">
                        <Bot className="w-3.5 h-3.5" />
                      </div>
                      <div className="max-w-[85%] bg-slate-800/90 border border-slate-700/60 text-slate-100 rounded-2xl rounded-tl-sm px-3.5 py-2.5 text-sm">
                        <FormattedReplyText text={item.content} />
                      </div>
                    </div>

                    {item.suggestedEvents && item.suggestedEvents.length > 0 && (
                      <div className="pl-9 space-y-2">
                        <p className="text-[11px] font-medium uppercase tracking-wider text-emerald-400">
                          Sự kiện gợi ý
                        </p>
                        {item.suggestedEvents.map((evt) => (
                          <Link
                            key={evt.id}
                            to={`/events/${evt.id}`}
                            onClick={handleEventClick}
                            className="block rounded-xl bg-slate-900/90 hover:bg-slate-800/90 border border-slate-700/70 hover:border-emerald-500/50 p-3 transition-colors group"
                          >
                            <div className="flex items-start justify-between gap-2">
                              <p className="text-xs font-semibold text-white group-hover:text-emerald-300 transition-colors line-clamp-2">
                                {evt.title}
                              </p>
                              <ArrowUpRight className="w-3.5 h-3.5 text-slate-400 group-hover:text-emerald-400 shrink-0 mt-0.5" />
                            </div>
                            <div className="mt-1.5 space-y-1 text-[11px] text-slate-400">
                              <div className="flex items-center gap-1.5">
                                <Calendar className="w-3 h-3 text-emerald-400 shrink-0" />
                                <span className="truncate">{formatChatEventDate(evt.startsAt)}</span>
                              </div>
                              <div className="flex items-center gap-1.5">
                                <MapPin className="w-3 h-3 text-emerald-400 shrink-0" />
                                <span className="truncate">
                                  {evt.venueName}, {evt.city}
                                </span>
                              </div>
                            </div>
                            <div className="mt-2 inline-flex items-center px-2 py-0.5 rounded-md bg-emerald-500/10 border border-emerald-500/20 text-[11px] font-semibold text-emerald-300">
                              {formatChatEventPrice(evt.minPrice)}
                            </div>
                          </Link>
                        ))}
                      </div>
                    )}
                  </div>
                );
              })
            )}

            {isLoading && (
              <div className="flex items-start gap-2.5" aria-live="polite">
                <div className="w-7 h-7 rounded-lg bg-emerald-500/15 border border-emerald-500/25 text-emerald-400 flex items-center justify-center shrink-0 mt-0.5">
                  <Bot className="w-3.5 h-3.5" />
                </div>
                <div className="bg-slate-800/90 border border-slate-700/60 text-slate-300 rounded-2xl rounded-tl-sm px-3.5 py-2.5 text-xs flex items-center gap-2">
                  <span className="inline-flex items-center gap-1">
                    <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse" />
                    <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse [animation-delay:150ms]" />
                    <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse [animation-delay:300ms]" />
                  </span>
                  <span>Đang trả lời...</span>
                </div>
              </div>
            )}

            <div ref={messagesEndRef} />
          </div>

          {/* Input Composer */}
          <form
            onSubmit={handleFormSubmit}
            className="border-t border-slate-800/90 bg-[#0d1117] p-3 shrink-0 space-y-1.5"
          >
            <div className="flex items-end gap-2 bg-slate-900 border border-slate-700/80 focus-within:border-emerald-500 rounded-xl px-3 py-2 transition-colors">
              <textarea
                ref={textareaRef}
                rows={1}
                value={input}
                maxLength={CHAT_MAX_MESSAGE_LENGTH}
                disabled={isLoading}
                onChange={(e) => setInput(e.target.value)}
                onKeyDown={handleTextareaKeyDown}
                placeholder="Hỏi về sự kiện, giá vé, chính sách..."
                className="flex-1 resize-none bg-transparent text-sm text-white placeholder:text-slate-500 focus:outline-none max-h-[110px] leading-snug disabled:opacity-60"
              />
              <button
                type="submit"
                disabled={!canSend}
                aria-label="Gửi tin nhắn"
                className="w-8 h-8 rounded-lg bg-emerald-500 hover:bg-emerald-400 disabled:bg-slate-700 disabled:text-slate-400 text-slate-950 flex items-center justify-center shrink-0 transition-colors cursor-pointer disabled:cursor-not-allowed"
              >
                <SendHorizontal className="w-4 h-4" />
              </button>
            </div>
            <div className="flex items-center justify-between gap-2 px-0.5 text-[10px] text-slate-500">
              <span>Hội thoại không lưu trên máy chủ • support@eventgo.vn</span>
              {input.length >= 800 && (
                <span className={input.length >= CHAT_MAX_MESSAGE_LENGTH ? "text-amber-400" : ""}>
                  {input.length}/{CHAT_MAX_MESSAGE_LENGTH}
                </span>
              )}
            </div>
          </form>
        </section>
      )}

      {/* Floating Toggle Button */}
      <button
        type="button"
        onClick={() => setIsOpen((prev) => !prev)}
        aria-label={isOpen ? "Đóng trợ lý AI EventGO" : "Mở trợ lý AI EventGO"}
        aria-expanded={isOpen}
        className="fixed bottom-5 right-5 z-40 h-12 px-3.5 sm:px-4 rounded-full bg-emerald-500 hover:bg-emerald-400 text-slate-950 font-semibold text-sm shadow-xl shadow-emerald-950/50 ring-1 ring-emerald-300/40 flex items-center gap-2 transition-all hover:scale-[1.03] active:scale-[0.98] cursor-pointer"
      >
        {isOpen ? (
          <X className="w-5 h-5" />
        ) : (
          <span className="relative flex items-center justify-center">
            <MessageSquareText className="w-5 h-5" />
            <span className="w-2 h-2 rounded-full bg-slate-950 ring-2 ring-emerald-400 absolute -top-0.5 -right-0.5" />
          </span>
        )}
        <span className="hidden sm:inline">{isOpen ? "Đóng chat" : "Trợ lý AI"}</span>
      </button>
    </>
  );
};
