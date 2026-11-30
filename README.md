# Online Store Platform

Full-stack e-commerce system for selling online in Vietnam: a customer storefront and an admin / warehouse back office,
built on **ASP.NET Core (.NET 10)** and **Next.js 16**. It covers the whole order lifecycle — catalogue, promotions,
checkout, online payment, multi-warehouse fulfilment, carrier labels and tracking, cash on delivery, returns, exchanges
and refunds — with the business rules a real shop needs (money trail, idempotent provider calls, concurrency guards).

> Development / sandbox project: payments use the VNPay sandbox, shipping uses the GHN staging, Lalamove sandbox and
> EasyPost test environments. No real money or goods move.

> **Online-sales edition.** This repository is the online-sales part of a larger commerce platform I am building, which
> also has in-store modules (point of sale, store pickup, food & beverage). Those modules are developed in a private
> repository and are not included here; the core reaches them only through interfaces with "not used" defaults
> (`InStoreModules.cs`), so this edition runs with none of them installed. Code comments may still mention them.

## Live demo

**https://my-ecommerce-nine-delta.vercel.app** — storefront and back office on free hosting (Vercel, Render, Azure SQL,
Redis Cloud); the first request after a quiet period can take about a minute while the API and the database wake up.

- Demo accounts (customer and back office) are shown on the sign-in page.
- A 3-minute walk-through: browse a category → open a product → add it to the cart → check out with **cash on
  delivery** (orders above 5,000,000 ₫ must be paid online — a shop rule against refused COD parcels) or the
  **VNPay sandbox** (test card from the VNPay sandbox documentation) → open *My orders* to follow the order.
- Shipping fees at checkout are live quotes from the GHN staging API; payments only use sandboxes, nothing is charged.
- The warehouse side (packing, carrier labels, delivery updates, returns and refunds) is shown in the screenshots below.

## Highlights

| Area | What it does |
|---|---|
| **Checkout & pricing** | Server-side cart → checkout session → order; one `PromotionEngine` for automatic promotions, coupons, vouchers, gifts and add-ons; shipping fee, COD fee, insurance, loyalty points; prices re-validated at placement. |
| **Payments** | VNPay: signed IPN + QueryDR reconciliation, never trusts the browser redirect; unpaid-order expiry; cash on delivery with per-parcel collection and carrier remittance reconciliation. |
| **Refund ledger** | Refund obligations with approve ≠ paid, compensating entries instead of edits, payout providers, full audit trail of who / when / why. |
| **Fulfilment** | Orders split per warehouse; packing screen with parcels, packaging specs, barcode scan, label purchase / void, failed-delivery handling, stock reservations and transfers between warehouses, stocktakes, lot / expiry tracking. |
| **Carriers** | `IShippingProvider` extension point with GHN, Lalamove (on-demand) and EasyPost adapters: live rates, labels, webhooks with signature checks, tracking reconciliation workers. |
| **After-sales** | Returns and exchanges (carrier pickup or self-ship), inspection, send-back fees, replacement shipments, cancellation requests. |
| **Customer features** | Accounts with email verification, OTP phone change, session renewal, address book with geocoding, wishlist, reviews and comments, loyalty ranks, voucher wallet, in-app notifications and chat (SignalR). |
| **Back office** | Products / variants / option templates / add-ons, campaigns, promotions, inventory, purchasing, e-invoices, reports, moderation, business settings with change history. |

## Screenshots

The interface is in Vietnamese (the shop sells in Vietnam). Captured from a local run with the seeded demo data.

**Storefront**

| Home | Catalogue |
|---|---|
| ![Storefront home](docs/screenshots/storefront-home.png) | ![Catalogue with category filter and sorting](docs/screenshots/storefront-catalogue.png) |

| Product detail (variants, stock, add to cart) | Customer order (status timeline, COD payment) |
|---|---|
| ![Product detail](docs/screenshots/product-detail.png) | ![Customer order detail](docs/screenshots/customer-order.png) |

**Back office**

| Orders | Order detail (promotion, VNPay payment) |
|---|---|
| ![Admin order list](docs/screenshots/admin-orders.png) | ![Admin order detail](docs/screenshots/admin-order-detail.png) |

