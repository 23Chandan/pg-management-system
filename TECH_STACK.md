# PG Management System (PGMS Pro) — Technology Stack

## 1. Overview
- **Project Name:** PG Management System (`PGMS Pro` / `PgManagement.Api` + `frontend`)
- **Purpose:** Multi-tenant Paying Guest (PG) & hostel operations platform supporting `SuperAdmin`, `PgOwner`, `PgManager`, and `Guest` roles, visual room/bed occupancy matrices, two-mode guest onboarding (desk walk-in & WhatsApp self-onboarding), Anniversary & 1st-of-Month pro-rata billing, Cashfree & Direct UPI payments with WhatsApp screenshot verification, automated PDF receipt delivery, and profit/expense ledgers.
- **High-Level Architecture:**
  - **Backend API (`/backend`):** ASP.NET Core Web API (`.NET 10`) serving RESTful JSON endpoints, PDF generation, background workers, and webhooks.
  - **Frontend BFF (`/frontend`):** Node.js + Express 5 + EJS Backend-for-Frontend (`server.js`) managing HTTP-only cookie sessions, CSRF/CSP security headers, proxy endpoints, and responsive desktop/mobile UI.
  - **Database:** PostgreSQL 16 (local Docker `pgms-postgres` container; production Supabase PostgreSQL via `DATABASE_URL`).
  - **External Integrations:** Meta WhatsApp Cloud API (`v21.0`) + `wa.me` click-to-chat fallback, Cashfree Payment Gateway (`v2023-08-01`), Razorpay (legacy/optional), Direct UPI (`upi://pay` + QR), Google Maps Places / OpenStreetMap Nominatim + Leaflet, and SMTP Email.

---

## 2. Backend (`/backend`)
- **Runtime & SDK:** `.NET 10` (`<TargetFramework>net10.0</TargetFramework>`, local SDK `10.0.403`, Docker runtime `mcr.microsoft.com/dotnet/aspnet:10.0`)
- **Framework:** ASP.NET Core Web API (`PgManagement.Api.csproj`)
- **ORM & Database Provider:** Entity Framework Core + Npgsql PostgreSQL (`UseNpgsql`) with dynamic per-request multi-tenant global query filters (`ITenantContext`, `TenantResolutionMiddleware`, `X-Owner-Id` SuperAdmin scoping).
- **Authentication & Security:**
  - JWT Bearer (`10`-minute token expiry, server-side `TokenVersion` `"tv"` claim revocation in `JwtBearerEvents.OnTokenValidated`, `ClockSkew = TimeSpan.Zero`)
  - Password hashing via `BCrypt.Net-Next`
  - ASP.NET Core Data Protection (`IPropertySecretProtector`, keys persisted to `App_Data/dp-keys`) for encrypting per-property gateway secrets at rest
  - HMAC-SHA256 signed public receipt/payment tokens (`IPublicPaymentTokenService`) and fixed-window rate limiting (`PublicPay`, auth endpoints)
- **PDF & QR Generation:**
  - `QuestPDF` (Community license) for mobile-first Emerald Payment Receipt PDFs (`InvoicePdfService`)
  - `QRCoder` for embedding verification QR codes in generated PDFs
- **Background Workers (`IHostedService`):**
  - `MonthlyBillingHostedService` — 1st-of-month invoice generation & daily overdue/late-fee evaluation
  - `DailyNotificationHostedService` — T-2 pre-due reminders, due-day reminders, overdue alerts, and guest birthday wishes
  - `OnboardingHoldExpiryHostedService` — expires 48-hour self-onboarding bed holds
- **NuGet Packages (`backend/PgManagement.Api.csproj`):**
  - `BCrypt.Net-Next` — `4.2.0`
  - `Microsoft.AspNetCore.Authentication.JwtBearer` — `10.0.15`
  - `Microsoft.AspNetCore.OpenApi` — `10.0.14`
  - `Microsoft.EntityFrameworkCore.Tools` — `10.0.15`
  - `Npgsql.EntityFrameworkCore.PostgreSQL` — `10.0.*` (runtime `10.0.4` / EF runtime `10.0.15`)
  - `QRCoder` — `1.10.0`
  - `QuestPDF` — `2026.9.2`

---

