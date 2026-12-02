# Project State

**Last Updated:** 2026-12-02  
**Current Phase:** PG Staff Management & Multi-Environment Setup (Completed)

## Stack & Configuration
- **Backend:** ASP.NET Core Web API (`net10.0`) at `backend/PgManagement.Api.csproj` (`http://localhost:5086` locally; `http://+:8080` in `backend/Dockerfile`)
- **ORM & Database:** Entity Framework Core 10.0.15 with PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4) via `UseNpgsql`, supporting both `ConnectionStrings:DefaultConnection` and Render's `DATABASE_URL` URI (`postgres://` / `postgresql://`).
- **CORS:** `Cors:AllowedOrigins` merged with comma-separated `FRONTEND_URL` environment variable in `backend/Program.cs`.
- **Auth & Security:** JWT Bearer + `BCrypt.Net-Next` 4.2.0; HTTP-only `pgms_token`, `pgms_admin_owner_id`, and `pgms_flash` cookies in Express BFF with `trust proxy` enabled and production HTTPS `secure` / `sameSite` handling (`frontend/middleware/cookieConfig.js`).
- **Frontend BFF:** Node.js + Express 5 + EJS + Bootstrap 5.3 at `frontend/server.js` (`http://localhost:3000`).

## Implemented Phases
### Phase 1: Entities, Database & Multi-Tenant RBAC
- 10 domain entities (`User`, `PgProperty`, `ManagerAssignment`, `Room`, `Bed`, `AdvanceBooking`, `GuestStay`, `RentInvoice`, `PaymentTransaction`, `CommunicationLog`) with `PgOwnerId` + `PropertyId` isolation via `AppDbContext` global query filters.
- `JwtTokenService`, `TenantContextService`, `TenantResolutionMiddleware`, `AuthController`, `UsersController`, `InitialCreate` migration, and `DbSeeder`.

### Phase 2: Occupancy Matrix, Advance Bookings & Guest Check-In
- `PropertiesController`, `RoomsController` (`GET /api/rooms/occupancy`), `BedsController`, `BookingsController` (locking beds to `Reserved`), and `GuestsController` / `GuestCheckInService` (booking conversion, direct walk-in check-in, check-out, `SuperAdmin` owner-selection).

### Phase 3: Pro-Rata Billing, Scheduled Invoices, Late Fees & Razorpay
- `RentCalculationService` (pro-rata rent calculation, idempotent monthly batch & single-stay invoices, grace-period daily late fees) and `MonthlyBillingHostedService` (1st-of-month invoice generation + daily overdue/late-fee updates).
- `RazorpayService`, `InvoicesController` (`POST /api/invoices/{id}/razorpay-order`, manual payments, charge edits), and `WebhooksController` (`POST /api/webhooks/razorpay` with constant-time HMAC-SHA256 verification and idempotent `PaymentTransaction` capture).

### Phase 4: Express BFF, HTTP-Only Cookie Auth & Role Dashboards
- **Middleware & BFF Client:** `frontend/services/apiClient.js`, `frontend/middleware/authMiddleware.js` (`pgms_token` HTTP-only cookie + `requireAuth`/`requireRole`), and `frontend/middleware/flash.js`.
- **Routes:** `authRoutes.js`, `adminRoutes.js`, `ownerRoutes.js`, `managerRoutes.js`, `guestRoutes.js`, and shared `opsRoutes.js`.
- **Responsive EJS + Bootstrap 5 Dashboards:**
  - `SuperAdmin` (`/admin`): Owner switcher (`X-Owner-Id` scope), Owner/Manager/Property/Room management, Bed Map, Billing, Communications.
  - `PgOwner` (`/owner`): Properties/Rooms, Manager access management, Bed Map, Bookings/Guests, Billing & Pro-Rata calculator, Communications.
  - `PgManager` (`/manager`): Interactive Bed Map (Book, Walk-In Check-In, Booking Check-In, Check-Out, Maintenance), Bookings, Guest Registration, Property Billing, Communications.
  - `Guest` (`/guest`): Active stay details, Invoices, **Pay Rent Online** (Razorpay Checkout + dev HMAC-SHA256 webhook simulation modal), and Payment Receipts.