| Inventory per warehouse | Shipping configuration (parcel limits, carriers) |
|---|---|
| ![Inventory](docs/screenshots/admin-inventory.png) | ![Shipping configuration](docs/screenshots/admin-shipping.png) |

| Business settings with change history | Mobile |
|---|---|
| ![Business settings](docs/screenshots/admin-settings.png) | <img src="docs/screenshots/mobile-home.png" alt="Storefront on mobile" width="260"> |

## Architecture

```
frontend/  Next.js 16 (App Router) · TypeScript · Tailwind 4 · TanStack Query · openapi-fetch (types generated from the API)
   └─ /bff  Backend-for-frontend: JWT kept in httpOnly cookies, Origin check on writes, client IP forwarding
backend/   ASP.NET Core 10 Web API · EF Core 10 (SQL Server) · Redis · SignalR · FluentValidation · AutoMapper · Polly
   ├─ Modules/<Module>/      one folder per business module (controller, service, rules, entities, DTOs)
   ├─ Common/                domain events + transactional outbox, money, pagination, realtime hints
   └─ Infrastructure/        DI registration, background workers, email, geocoding, storage
backend.Tests/  xUnit — workflow tests through the real DI container on SQLite (fakes only for Redis, carriers, gateways)
```

Design notes worth reading in the code:

- **One rule, one place** — pure rule classes (`CheckoutPricing`, `ProductAvailability`, `VoucherUsabilityRules`,
  `OrderCompletionRules`, …) called by every flow; services only orchestrate load → rule → save → event.
- **Extension points instead of switches** — `IShippingProvider`, `IPaymentProvider`, `IEmailSender`,
  `IDomainEventHandler<T>`, `ICarrierTrackingSource`; adding a carrier is a new folder plus one `Add<Carrier>Carrier()` call.
- **Side effects through the outbox** — notifications, realtime hints and image deletion are dispatched from domain
  events committed in the same transaction as the change.
- **Safe by default** — owner / scope checks inside queries, idempotency keys and unique indexes on every money or stock
  effect, optimistic concurrency and row locks where two requests can race, fail closed on missing configuration.
- **Business values are configuration** — timeouts, windows and fees live in admin-editable business settings and are
  snapshotted onto the record they affect.

More detail: [docs/architecture.md](docs/architecture.md) and the design notes in [docs/design](docs/design).

### Where to start reading

| To see… | Read |
|---|---|
| How an order total is computed and re-checked when the order is placed | [`CheckoutPricing`](backend/Modules/Checkout/CheckoutPricing.cs), [`PromotionEngine`](backend/Modules/Promotions/Promotion/PromotionEngine.cs), [tests](backend.Tests/Pricing/CheckoutPricingTests.cs) |
| How an online payment is confirmed (signed IPN, QueryDR reconciliation, never the browser redirect) | [`VnPayService`](backend/Modules/Payments/VnPay/VnPayService.cs), [tests](backend.Tests/Payments/VnPayTests.cs), [failure paths](backend.Tests/Payments/OnlinePaymentFailurePathTests.cs) |
| How side effects are committed with the change that caused them | [`DomainEventOutboxInterceptor`](backend/Common/Events/DomainEventOutboxInterceptor.cs), [`DomainEventOutbox`](backend/Common/Events/DomainEventOutbox.cs) |
| How a carrier plugs in | [`IShippingProvider`](backend/Modules/Shippings/IShippingProvider.cs) and its adapters in [`Providers/`](backend/Modules/Shippings/Providers) (GHN, Lalamove, EasyPost) |
| A whole flow tested end to end (order → parcel → delivery → cash remittance) | [`CodWorkflowTests`](backend.Tests/Payments/CodWorkflowTests.cs) |
| How the browser talks to the API without seeing the JWT | [`bff/[...path]/route.ts`](frontend/src/app/bff/[...path]/route.ts) |

## How this project was built

I built this project with an AI coding assistant (Claude Code) as a pair programmer; commits it helped write carry a
`Co-Authored-By` line. My part was deciding what the shop must do and how the system is shaped:

- the scope and the business rules — for example, money is never edited in place (corrections are compensating
  entries with who / when / why), every mixed payment option is a shop setting that can be switched off, and
  business values such as timeouts and fees are admin-editable and snapshotted onto the records they affect;
- the architecture — one module per business area, extension points instead of switches, side effects through an
  outbox, a backend-for-frontend so tokens never reach the browser;
