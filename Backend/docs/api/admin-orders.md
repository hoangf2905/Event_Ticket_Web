# Admin order lookup (FR61, UC24 steps 1–4)

| Method | Path | Who | Success |
|---|---|---|---|
| `GET` | `/api/admin/orders` | PlatformAdmin | `200` array of orders, total in `X-Total-Count` |
| `GET` | `/api/admin/orders/{orderId}` | PlatformAdmin | `200` order detail; `404` if the order does not exist |

Other roles get `403`; anonymous callers get `401`. Both endpoints only read;
viewing an order is not written to the admin audit log.

Not covered here (rest of UC24): re-checking a stuck payment with the gateway
(4A), manual ticket issue or refund (4B) and CSV export (4C).

## Status values

`status` is the order status name: `PendingPayment`, `Paid`, `Cancelled`,
`Expired`, `Refunded`.

The database does not change an order when its payment window ends: the
reservation worker only releases the held seats. Both endpoints therefore
report a `PendingPayment` order whose `expiresAt` has passed as `Expired`, and
the `status` filter follows the same rule.

## Search: `GET /api/admin/orders`

All parameters optional, camelCase. Text filters match any part of the value
and ignore case. Results are newest first (`createdAt`); orders with the same
`createdAt` are ordered by `id` descending, so paging never repeats or skips
an order. No match returns `[]` with `X-Total-Count: 0`.

| Name | Meaning |
|---|---|
| `orderCode` | Part of the order code, e.g. `9F3A21` matches `EGO-9f3a21…` |
| `email` | Part of the customer email entered at checkout |
| `eventId` | Only orders for this event |
| `eventTitle` | Part of the event title |
| `status` | `PendingPayment` (not yet expired), `Expired` (stored `Expired` or past `expiresAt`), `Paid`, `Cancelled`, `Refunded` |
| `from`, `to` | `createdAt` range (ISO 8601); `from` must not be after `to` |
| `page` | Default `1`, minimum `1` |
| `pageSize` | Default `20`, range `1–100` |

An invalid value returns `400` with validation details.

```json
{
  "id": "0c7d1b52-5f3e-4a8e-9d2b-6a1f4e3c2b10",
  "orderCode": "EGO-9f3a21c4d5e64f7a8b9c0d1e2f3a4b5c",
  "userId": "a1b2c3d4-0000-0000-0000-000000000002",
  "customerName": "Nguyễn Văn Khách",
  "customerEmail": "khach@example.com",
  "eventId": "3f6e2a10-9b7c-4d21-8e3a-5c4b2a1f0e99",
  "eventTitle": "Đêm nhạc Trịnh",
  "status": "Paid",
  "totalAmount": 200000,
  "currency": "VND",
  "ticketCount": 2,
  "latestPaymentProvider": "VietQR",
  "latestPaymentStatus": "Succeeded",
  "createdAt": "2026-12-21T03:10:00+00:00",
  "expiresAt": "2026-12-21T03:25:00+00:00",
  "paidAt": "2026-12-21T03:13:00+00:00"
}
```

`ticketCount` is the number of tickets bought (sum of item quantities), not
the number issued. `latestPayment*` is `null` when no payment was started.

## Detail: `GET /api/admin/orders/{orderId}`

```json
{
  "id": "0c7d1b52-5f3e-4a8e-9d2b-6a1f4e3c2b10",
  "orderCode": "EGO-9f3a21c4d5e64f7a8b9c0d1e2f3a4b5c",
  "userId": "a1b2c3d4-0000-0000-0000-000000000002",
  "accountEmail": "khach@example.com",
  "customerName": "Nguyễn Văn Khách",
  "customerEmail": "khach@example.com",
  "customerPhone": "0900000000",
  "status": "Paid",
  "totalAmount": 200000,
  "currency": "VND",
  "createdAt": "2026-12-21T03:10:00+00:00",
  "expiresAt": "2026-12-21T03:25:00+00:00",
  "paidAt": "2026-12-21T03:13:00+00:00",
  "event": {
    "id": "3f6e2a10-9b7c-4d21-8e3a-5c4b2a1f0e99",
    "title": "Đêm nhạc Trịnh",
    "startsAt": "2026-12-31T12:00:00+00:00",
    "venueName": "Nhà hát Lớn",
    "city": "Hà Nội",
    "organizationId": "7d2e9c41-1a2b-4c3d-8e9f-0a1b2c3d4e5f",
    "organizationName": "CLB Âm nhạc HUCE"
  },
  "items": [
    { "id": "…", "ticketTypeId": "…", "ticketTypeName": "Standard", "unitPriceSnapshot": 100000, "quantity": 2 }
  ],
  "payments": [
    {
      "id": "…", "provider": "VietQR", "paymentReference": "PAY-1", "providerTransactionId": null,
      "amount": 200000, "currency": "VND", "status": "Failed",
      "createdAt": "2026-12-21T03:11:00+00:00", "paidAt": null, "failureReason": "Hết thời gian chờ"
    },
    {
      "id": "…", "provider": "VietQR", "paymentReference": "PAY-2", "providerTransactionId": "GW-123",
      "amount": 200000, "currency": "VND", "status": "Succeeded",
      "createdAt": "2026-12-21T03:12:00+00:00", "paidAt": "2026-12-21T03:13:00+00:00", "failureReason": null
    }
  ],
  "tickets": [
    {
      "id": "…", "ticketCode": "TKT-8K2M4P6Q", "ticketTypeName": "Standard", "status": "Used",
      "issuedAt": "2026-12-21T03:13:00+00:00", "usedAt": "2026-12-31T11:40:00+00:00"
    }
  ],
  "statusHistory": [
    { "fromStatus": null, "toStatus": "PendingPayment", "changedAt": "2026-12-21T03:10:00+00:00" },
    { "fromStatus": "PendingPayment", "toStatus": "Paid", "changedAt": "2026-12-21T03:13:00+00:00" }
  ]
}
```

- `accountEmail` is the email of the account that placed the order;
  `customerEmail` is the one typed at checkout. They can differ.
- `payments` and `tickets` are oldest first. Tickets never include the QR
  token or its hash.
- `statusHistory` is oldest first; `fromStatus: null` marks order creation.

## Status history

Table `OrderStatusHistories` (`id`, `orderId`, `fromStatus`, `toStatus`,
`changedAt`). Rows are added automatically by `OrderStatusHistoryInterceptor`
whenever an `Order` is inserted or its `Status` changes through
`SaveChanges`, in the same transaction as the change:

- new order: `null → status` at `createdAt`;
- change to `Paid`: at `paidAt` when it is set;
- any other change: at the time of saving (UTC).

**Rule for new code:** change `Orders.Status` through EF Core change tracking
(`order.Status = …; SaveChanges()`). `ExecuteUpdate` and raw SQL bypass the
interceptor and leave no history.

Migration `AddOrderStatusHistories` backfills existing orders with the two
points whose time is known: creation (`createdAt`) and, for `Paid` or
`Refunded` orders with `paidAt`, `PendingPayment → Paid` (`paidAt`). It does
not invent times for cancellations, expiries or refunds.
