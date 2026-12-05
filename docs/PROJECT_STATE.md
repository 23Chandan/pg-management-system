# Project State

**Last Updated:** 2026-12-05  
**Current Phase:** Phase 6 — Commercial PG Operations & Profit Ledger (Completed)

## Stack & Configuration
- **Backend:** ASP.NET Core Web API (`net10.0`) at `backend/PgManagement.Api.csproj` (`http://localhost:5086` locally; `http://+:8080` in `backend/Dockerfile`)
- **ORM & Database:** Entity Framework Core 10.0.15 with PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4) via `UseNpgsql`, supporting both `ConnectionStrings:DefaultConnection` and Render's `DATABASE_URL` URI (`postgres://` / `postgresql://`).
- **CORS:** `Cors:AllowedOrigins` merged with comma-separated `FRONTEND_URL` environment variable in `backend/Program.cs`.
- **Auth & Security:** JWT Bearer (10-minute expiry, `"tv"` claim `TokenVersion` server-side revocation in `JwtBearerEvents.OnTokenValidated`, `POST /api/auth/logout`, `POST /api/auth/refresh`) + `BCrypt.Net-Next` 4.2.0; HTTP-only `pgms_token` (10-minute `maxAge`), `pgms_admin_owner_id`, and `pgms_flash` cookies in Express BFF with `trust proxy`, `noCacheProtectedRoutes`, bfcache `pageshow` reload, global 401 session-expired redirect, and 10-minute inactivity auto-logout (`frontend/public/js/idle-timeout.js`).
- **Frontend BFF:** Node.js + Express 5 + EJS + Bootstrap 5.3 at `frontend/server.js` (`http://localhost:3000`), with PWA `manifest.json`, zero-flicker Light/Dark/System theme (`public/css/theme.css`, `public/js/theme.js`), mobile bottom nav & bottom-sheet drawers, and mobile summary cards.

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

### Phase 6: Commercial PG Operations & Profit Ledger (2026-12-05)
- **Database Entities & Migration (`20261205054517_Phase6CommercialOperations`):**
  - Added `PropertyExpense` (`ExpenseCategory`: `Electricity`, `Food`, `Maintenance`, `Salary`, `Other`), `StaffSalaryPayment` (linked to `Staff` / `StaffMembers`), `ElectricityReading` (per-room meter reading & per-tenant split), `MaintenanceComplaint` (`ComplaintStatus`: `Open`, `InProgress`, `Resolved`), `FoodMenu` (weekly `DayOfWeek` meal plan), and `PropertyNotice`.
  - Extended `PgProperty` with unique `PropertyCode`, `GuestStay` with `StayStatus` (`Active`, `PendingVerification`, `CheckedOut`, `Rejected`), nullable `BedId`, `NoticeGivenDate`, `ExpectedCheckoutDate`, `DepositRefundedAmount`, `DamageDeductionAmount`, and `CheckoutNotes`, and `PaymentTransaction` with `ProofScreenshotUrl`, `ApprovalStatus` (`Approved`, `PendingApproval`, `Rejected`), `RejectionReason`, `ReviewedByUserId`, and `ReviewedAt`.
- **Backend API Endpoints:**
  - `ExpensesController` (`/api/expenses`, `/api/expenses/profit-ledger` aggregating approved rent payments + paid onboarding payments vs property expenses + staff salary payouts).
  - `StaffController` (`GET /api/staff/salary-payments`, `POST /api/staff/{id}/pay-salary`).
  - `ElectricityController` (`/api/electricity` — computes `TotalBill` & `SplitPerTenant` across active room tenants and updates unpaid/partial monthly `RentInvoice.ElectricityCharges`, plus `RentCalculationService` auto-includes existing room readings when generating new monthly/stay invoices).
  - `ComplaintsController` (`/api/complaints`, `PATCH /api/complaints/{id}/status`), `FoodMenusController` (`/api/food-menus`), `NoticesController` (`/api/notices`).
  - `GuestsController` (`POST /api/guests/stays/{stayId}/give-notice`, deposit settlement fields on `check-out`, `GET /api/guests/pending-verifications`, `approve-onboarding`, `reject-onboarding`).
  - `InvoicesController` (`POST /api/invoices/{id}/upi-proof`, `GET /api/invoices/pending-approvals`, `POST /api/invoices/payments/{paymentId}/approve`, `reject`).
  - `PublicController` (`GET /api/public/pgs`, `GET /api/public/pgs/{propertyCode}`, `POST /api/public/join/{propertyCode}`).
