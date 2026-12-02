# Changelog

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