## 3. Frontend (`/frontend`)
- **Runtime:** Node.js `v22.20.0` (Docker `node:22-alpine`)
- **Server & Templating:** Express `5.3.0` + EJS `7.0.2` (SSR views & partials under `frontend/views/`)
- **Session, Auth & Security Middleware:**
  - HTTP-only cookies (`pgms_token`, `pgms_admin_owner_id`, `pgms_flash`) via `cookie-parser`, `trust proxy`, `noCacheProtectedRoutes`, `csrfOriginCheck`, `express-rate-limit`, and `helmet` CSP
  - 10-minute inactivity auto-logout with 9-minute warning modal (`public/js/idle-timeout.js`)
- **Styling & UI Frameworks (CDN + Local CSS):**
  - Bootstrap `5.3.3` (`bootstrap.min.css` & `bootstrap.bundle.min.js`) + Bootstrap Icons `1.11.3`
  - Tailwind CSS CDN (with `preflight: false` utility support)
  - Google Fonts (`Inter` 400/500/600/700)
  - Zero-flicker Light / Dark / System (`Auto`) theme system (`public/css/theme.css`, `public/css/pro-theme.css`, `public/css/app.css`, `public/js/theme.js`)
  - PWA-ready `manifest.json` + safe-area mobile bottom navigation & offcanvas drawers
- **Client-Side Libraries:**
  - `Lucide Icons` (`https://unpkg.com/lucide@latest`)
  - `Chart.js` `4.4.4` (Owner Revenue vs. Expense charts)
  - Cashfree JS SDK v3 (`https://sdk.cashfree.com/js/v3/cashfree.js`)
- **npm Dependencies (`frontend/package.json`):**
  - `axios` — `^1.21.1`
  - `cookie-parser` — `^1.4.7`
  - `dotenv` — `^18.0.10`
  - `ejs` — `^7.0.2`
  - `express` — `^5.3.0`
  - `express-rate-limit` — `^8.7.6`
  - `helmet` — `^9.0.0`

---

## 4. Database & Storage
- **Relational Database:** PostgreSQL 16
  - **Local:** Docker container `pgms-postgres` on `localhost:5432` (`PgManagementDb`)
  - **Production:** Supabase PostgreSQL connected via `DATABASE_URL` URI (`SslMode.Require`)
- **Migrations:** Code-first EF Core Migrations under `backend/Migrations/` (latest: `20261224052256_AddDbScreenshotStorageAndPhoneNormalization`)
- **Binary & File Storage:**
  - **Property Photos (`PropertyImages`):** Stored in PostgreSQL (`bytea ImageData`, `ContentType`, `SortOrder`, `IsCover`), streamed via `GET /api/public/property-images/{imageId}`.
  - **UPI QR Codes (`PropertyPaymentSettings`):** Stored in PostgreSQL (`bytea UpiQrImageData`, `UpiQrContentType`), streamed via `GET /api/properties/{propertyId}/payment-settings/qr`.
  - **WhatsApp Payment Screenshots (`PaymentTransactions` & `OnboardingPayments`):** Stored in PostgreSQL (`bytea ScreenshotImageData`, `ScreenshotContentType`, `GuestPhoneNormalized`), streamed via `GET /api/payments/{id}/screenshot` (proxied with auth cookie in `frontend/server.js`).
  - **Private KYC ID Proofs:** Stored via `IPrivateFileStorageService` under `App_Data/private-idproofs`.

---

## 5. External Integrations & APIs
- **Meta WhatsApp Cloud API (`v21.0`):**
  - Graph API `POST /{ApiVersion}/{PhoneNumberId}/messages`, `POST /{PhoneNumberId}/media` (QR/PDF upload), `GET /{mediaId}` (incoming screenshot download), and `GET/POST /api/webhooks/whatsapp`.
  - **Configured Approved Templates (`appsettings.json`):**
    - `pg_guest_welcome_onboarding`
    - `pg_rent_payment_reminder`
    - `pg_rent_rule_notice`
    - `pg_gateway_payment_link` (exclusive Cashfree mode)
    - `pg_upi_qr_verification_request` (exclusive Direct UPI QR + screenshot mode)
    - `pg_payment_receipt_pdf` (tokenized PDF receipt delivery)
    - `pg_overdue_payment_reminder` (`{{1}}–{{9}}` overdue reminder)
  - Supports `WaLink` (`https://wa.me/...`) click-to-chat fallback whenever Meta Cloud API is disabled or returns an error.
