import { api } from "./api";
import type {
  CreatePaymentResponse,
  NotifyPaidResponse,
  OrderResponse,
  OrderSummaryResponse,
  PaymentStatusResponse,
  ReservationResponse,
} from "../types";

export function createReservation(
  eventId: string,
  ticketTypeId: string,
  quantity: number,
  idempotencyKey: string,
): Promise<ReservationResponse> {
  return api<ReservationResponse>("/reservations", {
    method: "POST",
    headers: {
      "Idempotency-Key": idempotencyKey,
    },
    body: JSON.stringify({
      eventId,
      items: [{ ticketTypeId, quantity }],
    }),
  });
}

export function createOrder(
  reservationId: string,
  customerName: string,
  customerEmail: string,
  customerPhone: string,
): Promise<OrderResponse> {
  return api<OrderResponse>("/orders", {
    method: "POST",
    body: JSON.stringify({
      reservationId,
      customerName,
      customerEmail,
      customerPhone,
    }),
  });
}

export function createPayment(
  orderId: string,
  paymentMethod: string,
): Promise<CreatePaymentResponse> {
  return api<CreatePaymentResponse>("/payments/create", {
    method: "POST",
    body: JSON.stringify({ orderId, paymentMethod }),
  });
}

export function notifyPaymentPaid(orderId: string): Promise<NotifyPaidResponse> {
  return api<NotifyPaidResponse>("/payments/notify-paid", {
    method: "POST",
    body: JSON.stringify({ orderId }),
  });
}

export function getPaymentStatus(
  orderOrBookingId: string,
): Promise<PaymentStatusResponse> {
  return api<PaymentStatusResponse>(
    `/payments/status/${encodeURIComponent(orderOrBookingId)}`,
  );
}

/** Danh sách đơn hàng của tôi */
export function getMyOrders(): Promise<OrderSummaryResponse[]> {
  return api<OrderSummaryResponse[]>("/orders/mine");
}

/** Chi tiết đơn hàng của tôi theo id */
export function getOrderById(orderId: string): Promise<OrderSummaryResponse> {
  return api<OrderSummaryResponse>(`/orders/${encodeURIComponent(orderId)}`);
}
