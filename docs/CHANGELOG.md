# Changelog

## [Zero-API WhatsApp Click-to-Chat (`wa.me`) Flow] - 2026-12-05
### Added & Changed
- **WhatsApp Link Helpers:** Added `WhatsAppLinkHelper.BuildWhatsAppLink` (`backend/Services/WhatsAppLinkHelper.cs`) and `buildWhatsAppLink` (`frontend/services/whatsappHelper.js` + `window.buildWhatsAppLink` in `frontend/public/js/app.js`) to strip formatting characters, prepend `91` for 10-digit Indian numbers, and build `https://wa.me/{cleanPhone}?text=...` URLs.
- **`WhatsApp:Provider = "WaLink"` Default:** Added `Provider` (default `"WaLink"`) to `WhatsAppOptions`, `backend/appsettings.json`, and `backend/appsettings.Development.json`. `MetaWhatsAppService` now returns `Success = true` with `WhatsAppShareUrl` without calling Meta Graph API when `Provider` is `"WaLink"`, preventing `401`/`131031` error banners.
- **Self-Onboarding Invite `Send on WhatsApp` UI:** `GuestOnboardingService` & `GuestOnboardingDtos` now return `whatsappShareUrl` with the welcome/reservation message. Added `frontend/views/partials/whatsapp-share-banner.ejs` (with optional new-tab auto-open), prominent green **"Send on WhatsApp"** buttons in the Pending Onboarding table (`onboarding-wizard.ejs`) and Bed Matrix drawer (`app.js`), and updated `opsRoutes.js`.
- **Guest Self-Registration Payment Confirmation (`/onboard/:token`):** Updated `CompleteSelfOnboardingResponseDto`, `PublicOnboardingInviteDetailDto`, `publicRoutes.js`, and `frontend/views/public/onboard-guest.ejs` to render **"Pay Now Online"** (`{FRONTEND_URL}/pay/{invoiceId}`) and **"Share Payment Link on WhatsApp"** (`https://wa.me/{guestPhone}?text=...`) buttons.

## [Room Facilities & Two-Mode Guest Onboarding] - 2026-12-05
### Added & Changed
- **Room Schema & Form Fixes:** Added `IsAc` and `HasAttachedBathroom` to `Room`, made `Room.SecurityDeposit` nullable (`decimal?`), and created/applied EF Core migration `20261205063626_RoomFacilitiesAndTwoModeOnboarding`. Extracted `frontend/views/partials/add-room-card.ejs` with explicit `<label>` elements above every input, Sharing Type -> Bed Count JS auto-sync, AC & Attached Bathroom checkboxes, and removed the deposit field from room creation.
- **Two-Mode Guest Onboarding:** Added `GuestOnboardingInvite` entity, extended `GuestStay` with KYC/emergency fields (`Gender`, `PermanentAddress`, `OccupationOrCollege`, `EmergencyContactName`, `EmergencyContactPhone`, `IdProofType`, `InitialPaymentOption`), implemented `GuestOnboardingService` + `OnboardingInvitesController` (`/api/onboarding-invites/manual`, `/invite`, `/resend`, `/cancel`) and `PublicController` (`/api/public/onboard/{token}`, `/api/public/pay/{invoiceId}`).
- **Frontend Onboarding & Direct Pay UI:** Added `frontend/views/partials/onboarding-wizard.ejs` (`tab=onboarding`), `frontend/views/public/onboard-guest.ejs` (`/onboard/:token`), and `frontend/views/public/pay-invoice.ejs` (`/pay/:invoiceId`), integrating WhatsApp invite + payment link notifications and Cashfree Payment Link verification.

## [Phase 6] - 2026-12-05
### Added
- **Entities & Migration (`20261205054517_Phase6CommercialOperations`):** Added `PropertyExpense`, `StaffSalaryPayment`, `ElectricityReading`, `MaintenanceComplaint`, `FoodMenu`, and `PropertyNotice` with multi-tenant `ITenantEntity` query filters in `AppDbContext`; extended `PgProperty` (`PropertyCode`), `GuestStay` (`StayStatus`, nullable `BedId`, checkout notice & deposit settlement fields), and `PaymentTransaction` (`ProofScreenshotUrl`, `ApprovalStatus`, review metadata).
- **Backend Controllers & Services:** Added `ExpensesController` (expenses & profit ledger), `ElectricityController` (room meter readings & automatic `RentInvoice.ElectricityCharges` splitting), `ComplaintsController`, `FoodMenusController`, `NoticesController`, and anonymous `PublicController` (`/api/public/pgs`, `/api/public/join/{propertyCode}`); extended `StaffController` (salary payouts), `GuestsController` (notice, deposit settlement, QR onboarding approval/rejection), `InvoicesController` (offline UPI proof submission & approval), `PropertiesController` (`PropertyCode` generation), and `RentCalculationService` (auto-applying room electricity readings on invoice generation).
- **Frontend BFF & UI:** Added `frontend/routes/publicRoutes.js` (`/find-pg` directory & `/join/:propertyCode` QR self-onboarding), `frontend/views/public/find-pg.ejs`, `frontend/views/public/join-pg.ejs`, `frontend/views/partials/operations-section.ejs`, `frontend/views/partials/community-section.ejs`, and wired Phase 6 workflows into `opsRoutes.js`, `ownerRoutes.js`, `managerRoutes.js`, `adminRoutes.js`, `guestRoutes.js`, `staff-section.ejs`, `ops-modals.ejs`, `guest/dashboard.ejs`, and `app.js`.