### Phase 5: Meta WhatsApp Cloud API, SMTP Email, Daily Reminders & Festival Broadcast
- **Delivery Services:** `MetaWhatsAppService` (`backend/Services/MetaWhatsAppService.cs`) calling Meta Graph API `/{ApiVersion}/{PhoneNumberId}/messages` and `SmtpEmailService` (`backend/Services/SmtpEmailService.cs`) using `System.Net.Mail.SmtpClient` (both with `SimulateWhenDisabled` fallback for local dev).
- **Daily Background Worker:** `DailyNotificationHostedService` (`backend/Services/DailyNotificationHostedService.cs`) + `CommunicationService` (`backend/Services/CommunicationService.cs`) sending idempotent **T-3 due-date rent reminders**, **overdue rent alerts**, and **automated guest birthday wishes** across WhatsApp & Email.
- **Festival Broadcast Endpoint & UI:** `CommunicationsController` (`GET /api/communications`, `POST /api/communications/festival-broadcast`, `POST /api/communications/run-daily-jobs`) and shared `frontend/views/partials/communications-section.ejs` across SuperAdmin, PgOwner, and PgManager dashboards.

### Cloud Deployment Prep: Render + PostgreSQL
- **PostgreSQL Provider & Migration:** Replaced `Microsoft.EntityFrameworkCore.SqlServer` with `Npgsql.EntityFrameworkCore.PostgreSQL` (`10.0.*` / `10.0.4`), updated `backend/Program.cs` to use `UseNpgsql` (with `DATABASE_URL` URI-to-Npgsql connection string parsing), updated `backend/appsettings.json`, removed old SQL Server migrations, and generated a fresh PostgreSQL `20261201180633_InitialCreate` migration.
- **Containerization:** Added multi-stage `backend/Dockerfile` (`mcr.microsoft.com/dotnet/sdk:10.0` build -> `mcr.microsoft.com/dotnet/aspnet:10.0` runtime) listening on `http://+:8080` and exposing port `8080`, plus `backend/.dockerignore`.
- **CORS & Production BFF Cookies:** Updated `backend/Program.cs` CORS to include origins from `FRONTEND_URL`. Enabled `app.set('trust proxy', 1)` in `frontend/server.js` and centralized cookie attributes in `frontend/middleware/cookieConfig.js` (honoring `COOKIE_SECURE`, `COOKIE_SAMESITE`, and `NODE_ENV=production` defaults for both `res.cookie` and `res.clearCookie` across auth and flash cookies).

### PG Staff Management (2026-12-02)
- **Database & API:** Added `Staff` entity (`ITenantEntity`), `StaffRole` enum, `20261202055346_AddStaffManagement` PostgreSQL migration, and `StaffController` (`GET/POST/PUT/PATCH status/DELETE`) protected by `SuperAdmin,PgOwner` roles with Indian 10-digit mobile validation.
- **Owner UI:** Added **Staff** navigation/tab in PG Owner dashboard (`frontend/views/partials/staff-section.ejs`, `frontend/routes/ownerRoutes.js`, `frontend/public/js/app.js`) with KPI summary cards (Total Staff, Active Staff, Total Monthly Staff Payroll), search/role/status filters, Add/Edit modal with Indian mobile auto-formatting, and quick Active/Inactive toggle.

---

## Final Codebase Audit Report (2026-12-01)

### 1. Requirement Coverage Summary
1. **Hierarchical RBAC & Admin Owner Selection:** **Implemented** in backend (`UsersController`, `TenantContextService`, `TenantResolutionMiddleware`, `AppDbContext` query filters) and frontend (`adminRoutes.js`, `ownerRoutes.js`, `managerRoutes.js`, `opsRoutes.js`).
2. **Guest Registration & Advance Booking with Bed Locking:** **Implemented** in backend (`BookingsController`, `GuestsController`, `GuestCheckInService`, `RoomsController`, `BedsController`) and frontend (`occupancy-grid.ejs`, `ops-modals.ejs`, `manager/dashboard.ejs`).
3. **Pro-Rata & Monthly Rent Calculation:** **Implemented** in backend (`RentCalculationService`, `MonthlyBillingHostedService`, `InvoicesController`) and frontend (`billing-section.ejs`).
4. **Online Rent Payment (Razorpay Checkout + Webhook):** **Implemented** in backend (`RazorpayService`, `InvoicesController.CreateRazorpayOrder`, `WebhooksController.RazorpayWebhook` with constant-time HMAC-SHA256 verification and idempotent capture) and frontend (`guest/dashboard.ejs`, `guestRoutes.js`, `app.js`).
5. **Payment Reminders & Birthday/Festival Wishes:** **Implemented** in backend (`MetaWhatsAppService`, `SmtpEmailService`, `CommunicationService`, `DailyNotificationHostedService`, `CommunicationsController`) and frontend (`communications-section.ejs`, `opsRoutes.js`).

