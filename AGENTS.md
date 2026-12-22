# EventGO — repository working rules

## Team and ownership

This is a team project, confirmed by the user's [Project Planning & Implementation Page](https://chatgpt.com/space/page_ef4ec095a67481919a4066d20569bf57) on 2026-12-22. That Page assigns TICKET-001–025 to the user; no personal names are required in task IDs or planning documents.

The assigned scope is backend foundation, account APIs, ticket types, reservations and inventory procedures, orders, vouchers, refunds and cancellation integration, statistics APIs, integration/concurrency tests and account lockout. Frontend foundation is limited to build/start verification.

Other members own authentication/profile UI, frontend layout/routing/auth state, overall authorization, organizer applications, event lifecycle, storage, categories, ticket issuance/QR, PaymentGate/VietQR, Checkout UI, check-in/staff, email/chatbot, dashboard UI, admin order lookup/audit, overall Docker Compose and rate limiting/CORS. Reading and integration testing are allowed. Changing their implementation requires the user's explicit session approval for the named files and change.

## Current authorization

- Initial planning is complete. The user approved the whole plan and continuous autonomous execution in the next session: build/test, restore project dependencies, implement assigned tasks, update checklists/PROGRESS.md and commit locally using existing Git identity. The latest user instruction authorizes pushing the verified tranche and merging through a PR if normal checks allow it. Never deploy production. Business-policy and foreign-ownership gates remain binding.
- The Page is the assigned requirements source. Do not edit it or existing specifications. Missing FR03/FR24/FR36/FR41/FR62/FR63 details and the FR21 integration conflict are recorded in `docs/superpowers/tracking/AUDIT.md` and the corresponding tasks.
- The implementation plan is approved. Execute feasible tasks in dependency order; record blocked tasks and continue. Approval does not supply missing FR policies. Current publishing branch: test/reservation-lifecycle (renamed at user request); do not make implementation commits directly on main.
- After implementation approval, follow the approved task/dependency order. Local commits use the existing Git identity. Branch creation and changes in another member's scope still need clear authorization. Never commit to a shared branch without permission. Never deploy production.

## Process and evidence

- Read `C:/Users/Asus/.codex/RTK.md` and the user's session instructions.
- Check unfinished Superpowers plans/ledger, then Spec Kit tasks; fetch and compare commits/PRs before selecting work. Do not take over another member's work.
- Follow Superpowers with TDD for testable business changes and verify with actual commands. Do not report an existing test as passed without running it.
- SQL Server stored procedures, migrations and concurrency require isolated real SQL Server evidence; SQLite tests alone are insufficient.
- Read scripts before running them. Do not read/print real `.env`, secrets or credentials. Do not change global configuration or install global tools.
- Use local Graphify for relationships when available; no hosted Graphify or doc extraction by an LLM. Record a tool failure rather than silently claiming graph evidence.
- Use Context7 CLI outside the default sandbox for current library/API documentation, following the user's library-then-docs workflow. Do not install project packages during this planning session.
- Reply concisely in Vietnamese; retain English technical terms.

## Tracking

Start at `docs/superpowers/tracking/ROADMAP.md`. Technical steps are in `docs/superpowers/plans/2026-12-22-eventgo-implementation.md`; ticket checklists are in `docs/superpowers/tracking/EPIC-01.md` through `EPIC-05.md`.

## Git naming and publishing preference

- Latest user instruction: do not add `codex` or other agent identity prefixes/suffixes to branch names, commit subjects or PR titles. Use ordinary repository names such as test/reservation-lifecycle or feature/voucher-pricing; preserve existing Git identity and do not add AI coauthor signatures.
- The previously local-only restriction was superseded for this verified tranche: push, create PR and merge are authorized if tests/review and normal GitHub requirements permit. Do not bypass required reviews/checks, force-push or touch another member's PR. Never deploy production.
- Historical branch names in earlier audit evidence describe the old session; the current branch name above is authoritative.
