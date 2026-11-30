# Free demo deployment

A public demo for a handful of visitors at a time, on free plans only. Cost: 0. Trade-off: the first request after a
quiet period is slow (the API host and the database wake up), so open the site a minute before you show it.

```
Browser ──► Vercel (Next.js storefront + /bff)  ──server-side──►  Render (ASP.NET Core API, Docker)
                                                                     ├─► Azure SQL Database (free offer)
                                                                     ├─► Redis Cloud (free database)
                                                                     └─► Cloudinary, GHN staging, VNPay sandbox
```

The browser only ever talks to the Vercel domain; the `/bff` routes call the API from the server, so there is no
cross-site cookie or CORS problem even though the two parts live on different domains.

| Part | Service | Free plan limits that matter here |
|---|---|---|
| Frontend | Vercel Hobby | non-commercial use; long-lived connections (live notifications) may be cut, the rest works |
| API | Render web service, free | sleeps after ~15 min without traffic; the next request waits ~1 min while it starts |
| Database | Azure SQL Database free offer | 100,000 vCore seconds + 32 GB per month; pauses when idle and resumes on the next query |
| Cache | Redis Cloud free database | 30 MB, plain (non-TLS) endpoint |
| Images | Cloudinary free plan | product photos and uploads |

Background workers (unpaid-order expiry, reconciliation, outbox) only run while the API is awake, so the database can
pause between visits and the monthly allowance is enough for a demo.

## 1. Push the repository
Push this repository to GitHub. Render and Vercel deploy from it.

## 2. Database: Azure SQL Database (free offer)
1. Azure portal → **SQL databases → Create** → apply the **free offer** (a card is needed for identity verification;
   the free offer itself costs nothing).
2. Behaviour when the free limit is reached: **Auto-pause the database until next month** (never "continue with
   charges").
3. Create a new server with SQL authentication (admin login + strong password). Region close to Render's (e.g.
   Southeast Asia with Render Singapore).
4. Server → **Networking**: allow Azure services, and add your own IP (needed for step 4). Render's outbound IPs are
   listed on the Render service page (Connect → Outbound); add them too, or allow all IPs for the demo only.
5. Copy the ADO.NET connection string and fill in the password:
   `Server=tcp:<server>.database.windows.net,1433;Initial Catalog=<db>;User ID=<login>;Password=<password>;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;`
   `Connection Timeout=60` gives a paused database time to resume.

## 3. Cache: Redis Cloud
redis.io → free database → note the **public endpoint** (host and port) and the default user's **password**.
(The API connects without TLS; providers that require TLS, such as Upstash, need a code change.)

## 4. Create the schema and the demo data (from your machine)
All commands run in `backend/` in **one PowerShell window** (the variables last until the window is closed). Startup
validates its configuration, so the design-time tools need the connection string and a JWT key too.
```powershell
cd backend
dotnet tool install --global dotnet-ef                                  # once
$env:ConnectionStrings__DefaultConnection = "<Azure connection string>"
$env:Jwt__Key = "<any 32+ characters, only for this local run>"
dotnet ef database update                                               # a paused database: wait a minute, run again
```
The first migration creates the schema, a small demo catalogue and three demo accounts whose sign-in is disabled.
Then run the backend **once in Development** against the Azure database. It sets the demo accounts' password, the
demo shipping setup (warehouse methods and carriers, packaging specs, warehouse / address wards) and, when enabled,
the larger demo catalogue with photos. Set the GHN variables **before** this run: warehouses are only linked to a
carrier that is configured at that moment (otherwise enable GHN per warehouse later in the back office, Shipping).
```powershell
$env:DevSeed__DemoUserPassword = "<demo password>"
$env:CloudinarySettings__CloudName = "<cloud name>"
$env:CloudinarySettings__ApiKey = "<api key>"
$env:CloudinarySettings__ApiSecret = "<api secret>"
$env:GHN__TokenApi = "<GHN staging token>"
$env:GHN__ShopId = "<GHN staging shop id>"
$env:DevSeed__DemoCatalog__Enabled = "true"          # optional: 31 products with CC0 photos (Data/Seed/demo-catalog.json)
dotnet run --launch-profile http
```
Wait for `DevSeed:Shipping: …` (and `DevSeed:DemoCatalog: …`), then stop it with Ctrl+C: once it is up, the background
workers keep polling the database. Running it again is safe (existing rows and SKUs are skipped). The demo catalogue
also hides the internal packing test products (`DEV-` SKUs) from the storefront.