### 2. Express-to-.NET Route & Placeholder Audit
- **Express-to-.NET Route Mapping:** **0 broken routes.** All BFF calls in `frontend/middleware/authMiddleware.js` and `frontend/routes/*.js` match existing controller endpoints and HTTP verbs in `backend/Controllers/*.cs`, and all EJS form `action` / `fetch()` targets resolve to mounted Express routes.
- **Placeholder / Stub Methods:** **0 `NotImplementedException`, `TODO`, or `FIXME` stubs** in `/backend` or `/frontend`.
- **Configurable Dev Simulation Fallbacks (non-stub, controlled via `appsettings.json`):**
  - `RazorpayService.CreateOrderAsync` (`Razorpay:AllowSimulatedOrders: true`) generates `order_sim_*` orders when property/default Razorpay keys are blank, paired with `POST /guest/invoices/:id/simulate-payment` sending a signed HMAC-SHA256 webhook to `/api/webhooks/razorpay`.
  - `MetaWhatsAppService.SendTextMessageAsync` (`WhatsApp:SimulateWhenDisabled: true`) and `SmtpEmailService.SendEmailAsync` (`Smtp:SimulateWhenDisabled: true`) log simulated deliveries as `Sent` when live credentials are not configured.

### 3. Missing UI Views & Remaining Polish Items
1. **SuperAdmin Guests & Bookings Tab (`frontend/views/admin/dashboard.ejs`):** `adminRoutes.js` fetches `guests` and `bookings`, but `admin/dashboard.ejs` has no dedicated `Guests` or `Bookings` tab (Admin can currently check in guests via `Bed Map` modals, but cannot pre-register unassigned guests or view/manage a dedicated guests/bookings table in `/admin`).
2. **SuperAdmin Manager Assignment & User Status Controls (`frontend/views/admin/dashboard.ejs`):** `adminRoutes.js` exposes `POST /admin/managers/:id/properties` and `POST /admin/users/:id/status`, but `admin/dashboard.ejs` renders read-only tables for Owners and PG Managers without forms/buttons to edit manager property assignments or toggle active/inactive status.
3. **Owner Pre-Register Guest, Guest Status & `Bill Now` Controls (`frontend/views/owner/dashboard.ejs`):** `owner/dashboard.ejs` (`tab=bookings`) lists bookings and guests with Check-Out, but lacks the Pre-Register Guest form (`POST /ops/guests/register`), a `Bill Now` button (`POST /ops/invoices/generate-for-stay`), and guest activate/deactivate buttons.
4. **Guest `DateOfBirth` Input in UI Forms (`frontend/views/partials/ops-modals.ejs`, `frontend/views/manager/dashboard.ejs`):** Backend `CreateUserRequest` and `GuestCheckInRequest` support `DateOfBirth` (required for `DailyNotificationHostedService` birthday wishes), but the Walk-In Check-In, Booking Conversion, and Pre-Register Guest UI forms omit the `dateOfBirth` date input.
5. **Pending Booking "Mark Paid" Button (`frontend/views/owner/dashboard.ejs`, `frontend/views/manager/dashboard.ejs`):** `opsRoutes.js` implements `POST /ops/bookings/:id/payment` (`PATCH /api/bookings/{id}/payment`), but neither dashboard renders a button to mark a `Pending` booking as `Paid`.
6. **Property/Room Edit & Single-Bed Creation UI (`frontend/`):** Backend exposes `PUT /api/properties/{id}`, `PUT /api/rooms/{id}`, and `POST /api/beds`, which have no BFF routes or UI edit forms yet.
7. **Pro-Rata Check-Out Preview Fields (`frontend/views/partials/billing-section.ejs`):** Pro-Rata Preview form only accepts `agreedMonthlyRent`, `checkInDate`, and `billingMonth` (omitting optional `checkOutDate` and `stayId` fields supported by `POST /api/invoices/calculate-pro-rata`).
8. **Guest Notification Inbox & Notification Provider Settings UI:** `guest/dashboard.ejs` shows `Payment Receipts` (`PaymentTransaction`s) but not `CommunicationLogs`; `WhatsApp` (`type: "text"`, no Meta template payload builder yet) and `Smtp` credentials are managed in `backend/appsettings.json` with no UI settings page.

