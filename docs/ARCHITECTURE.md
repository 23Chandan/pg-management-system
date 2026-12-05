# PG Management System (PGMS) Architecture

## High-Level Topology
- **Frontend BFF (`/frontend`):** Node.js + Express 5 + EJS + Bootstrap 5.3 (`http://localhost:3000`). Stores JWT tokens in HTTP-only cookies (`pgms_token`, `pgms_admin_owner_id`, `pgms_flash`) and proxies authenticated requests via `frontend/services/apiClient.js` to the .NET backend. Also hosts public unauthenticated pages (`/find-pg`, `/join/:propertyCode`) and stores uploaded UPI payment proof images under `frontend/public/uploads/proofs/`.
- **Backend API (`/backend`):** ASP.NET Core Web API (`.NET 10`, `http://localhost:5086`) with JWT Bearer authentication, `TenantResolutionMiddleware`, `TenantContextService`, and EF Core 10 (`Npgsql.EntityFrameworkCore.PostgreSQL`).
- **Database:** PostgreSQL 16 (`PgManagementDb` locally in `pgms-postgres` container on port `5432`).

## Multi-Tenancy & RBAC
- **Roles:** `SuperAdmin` (platform-wide or scoped via `X-Owner-Id`), `PgOwner` (owns properties and staff), `PgManager` (scoped via `ManagerAssignment` to assigned `PropertyIds`), and `Guest` (scoped to their own `GuestStay` / `PropertyIds`).
- **Isolation:** `AppDbContext` applies global query filters to all `ITenantEntity` tables (`PgOwnerId`, `PropertyId`) evaluated dynamically per HTTP request via `ITenantContext`.
- **Public Endpoints:** `PublicController` (`/api/public/*`) uses `.IgnoreQueryFilters()` intentionally to expose non-sensitive property availability, starting rents, food menus, and QR self-onboarding submissions (`StayStatus = PendingVerification`).

## Commercial Operations & Billing Pipelines
- **Pro-Rata Rent & Electricity Split:** `RentCalculationService` calculates pro-rata monthly rent and incorporates room `ElectricityReading.SplitPerTenant`. `ElectricityController` computes `(CurrentReading - PreviousReading) * RatePerUnit / ActiveTenantsCount` and updates existing unpaid/partial monthly `RentInvoice`s.
- **Payments & Approvals:** Supports Razorpay, Cashfree, manual Cash/UPI/Bank/Card entries, and Guest-submitted offline UPI receipt proofs (`ApprovalStatus = PendingApproval` until approved by Owner/Manager).
- **Profit Ledger:** `ExpensesController.GetProfitLedger` aggregates approved `PaymentTransaction`s and paid `OnboardingPayment`s against `PropertyExpense`s and `StaffSalaryPayment`s by month and property.
- **Background Workers:** `MonthlyBillingHostedService` (monthly invoice generation & daily late fees) and `DailyNotificationHostedService` (T-3 rent reminders, overdue alerts, birthday wishes via Meta WhatsApp & SMTP).