The deployed API runs in Production with `DemoData__AllowOutsideDevelopment=true`, which allows a database that
contains the demo rows. Never use that setting for a real shop.

## 5. API: Render
1. Render → **New → Web Service** → this repository → language **Docker**, region **Singapore** (next to the
   database), root directory `backend`, instance type **Free**, health check path `/health/live`.
   (`render.yaml` also works as a Blueprint, but it does not pin a region.)
2. Environment variables:

| Variable | Value |
|---|---|
| `ConnectionStrings__DefaultConnection` | Azure connection string (step 2) |
| `Jwt__Key` | a new value of 32+ random characters (not the one used locally) |
| `RedisSettings__Host` / `__Port` / `__Password` | Redis Cloud endpoint (step 3), host without `:port` |
| `CloudinarySettings__CloudName` / `__ApiKey` / `__ApiSecret` | **required**: the image service is part of many request paths |
| `GHN__TokenApi` / `GHN__ShopId` | **required to check out**: shipping fees are live carrier quotes (staging by default) |
| `Payments__Cod__ShippingProviders__0` | `GHN` — cash on delivery is only offered for carriers listed here |
| `DemoData__AllowOutsideDevelopment` | `true` |
| `Email__Provider` | `Log` (links written to the log) or `Smtp` + `Smtp__Username` / `Smtp__Password` (Gmail app password) |
| `Email__FrontendBaseUrl` | `https://<project>.vercel.app` (after step 6) |
| `Cors__AllowedOrigins__0` | `https://<project>.vercel.app` (after step 6) |
| `Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command` | optional: `Warning` hides every SQL statement from the log |

3. Deploy, then open `https://<service>.onrender.com/health/ready`: `database` and `redis` should be `Healthy`.

## 6. Storefront: Vercel
1. Vercel → **Add New → Project** → this repository → **Root Directory `frontend`** (framework detected: Next.js).
2. Environment variables (type the values: no quotes, spaces or trailing line breaks — they are validated as URLs):

| Variable | Value |
|---|---|
| `BACKEND_URL` | `https://<service>.onrender.com` |
| `APP_ORIGIN` | the exact production domain Vercel assigns (Project → Domains), e.g. `https://<project>-<suffix>.vercel.app` |
| `TRUSTED_PROXY_HOPS` | `0` |
| `NEXT_PUBLIC_DEMO_MODE` | `true` (shows the "demo, no real sales" banner) |
| `NEXT_PUBLIC_SHOP_NAME` | shop name shown in the header |
| `NEXT_PUBLIC_DEMO_CUSTOMER` | optional, shown on the sign-in page in demo mode, e.g. `minh / <demo password>` |
| `NEXT_PUBLIC_DEMO_ADMIN` | optional, same for the back office, e.g. `admin / <admin demo password>` (anyone can read it: keep a private admin account too) |

3. Deploy, then put the same domain into Render's `Cors__AllowedOrigins__0` and `Email__FrontendBaseUrl`.
   Sign-in and every other write only work on the `APP_ORIGIN` domain: the BFF refuses writes from another origin
   (CSRF check), so share that domain, not the other aliases Vercel lists.

## 7. Payments and other sandbox integrations
| Feature | Render variables | Register at the provider |
|---|---|---|
| VNPay sandbox payment | `VnPay__TmnCode`, `VnPay__HashSecret`, `VnPay__ReturnUrl` = `https://<project>.vercel.app/checkout/result` | IPN URL `https://<service>.onrender.com/api/payments/vnpay/ipn` |
| GHN delivery updates | `GHN__WebhookToken` | webhook `https://<service>.onrender.com/api/webhooks/ghn` with the header `WebhookToken` |
| Address geocoding | `Mapbox__AccessToken` | — |

Without the VNPay variables the order is still placed but stays "waiting for payment" (it expires after the unpaid
timeout). Cash on delivery also needs the order total under the shop's COD limit (business setting, default
5,000,000 ₫; editable in the back office settings).

## 8. Smoke test
1. `/health/live` → 200, `/health/ready` → `Healthy`.
2. Storefront: product list with photos, product page, add to cart.
3. Sign in with a demo customer, check out: a shipping fee appears; pay by cash on delivery or VNPay sandbox.
4. Admin: the order appears in the order list.

## Tips
- Open the site about a minute before an interview so both the API and the database are awake.
- The three demo accounts share one password: after the first sign-in, give `admin` its own password; share only the
  customer account, and show the back office in screenshots or a video.
- Check the Azure SQL "Free amount remaining" metric and keep a 1 USD budget alert on the subscription.
