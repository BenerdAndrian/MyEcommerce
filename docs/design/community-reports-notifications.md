# Design: comments, reports, notifications (single shop)

Status: approved direction (user, 2026-10-15). **Marketplace (several shops) is postponed** (user, 2026-10-15): one deployment = one shop; the product is reused per client (see production-roadmap.md).

## Roles (user, 2026-10-15)
| Role | Who | Notes |
|---|---|---|
| `Admin` | the shop's administrator | manages catalog, orders, promotions, reports, moderation; comments **as the shop** |
| `Customer` | buyer | comments/rates products they bought, reports comments and products |
| `Warehouse` | warehouse staff | operates only the warehouses they are assigned to (`UserWarehouses`) |
- One warehouse: the Admin account also holds `Warehouse` and is assigned to that warehouse (one account does everything).
- Several warehouses: the Admin account may be the staff of one warehouse; other warehouses get their own `Warehouse` accounts (or the Admin operates none).
- Implemented by D2 (multi-role accounts + warehouse scope, modules/authorization.md); setup steps in seed-data.md §11.

## Requirements
- Only customers who bought the product may comment; they edit/delete their own comments. The shop (Admin) comments as the shop and edits/deletes its own comments; Admin moderates (hide/show/delete any).
- Customers report comments and products; the shop reports comments. Admin accepts or rejects reports; accepting a comment report hides the comment.
- Every important activity notifies the right people (customer, Admin, assigned warehouse staff): in-app + realtime.

## Architecture
Domain events in an outbox (same transaction) → dispatcher → notification rules → in-app store + SignalR. Details and extension points: modules/notifications.md. Comments: modules/comments.md.

### Reports (R1, done — modules/reports.md)
- `Report.TargetType` (Comment | Product) + `TargetId`, validated by one `IReportTargetHandler` per type (target exists? who may report it? what happens on accept?) — a new reportable thing = one handler class.
- One open report per target; each reporter adds a `UserReport` (same user twice → 409).
- Status Pending → Accepted | Rejected with resolution note, resolved by/at. Accept runs the handler action (comment: hidden; product: recorded for the Admin's follow-up).
- Events `ReportCreated` (→ Admins) and `ReportResolved` (→ reporters; author of a hidden comment).

### Notification rules
| Event | Recipients |
|---|---|
| Order placed / paid / cancelled / status changes / refunded | customer; Admin for paid orders to confirm |
| Order confirmed | customer; warehouse staff assigned to the allocated warehouses |
| Report created / resolved | Admins / reporters (+ author of a hidden comment) |
| Cancel requests, after-sales, refunds (N2 done s14) | see modules/notifications.md |
| Later: comment replies (needs a reply model) | per rule |

## Decisions (user, 2026-10-15)
- Notifications: in-app + realtime (SignalR) now; email later.
- Accepting a comment report hides the comment automatically (Admin can show it again).
- Comment eligibility: Completed order containing the product (same component as ratings).

## Progress
- N1 done: notification core + order rules (modules/notifications.md).
- C1 done: buyers-only comments, owner edit/delete, moderation (modules/comments.md).
- C2 done: Admin comments as the shop (`IsShopComment`), authors edit only their own comments.
- R1 done: reports for comments/products, Admin accept/reject, notifications (modules/reports.md).
- Seller role retired (migration `RetireSellerRole`).
- N2 done (s14): cancel-request, after-sale, refund rules.
- Next: comment replies (decision), live check of N2. Productization **on hold** until the backend is feature-complete (user, s14).
