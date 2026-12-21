# Email outbox (NFR12, FR48, FR71)

Notification emails are not sent inside the HTTP request. After the business
change is committed, the notifier stores the email in the
`EmailOutboxMessages` table. A background worker (`EmailOutboxWorker`) sends
it. A slow or broken SMTP server therefore never slows down or fails the
request, and an email whose send failed is retried instead of being lost.

Emails that go through the outbox:

- organizer application approved or rejected ([organizer-applications.md](organizer-applications.md));
- event submitted, sent to the admins ([events.md](events.md#admin-notification));
- event approved or rejected, sent to the organization ([events.md](events.md#organizer-notification-fr50-uc23)).

The password reset email is still sent directly (not part of this change).

## Sending and retries

- The worker checks the queue every `EmailOutbox:PollInterval` (default
  `00:00:30`) and sends up to `EmailOutbox:BatchSize` (default 20) due emails.
  A value of `00:00:00` or less turns the worker off; the tests do this.
- Before sending, a message is claimed with a conditional update that moves
  its next attempt 5 minutes ahead. Two app instances therefore never send
  the same email at the same time, and a crashed instance's claim expires.
- After a failed send, the next attempt waits 1, 2, 4, 8… minutes (at most
  60). After `EmailOutbox:MaxAttempts` failures (default 5) the message gets
  `FailedAt`, is not retried, and an error is logged with its id and subject
  (FR71). Its last error is kept in `LastError`.
- A sent message gets `SentAt`. Rows are kept for troubleshooting.

SMTP settings come from the `PasswordResetEmail` section. When SMTP is not
configured, notifiers queue nothing.

Migration: `AddEmailOutbox`.
