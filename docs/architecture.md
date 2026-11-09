# Backend architecture

## Layout

The backend is one ASP.NET Core project organised by business module. A module folder holds its controller,
service(s), pure rule classes, EF Core entities and configuration, DTOs, AutoMapper profile and validators.
Cross-module calls go through interfaces (`I*Service`), never through another module's repository.

| Layer | Where | Notes |
|---|---|---|
| HTTP | `Modules/*/…Controller.cs` | bind, authorise, call one service method; errors are exceptions translated by `ExceptionMiddleware` |
| Application | `Modules/*/…Service.cs` (large services split into partial files per sub-flow) | load → rule → save → event |
| Rules | `*Rules`, `*Pricing`, `*Calculator` static classes | no I/O, unit-tested directly |
| Persistence | `Data/StoreDbContext.cs`, entity configurations next to the entities | SQL Server, migrations in `Migrations/` |
| Side effects | `Common/Events` (outbox + `DomainEventDispatcherWorker`) | handlers implement `IDomainEventHandler<T>` and register themselves |
| Background work | `…Worker` hosted services | each worker is idempotent and can be switched off by configuration |

## Main flows

### Checkout → order
1. A signed-in customer's cart lives in the database; a guest cart is kept in the browser and synced to the account
   at sign-in.
2. `CheckoutService` builds a checkout session (stored in Redis): stock per warehouse, shipping quotes from every
   enabled carrier, promotions from `PromotionEngine`, fees and totals from `CheckoutPricing`.
3. Placing the order re-validates the session with the same engine and pricing, reserves stock, records promotion
   usage and writes the order, its per-warehouse parts (`OrderWarehouse`) and the payment together.

### Online payment (VNPay)
- The payment link is created per transaction; the browser return URL is **read-only** and only displays the result.
- Money is recorded only from the signed IPN callback or from the QueryDR API (used by `UnpaidOrderExpiryWorker`
  before an unpaid order is cancelled), each checked against the transaction amount and the provider that signed it.
- Concurrency tokens make the IPN and the reconcile worker agree when they race.

### Fulfilment and shipping
- `OrderFulfillmentStatus` is derived from the statuses of the order's warehouse parts by
  `OrderFulfillmentStatusCalculator`; staff never set it by hand.
- The packing screen (`PackingService`) groups items into parcels with packaging specs, optionally requires a barcode
  scan, buys the carrier label and can void it before pickup.
- Carriers implement `IShippingProvider` (`Providers/Ghn`, `Providers/Lalamove`, `Providers/EasyPost`); rates come
  from `IShippingProviderAvailability` (enabled for the warehouse, active, configured, supports the route). Status
  updates arrive by webhook (signature checked, then read back from the carrier) and by `TrackingReconcileWorker`.
- Cash on delivery: amounts are sent per parcel; `CodReconcileWorker` detects the carrier's remittance; admins can
  confirm a transfer manually with an audit entry.

### Refunds
- `IPaymentRefundService` creates refund obligations; approving is not paying. Only completing with a provider
  reference changes the payment status. Completed refunds are never edited: corrections are new entries with who,
  when, why and the before / after values.

### After-sales
- Return, exchange and cancellation requests have their own state machines; return shipments, send-back fees and
  replacement shipments reuse the carrier and payment flows above.

## Cross-cutting

- **Authentication**: JWT access token + rotating refresh token (`RefreshTokens`), security stamp checked on every
  request so a password change signs out other sessions. The frontend keeps both tokens in httpOnly cookies behind its
  `/bff` proxy.
- **Authorisation**: roles (Admin, Warehouse, Accountant, Customer) plus scope checks inside queries (a warehouse user
  only sees orders of the warehouses they are assigned to).
- **Rate limiting**: sign-in, payment link and carrier actions per user / IP.
- **Realtime**: SignalR hubs for notifications and chat; data-free "changed" hints tell screens to reload over REST.
- **Business settings**: admin-editable values with validation ranges and change history; values that affect an order
  are copied onto the order when it is created.
- **Optional in-store modules**: the core reaches store / point-of-sale features only through interfaces with
  "not used" defaults (`InStoreModules.cs`), so this online-only edition runs with none of them installed.

## Tests

`backend.Tests` runs most scenarios end to end through `AppHarness`: the real DI container and EF Core model on
SQLite, with fakes only for Redis, carriers, payment gateways, storage and email. Tests cover concurrency (two
requests committing between read and save), provider failures and retries, and money invariants (totals, refunds,
COD amounts).