- reviewing and testing the changes, including runs against the VNPay sandbox and the GHN / Lalamove test
  environments.

## Running locally

Requirements: .NET 10 SDK, Node.js 24+, Docker.

```bash
# 1. SQL Server + Redis
cp .env.example .env            # set MSSQL_SA_PASSWORD
docker compose up -d

# 2. Backend (http://localhost:5062, Swagger at /swagger)
cd backend
cp appsettings.Example.json appsettings.json
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,1433;Database=Ecommerce;User ID=sa;Password=<MSSQL_SA_PASSWORD>;TrustServerCertificate=True"
dotnet user-secrets set "Jwt:Key" "<at least 32 random characters>"
dotnet user-secrets set "CloudinarySettings:CloudName" "<cloud name>"   # required: the development seeder needs it; ApiKey / ApiSecret only for upload
dotnet tool install --global dotnet-ef
dotnet ef database update
dotnet run --launch-profile http

# 3. Frontend (http://localhost:3000)
cd ../frontend
cp .env.example .env.local
npm ci
npm run dev
```

Optional sandbox keys (all through user-secrets, never committed): `VnPay:*`, `GHN:*`, `Lalamove:*`, `EasyPost:*`,
`Mapbox:AccessToken`, `Smtp:*` / `Resend:ApiKey`. Without them the related feature reports that it is not configured.

### Demo accounts and what works without sandbox keys

The first migration seeds a small demo catalogue and three accounts (`admin` — Admin, `customer02` — customer,
`minh` — customer) whose sign-in is disabled. In Development, set one password for all three and restart the backend:

```bash
dotnet user-secrets set "DevSeed:DemoUserPassword" "<a password you choose>"
```

| Works out of the box | Needs a sandbox account |
|---|---|
| Storefront, product pages, cart, wishlist, sign-in, registration (verification links are written to the backend log when no mail provider is configured), account pages, admin back office (catalogue, promotions, users, settings, inventory, reports) | Shipping quotes and labels at checkout (`GHN:*` staging token / `Lalamove:*` sandbox), online payment (`VnPay:*` sandbox), image upload (`CloudinarySettings:*`), address geocoding (`Mapbox:AccessToken`) |

Placing an order needs at least one carrier that can quote the route (GHN staging is free to sign up for) and a payment
method: VNPay sandbox, or cash on delivery once `Payments:Cod` is enabled for that carrier.

A larger demo catalogue (31 products in 9 categories, 2–3 photos each) can be added with
`DevSeed:DemoCatalog:Enabled=true` and Cloudinary credentials: see [docs/deploy-free.md](docs/deploy-free.md), step 4.

## Deployment

- Free public demo (Vercel + Render + Azure SQL free offer + Redis Cloud): [docs/deploy-free.md](docs/deploy-free.md).
- Container image for the API: [backend/Dockerfile](backend/Dockerfile) (configuration through environment variables).

## Tests

```bash
dotnet test backend.Tests             # 1,203 backend tests (unit + end-to-end workflows on SQLite)
cd frontend && npm test               # 303 frontend tests (Vitest + Testing Library)
npm run typecheck && npm run lint
```

## Project layout

| Path | Contents |
|---|---|
| `backend/Modules` | Auth, Users, Catalogs, Promotions, Campaigns, Checkout, Orders, Payments, Fulfillment, Shipping, Inventory, Warehouses, AfterSales, Invoices, Procurement, Reviews, Reports, Chat, Notifications, Settings, Statistics |
| `backend/Migrations` | EF Core migrations |
| `backend/tools` | endpoint inventory and coverage summary scripts |
| `frontend/src/app` | routes: storefront `(shop)`, auth `(auth)`, back office `admin`, `bff` proxy |
| `frontend/src/features` | one folder per feature (API hooks, rules, components) |
| `frontend/docs` | frontend architecture and screen plan |

## Credits

Demo product photos are CC0 / public-domain images found through [Openverse](https://openverse.org) (mostly from
StockSnap, also Flickr, Wikimedia Commons and rawpixel); each photo's source page is listed in
[`backend/Data/Seed/demo-catalog.json`](backend/Data/Seed/demo-catalog.json). Product names, prices and descriptions are
made up for the demo.