- **Cashfree Payment Gateway (`v2023-08-01`):**
  - Orders API (`POST /pg/orders`, `GET /pg/orders/{orderId}`), Payment Links API, JS SDK v3 checkout, and signed webhook (`POST /api/webhooks/cashfree`). Supports `SANDBOX` and `LIVE` environments.
- **Razorpay (Legacy / Optional):** Orders & HMAC-SHA256 webhook (`POST /api/webhooks/razorpay`).
- **Direct UPI:** Dynamic `upi://pay?pa=...&pn=...&am=...&cu=INR` deep links, QR code preview, and incoming WhatsApp screenshot verification workflow.
- **Maps & Geocoding:** Google Maps Places Autocomplete (`GOOGLE_MAPS_API_KEY`) with OpenStreetMap Nominatim + Leaflet fallback.
- **Email / SMTP:** `System.Net.Mail.SmtpClient` (`SmtpEmailService`, default `smtp.gmail.com:587`) for rent reminders, overdue alerts, and birthday wishes.

---

## 6. Infrastructure, Hosting & DevOps
- **Containers:**
  - `backend/Dockerfile` — Multi-stage `mcr.microsoft.com/dotnet/sdk:10.0` -> `mcr.microsoft.com/dotnet/aspnet:10.0` (non-root `$APP_UID`, port `8080`, `/app/App_Data`, `/app/dp-keys`, `/app/wwwroot/uploads`).
  - `frontend/Dockerfile` — `node:22-alpine` (non-root `node` user, port `3000`).
  - `docker-compose.prod.yml` — Local/containerized production orchestration.
- **Hosting:**
  - **Render:** Separate Backend API (`PgManagement.Api`) and Frontend BFF (`pgms-web` at `https://pg-management-app-0byq.onrender.com`) web services.
  - **Supabase:** Managed PostgreSQL database.
- **Git Branching Workflow:** Feature/fix work committed on `dev` and promoted via `--no-ff` merge to `main` for Render production deployment.
- **Key Environment Variable Names (secrets omitted):**
  - **Backend:** `ASPNETCORE_ENVIRONMENT`, `DATABASE_URL`, `ConnectionStrings__DefaultConnection`, `PG_TRUST_SERVER_CERTIFICATE`, `App__FrontendUrl`, `FRONTEND_URL`, `Cors__AllowedOrigins__0`, `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience`, `Jwt__ExpiryMinutes`, `Onboarding__FileSigningSecret`, `CASHFREE_ENV`, `CASHFREE_APP_ID`, `CASHFREE_SECRET_KEY`, `CASHFREE_WEBHOOK_SECRET`, `WHATSAPP_PROVIDER`, `WHATSAPP_ENABLED`, `WHATSAPP_API_VERSION`, `WHATSAPP_PHONE_NUMBER_ID`, `WHATSAPP_ACCESS_TOKEN`, `WhatsApp__WebhookVerifyToken`, `WhatsApp__Templates__*`, `Notifications__ReminderDaysBeforeDue`
  - **Frontend:** `NODE_ENV`, `PORT`, `APP_BASE_URL`, `API_BASE_URL`, `FRONTEND_URL`, `COOKIE_SECURE`, `COOKIE_SAMESITE`, `GOOGLE_MAPS_API_KEY`

---

## 7. Development Tools
- **Solution & IDEs:** `PgManagement.slnx`, Visual Studio (`.vs`), VS Code / Antigravity AI workspace.
- **Local Services & Testing:**
  - Docker (`pgms-postgres` PostgreSQL 16 container)
  - `backend/PgManagement.Api.http` for REST endpoint testing
  - `tests/PgManagement.Api.Tests` test project
  - `dotnet ef` CLI (`10.0.2` tools) for EF Core migrations & database updates
- **Documentation & AI Memory Protocol:**
  - `.antigravity/rules/memory-protocol.md`
  - `docs/PROJECT_STATE.md`, `docs/ARCHITECTURE.md`, `docs/CHANGELOG.md`