## [Staff Management] - 2026-12-02
### Added
- Added `Staff` entity (`backend/Domain/Entities/Staff.cs`), `StaffRole` enum, `StaffDtos`, `Staff` DbSet/configuration with multi-tenant and soft-delete query filters in `AppDbContext`, and EF Core migration `20261202055346_AddStaffManagement`.
- Implemented `StaffController` (`GET /api/staff`, `GET /api/staff/{id}`, `POST /api/staff`, `PUT /api/staff/{id}`, `PATCH /api/staff/{id}/status`, `DELETE /api/staff/{id}`) with `SuperAdmin,PgOwner` authorization and 10-digit Indian mobile validation/normalization.
- Added PG Owner Staff Management UI (`frontend/views/partials/staff-section.ejs`, navbar & owner dashboard tab, `ownerRoutes.js` BFF endpoints, and `app.js` modal/filtering/Indian mobile formatter).

## [Phase 5] - 2026-12-01
### Added
- Extended `CommunicationType` in `backend/Domain/Enums/Enums.cs` with `BirthdayWish` and `FestivalBroadcast`.
- Added `WhatsApp`, `Smtp`, and `Notifications` configuration sections in `backend/appsettings.json` and `backend/Services/NotificationOptions.cs`.
- Implemented `MetaWhatsAppService` (`backend/Services/MetaWhatsAppService.cs`), `SmtpEmailService` (`backend/Services/SmtpEmailService.cs`), `CommunicationService` (`backend/Services/CommunicationService.cs`), and `DailyNotificationHostedService` (`backend/Services/DailyNotificationHostedService.cs`) for T-3 due-date rent reminders, overdue alerts, automated birthday wishes, and festival broadcasts.
- Added `CommunicationsController` (`GET /api/communications`, `POST /api/communications/festival-broadcast`, `POST /api/communications/run-daily-jobs`) and registered notification services & hosted worker in `backend/Program.cs`.
- Added `frontend/views/partials/communications-section.ejs`, BFF endpoints (`/ops/communications/festival-broadcast`, `/ops/communications/run-daily-jobs`), and navigation/tab integration in SuperAdmin, PgOwner, and PgManager dashboards.

## [Phase 4] - 2026-12-01
### Added
- Configured `frontend/.env`, `frontend/server.js`, `frontend/services/apiClient.js`, `frontend/middleware/flash.js`, and `frontend/middleware/authMiddleware.js` (HTTP-only `pgms_token` and `pgms_admin_owner_id` cookies, role guards).
- Added Express BFF route modules in `frontend/routes/`: `authRoutes.js`, `adminRoutes.js`, `ownerRoutes.js`, `managerRoutes.js`, `guestRoutes.js`, and `opsRoutes.js`.
- Built responsive Bootstrap 5 + custom CSS dashboards and shared partials in `frontend/views/` and `frontend/public/` for `SuperAdmin`, `PgOwner`, `PgManager` (Bed Map, Bookings, Guest Registration, Billing), and `Guest` (My Stay, Pay Rent Online via Razorpay Checkout / dev webhook simulator, Payment Receipts).

## [Phase 3] - 2026-12-01
### Added
- Added `GatewayOrderId` (indexed) to `RentInvoice` (`AddInvoiceGatewayOrderId` migration).
- Implemented `RentCalculationService`, `MonthlyBillingHostedService`, `RazorpayService`, `InvoicesController`, and `WebhooksController` (`POST /api/webhooks/razorpay`).

## [Phase 2] - 2026-12-01
### Added
- Added `PropertiesController`, `RoomsController` (`GET /api/rooms/occupancy`), `BedsController`, `BookingsController`, `GuestsController`, and `GuestCheckInService`.

## [Phase 1] - 2026-12-01
### Added
- Installed NuGet packages, created 10 domain entities with multi-tenant `AppDbContext`, JWT authentication, `TenantContextService`, `UsersController`, `InitialCreate` migration, and `DbSeeder`.