- **Express BFF & EJS UI (SaaS Pro Redesign):**
  - Shared design system in `frontend/public/css/pro-theme.css` (`#F8FAFC` canvas, `#FFFFFF` cards with `#E2E8F0` borders, `#4F46E5` Indigo primary, `#10B981` Emerald, `#F59E0B` Amber, `#EF4444` Rose, `Inter` font, Tailwind CSS CDN with `preflight: false`, Bootstrap 5.3, Lucide Icons, Chart.js).
  - Persistent app shell (`frontend/views/partials/layout.ejs` & `layout-footer.ejs`) featuring a collapsible grouped left sidebar, sticky top header with Property Switcher, Role badge, quick `+ Add Guest` CTA modal, user profile dropdown, mobile offcanvas drawer, and `< 768px` bottom navigation bar.
  - Role-specific Pro Dashboards:
    - `SuperAdmin` (`/admin`): 4 platform KPI cards, Owner Approval & Subscription table with quick-impersonate & assign-guest modal, System Activity Feed.
    - `PgOwner` (`/owner`): 4 KPI cards (Revenue Collected, Pending Dues, Occupancy Rate %, Net Profit), Chart.js Revenue vs. Expense bar chart, Pending UPI Proof Approvals widget, and clickable color-coded Visual Room & Bed Matrix with slide-over `#bedDetailDrawer` (`frontend/views/partials/occupancy-grid.ejs`).
    - `PgManager` (`/manager`): Action-first operational strip (Today's Check-Ins & Notices, Overdue Rent Queue with 1-click WhatsApp Reminder, Open Maintenance Complaints Queue) + Visual Bed Map with slide-over drawer.
    - `Guest` (`/guest`): Mobile-first Digital PG ID Card, Current Rent Due card (Pay Online Razorpay, Cashfree, Upload UPI Screenshot), Weekly Food Menu tabs (Mon-Sun), Raise Complaint slide-over drawer, Notice Board, and downloadable Payment History table.
  - Added `frontend/routes/publicRoutes.js` (`/find-pg` public directory and `/join/:propertyCode` mobile-friendly QR self-onboarding page).
  - Added `frontend/views/partials/operations-section.ejs` (Profit Ledger, Property Expenses, Electricity Sub-Metering) and `frontend/views/partials/community-section.ejs` (QR Onboarding Approvals, UPI Proof Approvals, Maintenance Complaints, Weekly Food Menu, Property Notice Board) across `SuperAdmin`, `PgOwner`, and `PgManager` dashboards.
  - Extended `staff-section.ejs` (Pay Salary modal & payout ledger) and `ops-modals.ejs` (deposit settlement check-out modal).
- **Room Facilities & Two-Mode Guest Onboarding (2026-12-05):**
  - Updated `Room` (`IsAc`, `HasAttachedBathroom`, nullable `SecurityDeposit`) via migration `20261205063626_RoomFacilitiesAndTwoModeOnboarding`, and updated `Add Room & Beds` (`frontend/views/partials/add-room-card.ejs`) with visible labels above every field, Sharing Type -> bed count auto-sync, AC/Attached Bathroom checkboxes, and removed the deposit box.
  - Added `GuestOnboardingInvite` entity, `InitialPaymentOption` (`RentAndDeposit`, `RentOnly`), `GuestOnboardingStatus`, `GuestOnboardingService`, `OnboardingInvitesController` (`/api/onboarding-invites/*`), and `PublicController` endpoints (`/api/public/onboard/{token}`, `/api/public/pay/{invoiceId}`).
  - Built the Two-Mode Guest Onboarding wizard (`frontend/views/partials/onboarding-wizard.ejs` on `tab=onboarding`), public self-onboarding page (`frontend/views/public/onboard-guest.ejs` at `GET/POST /onboard/:token`), and direct invoice checkout page (`frontend/views/public/pay-invoice.ejs` at `GET /pay/:invoiceId` with Cashfree Payment Link & WhatsApp notifications).
- **Zero-API `wa.me` Click-to-Chat WhatsApp Delivery (2026-12-05):**
  - Added `WhatsApp:Provider` defaulting to `"WaLink"` in `WhatsAppOptions`, `backend/appsettings.json`, and `backend/appsettings.Development.json` so `MetaWhatsAppService` bypasses Meta Cloud API (`401`/`131031` errors) and returns ready-to-click `wa.me` share links (`WhatsAppLinkHelper.BuildWhatsAppLink` in `backend/Services/WhatsAppLinkHelper.cs` and `buildWhatsAppLink` in `frontend/services/whatsappHelper.js` / `frontend/public/js/app.js`).
  - `GuestOnboardingInviteDto`, `CompleteSelfOnboardingResponseDto`, and `PublicOnboardingInviteDetailDto` return `whatsappShareUrl` alongside `onboardingUrl` / `directPayPageUrl`.
  - Owner/Manager dashboard (`frontend/views/partials/whatsapp-share-banner.ejs`, `frontend/views/partials/onboarding-wizard.ejs`, and Bed Matrix drawer) renders prominent green **"Send on WhatsApp"** (`target="_blank"`) buttons (with optional new-tab auto-open after invite creation) and suppresses Meta API error banners when `Provider="WaLink"`.
  - Public completion screen (`/onboard/:token`) renders **"Pay Now Online"** (`/pay/{invoiceId}`) and **"Share Payment Link on WhatsApp"** (`https://wa.me/{guestPhone}?text=...`) buttons.
- **Session Security, Server-Side Token Revocation & 10-Minute Inactivity Auto-Logout (2026-12-05):**
  - **Backend (`/backend`):** Added `TokenVersion` (`int`, default `1`) and `LastActivityAtUtc` (`DateTime?`) to `User` with migration `20261205104054_AddAuthTokenVersion`. Updated `JwtTokenService` and `appsettings*.json` to issue 10-minute JWTs with `"tv"` claim; configured `JwtBearerEvents.OnTokenValidated` (`ClockSkew = TimeSpan.Zero`) in `backend/Program.cs` to reject revoked/inactive tokens against PostgreSQL; added `POST /api/auth/logout` (increments `TokenVersion`) and `POST /api/auth/refresh` (verifies `TokenVersion`, updates `LastActivityAtUtc`, issues fresh 10-minute JWT) in `AuthController`.
  - **Frontend (`/frontend`):** Hardened `cookieOptions` default `maxAge` to 10 minutes (`httpOnly: true`, `sameSite: 'lax'`, `secure: NODE_ENV === 'production'`, `path: '/'`). Added `noCacheProtectedRoutes` (`Cache-Control: no-store, no-cache, must-revalidate, private`, `Pragma: no-cache`, `Expires: 0`) on protected routes, `pageshow` (`event.persisted`) reload in `views/partials/layout.ejs`, `POST /logout` & `GET /logout` backend revocation + cookie clear, `/login?msg=logged_out|session_expired` status banners, and automatic `401` cookie-clear + redirect via `handleApiUnauthorized`.
  - **Idle Timeout & Keep-Alive:** Added `frontend/public/js/idle-timeout.js` (included in `views/partials/layout.ejs` for authenticated users) with 10-minute inactivity timer, 9-minute warning modal (`Session Expiring Soon`) with 60s countdown & **Stay Logged In** button, auto-logout via `POST /logout?reason=timeout`, and 4-minute sliding `POST /session/keepalive` refresh.
- **Mobile-Ready Theme System, PWA Shell & Effortless Detail Views (2026-12-05):**
  - **Zero-Flicker Theme System:** Added `frontend/public/css/theme.css` (`--bg-canvas`, `--bg-surface`, `--bg-subtle`, `--text-primary`, `--text-secondary`, `--border-color`, `--accent-primary`, `--status-success`, `--status-warning`, `--status-danger` for Light & Dark modes, plus dark-mode Bootstrap & Chart.js support), inline anti-flicker `<head>` script in `views/partials/head.ejs`, live OS `prefers-color-scheme` listener in `frontend/public/js/theme.js`, and 3-way segmented pill toggle (`views/partials/theme-toggle.ejs`) across top header, mobile drawer, `/login`, and `/onboard/:token`.
  - **PWA & Capacitor-Ready Mobile Shell:** Added `frontend/public/manifest.json` (`display: "standalone"`), SVG app icons (`frontend/public/icons/icon-192.svg`, `icon-512.svg`), `viewport-fit=cover` + safe-area insets, `44px` minimum touch targets, `16px` mobile input font size, `overflow-x: hidden`, role-specific `< 768px` fixed bottom nav (`views/partials/layout-footer.ejs`), and stacked mobile summary cards (`d-md-none`) replacing wide tables across dashboards & partials.
  - **Guest Portal & Instant Detail Drawers:** Upgraded `/guest` (`views/guest/dashboard.ejs`) with Digital PG Stay Card (AC/Attached Bath badges, deposit, emergency contact), Current Due card, vertical Rent Receipt Timeline, and editable **My Profile & KYC Details** (`POST /guest/profile` -> `PUT /api/guests/my-profile` in `GuestsController.cs`, with enriched `GuestStayDto`). Unified `#bedDetailDrawer` in `views/partials/ops-modals.ejs` (mobile bottom sheet / desktop drawer) so clicking any bed tile or guest card displays personal info, KYC/ID status, rent/deposit/invoice balance, and 1-tap **Send WhatsApp Link** / **Record Payment** actions.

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

