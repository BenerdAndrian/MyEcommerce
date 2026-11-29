# Free demo deployment

A public demo for a handful of visitors at a time, on free plans only. Cost: 0. Trade-off: the first request after a
quiet period is slow (the API host and the database wake up), so open the site a minute before you show it.

```
Browser ──► Vercel (Next.js storefront + /bff)  ──server-side──►  Render (ASP.NET Core API, Docker)
                                                                     ├─► Azure SQL Database (free offer)
                                                                     ├─► Redis Cloud (free database)
                                                                     └─► Cloudinary / VNPay sandbox / GHN staging (optional)
```

The browser only ever talks to the Vercel domain; the `/bff` routes call the API from the server, so there is no
cross-site cookie or CORS problem even though the two parts live on different domains.

| Part | Service | Free plan limits that matter here |
|---|---|---|
| Frontend | Vercel Hobby | non-commercial use; long-lived connections (live notifications) may be cut, the rest works |
| API | Render web service, free | sleeps after ~15 min without traffic; the next request waits ~1 min while it starts |
| Database | Azure SQL Database free offer | 100,000 vCore seconds + 32 GB per month; pauses when idle and resumes on the next query |
| Cache | Redis Cloud free database | 30 MB, plain (non-TLS) endpoint |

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
The first migration creates the schema plus a small demo catalogue and three demo accounts whose sign-in is disabled.
```bash
cd backend
dotnet tool install --global dotnet-ef        # once
dotnet ef database update --connection "<Azure connection string>"
```
To let visitors sign in with the demo accounts, run the backend once locally in Development against the Azure
database: it sets one password for the demo accounts (and, if configured in your user-secrets, the demo shipping
setup and warehouse staff). Stop it once the log says the passwords were set.
```bash
# PowerShell
$env:ConnectionStrings__DefaultConnection = "<Azure connection string>"
$env:DevSeed__DemoUserPassword = "<demo password>"
dotnet run --launch-profile http
```
The deployed API runs in Production with `DemoData__AllowOutsideDevelopment=true`, which allows a database that
contains the demo rows. Never use that setting for a real shop.

## 5. API: Render
1. Render → **New → Blueprint** → this repository (uses `render.yaml`), or **New → Web Service** → Docker, root
   directory `backend`, plan **Free**, health check path `/health/live`.
2. Region: Singapore. Fill in the environment variables:

| Variable | Value |
|---|---|
| `ConnectionStrings__DefaultConnection` | Azure connection string (step 2) |
| `Jwt__Key` | 32+ random characters |
| `RedisSettings__Host` / `__Port` / `__Password` | Redis Cloud endpoint (step 3) |
| `Cors__AllowedOrigins__0` | `https://<project>.vercel.app` (after step 6) |
| `Email__FrontendBaseUrl` | `https://<project>.vercel.app` (links in emails) |
| `Email__Provider` | `Log` (links written to the log) or `Smtp` + `Smtp__Username` / `Smtp__Password` (Gmail app password) |
| `CloudinarySettings__*` | optional, for image upload |
| `Bootstrap__Admin__*` | optional: creates an Admin if none is active; remove the password after the first sign-in |
| `DemoData__AllowOutsideDevelopment` | `true` |

3. Deploy, then open `https://<service>.onrender.com/health/ready`: `database` and `redis` should be `Healthy`.

## 6. Storefront: Vercel
1. Vercel → **Add New → Project** → this repository → **Root Directory `frontend`** (framework detected: Next.js).
2. Environment variables:

| Variable | Value |
|---|---|
| `BACKEND_URL` | `https://<service>.onrender.com` |
| `APP_ORIGIN` | `https://<project>.vercel.app` (the exact production domain) |
| `TRUSTED_PROXY_HOPS` | `0` |
| `NEXT_PUBLIC_DEMO_MODE` | `true` (shows the "demo, no real sales" banner) |
| `NEXT_PUBLIC_SHOP_NAME` | shop name shown in the header |

3. Deploy, then put the Vercel domain into Render's `Cors__AllowedOrigins__0` and `Email__FrontendBaseUrl`.

## 7. Optional sandbox integrations
| Feature | Render variables | Register at the provider |
|---|---|---|
| VNPay sandbox payment | `VnPay__TmnCode`, `VnPay__HashSecret`, `VnPay__ReturnUrl` = `https://<project>.vercel.app/checkout/result` | IPN URL `https://<service>.onrender.com/api/payments/vnpay/ipn` |
| GHN staging shipping | `GHN__TokenApi`, `GHN__ShopId`, `GHN__WebhookToken` | webhook `https://<service>.onrender.com/api/webhooks/ghn` with the header `WebhookToken` |
| Address geocoding | `Mapbox__AccessToken` | — |
| Image upload | `CloudinarySettings__CloudName` / `__ApiKey` / `__ApiSecret` | — |

Without them the related feature says it is not configured; cash-on-delivery orders delivered by the shop's own staff
work without any external account (see README).

## 8. Smoke test
1. `/health/live` → 200, `/health/ready` → `Healthy`.
2. Storefront: product list, product page, add to cart.
3. Sign in with a demo customer, check out with cash on delivery (or VNPay sandbox).
4. Admin: the order appears in the order list.

## Tips
- Open the site about a minute before an interview so both the API and the database are awake.
- Share a demo **customer** account in the README; show the back office in a video instead of sharing the admin password.
- Check the Azure SQL "Free amount remaining" metric now and then.
