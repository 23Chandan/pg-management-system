# Changelog

## [Round 2 QA Fixes & WhatsApp-Only Notifications (Remove Email/SMTP)] - 2027-01-01
### Removed
- **Email / SMTP Notification Pipeline (`backend/Services/SmtpEmailService.cs`, `Program.cs`, `CommunicationService.cs`):**
  - Deleted `SmtpEmailService.cs` (`IEmailService` / `SmtpEmailService`), removed `SmtpOptions` & `IEmailService` DI registration in `Program.cs`, and removed all `CommunicationChannel.Email` dispatch loops from `CommunicationService.RunDailyNotificationsAsync`, birthday wishes, and `SendFestivalBroadcastAsync` (WhatsApp Cloud API only).
- **Unused Email Contact Block (`frontend/views/public/contact.ejs`):**
  - Removed `Email Support` block and replaced `[Support Phone]`, `[Business Hours]`, `[Business Address]`, and `[Jurisdiction/Country]` across `contact.ejs`, `privacy-policy.ejs`, and `terms.ejs`.
### Fixed
- **REG-03 (Broken Property Image on `/`):** Removed initial empty `src=""` on `#pgModalCoverImg` in `landing.ejs`, cleared `src` when no cover image exists, and added `onerror` fallback to hide `#pgModalCoverWrap` cleanly.
- **REG-01 (Duplicated `Room` Prefix):** Normalized `Room ` prefix stripping (`/^room\s+/i`) across `occupancy-grid.ejs`, `admin/dashboard.ejs`, `owner/dashboard.ejs`, `manager/dashboard.ejs`, `billing-section.ejs`, `join-pg.ejs`, `app.js`, and `property-setup.js`.
- **REG-02 (Duplicated City on `/join/:code`):** Deduplicated trailing `, {city}` in `join-pg.ejs` when already included in `pg.address`.
- **REG-04 (UI Clipping & Sidebar Scrollbar):** Expanded `Room / Hall *` (`col-md-4`) in `onboarding-wizard.ejs`, `Breakfast`/`Lunch`/`Dinner` (`col-md-4`) in `community-section.ejs`, and added `min-width: 0; flex: 1;` (`layout.ejs`) + `overflow-x: hidden;` on `.pgms-sidebar` (`pro-theme.css`).
- **BUG-12 (Canonical E.164 Logs):** Updated `UsersController.cs` and `GuestCheckInService.cs` to log `CommunicationLog.RecipientPhone` using `WhatsAppLinkHelper.FormatE164(...)` (`+91XXXXXXXXXX`).

## [Manager Property Validation & 403 Fix on `/manager?tab=payment-rules`] - 2027-01-01
### Fixed
- **Manager Route Property Validation (`frontend/routes/managerRoutes.js`):**
  - Fetched `GET /api/properties` before issuing property-scoped `Promise.all` API calls so stale/unassigned `propertyId` query params or `pgms_selected_property_id` cookies never trigger `403 Forbidden` across backend endpoints.
  - When a `PgManager` has 0 assigned properties, clears any stale `pgms_selected_property_id` cookie and renders `/manager` cleanly without firing failing property-scoped requests.
  - When a `PgManager` has assigned properties and requests an unassigned `propertyId`, automatically falls back to their first assigned property.
- **Unassigned Manager Empty State (`frontend/views/partials/payment-rules-section.ejs`, `frontend/views/manager/dashboard.ejs`):**
  - Added explicit manager empty-state messaging (*"No properties are assigned to your account yet. Please ask the PG Owner to assign a property."*) instead of `"Create a property first..."`.

## [AC Electricity Meter Reading & Day-Wise Pro-Rata Billing] - 2027-01-01
### Added & Updated
- **Entities & Migration (`20270101073205_AddAcElectricityBilling`):**
  - Added `AcElectricityRatePerUnit` (`decimal`) to `PropertyPaymentSettings`, `HasAcMeter` (`bool`) and `LastAcMeterReading` (`decimal`) to `Unit`, `AcBillBreakdown` (`string?`) to `RentInvoice`, and created `AcMeterReading` (`Id`, `PgOwnerId`, `PropertyId`, `RoomId`, `ReadingDate`, `PreviousReading`, `CurrentReading`, `ConsumedUnits`, `RatePerUnit`, `TotalBillAmount`, `ReadingType`, `RecordedByUserId`, `RecordedByUserName`, `CreatedAt`).
- **Backend APIs (`PropertyPaymentSettingsController.cs`, `RoomsController.cs`, `PropertySetupService.cs`, `AcMeterController.cs`):**
  - Added `PATCH /api/properties/{propertyId}/payment-settings/ac-rate` (`SuperAdmin,PgOwner,PgManager`) so both Owners and Managers can configure `AcElectricityRatePerUnit`.
  - Added `HasAcMeter` and `LastAcMeterReading` support in room/unit create, update, and matrix DTOs.
  - Added `GET /api/ac-meters/rooms`, `GET /api/ac-meters/readings`, and `POST /api/ac-meters/readings` (updates `Unit.LastAcMeterReading` without sending WhatsApp messages).
- **Day-Wise Pro-Rata Billing, PDF Receipt & WhatsApp Breakdown (`RentCalculationService.cs`, `InvoicePdfService.cs`, `CommunicationService.cs`, `InvoicesController.cs`):**
  - Split each `AcMeterReading` slab proportionally by active guest-days across overlapping stays in that room (empty beds are never charged), populating `RentInvoice.ElectricityCharges` and `AcBillBreakdown`.
  - Updated `InvoicePdfService` to itemize `Monthly Rent` and `AC Electricity Bill` (+ `AcBillBreakdown`) separately.
  - Updated `InvoicesController.DispatchRentReminderForInvoiceAsync` and `CommunicationService.RunDailyNotificationsAsync` to send a separate follow-up WhatsApp text message (`⚡ *AC Electricity Bill Breakdown*`) after `pg_rent_payment_reminder` when `ElectricityCharges > 0`.
- **Frontend UI (`payment-rules-section.ejs`, `property-layout.ejs`, `property-setup.js`, `ac-meter-section.ejs`, `layout.ejs`, `ownerRoutes.js`, `managerRoutes.js`, `owner/dashboard.ejs`, `payments-section.ejs`, `billing-section.ejs`, `guest-details.ejs`):**
  - Added `AC Electricity Rate (INR / Unit)` in Rules & Payment Settings (editable by Owner & Manager), `Has Separate AC Sub-Meter` + `Opening / Last AC Meter Reading` in room setup, and the **AC Meter Readings** tab with live consumed-units/bill preview.
  - Displayed **Rent Collected**, **AC Electricity Collected**, and **Total Collected** separately on Owner Dashboard & Payment Records, and showed AC electricity line items on Billing & Invoices and Guest Payment History.

## [Security & Session Audit: Remove Guest OTP, Enforce 10m Sliding Idle Timeout & Strict Route Protection] - 2027-01-01
### Security & Auth
- **Removed Guest OTP & Mobile OTP Flows (`AuthController.cs`, `PublicController.cs`, `authRoutes.js`, `publicRoutes.js`, `login.ejs`, `join-pg.ejs`):**
  - Removed `guest-otp/request`, `guest-otp/verify`, `join/{propertyCode}/verify-otp`, and `join/{propertyCode}/resend-otp` endpoints, routes, JS handlers, and UI tabs/boxes.
  - Kept password-based Staff Sign In (`SuperAdmin`, `PgOwner`, `PgManager`) and token-based guest self-registration (`/register/:token`) intact.
- **10-Minute Sliding Idle Timeout (`JwtTokenService.cs`, `Program.cs`, `appsettings*.json`, `authRoutes.js`, `idle-timeout.js`):**
  - Increased JWT lifetime (`ExpiryMinutes: 720`, 12 hours) and BFF cookie `maxAge` (`12 hours`) so active users are never logged out mid-work at a fixed 10-minute mark.
  - Enforced server-side 10-minute inactivity expiration in `JwtBearerEvents.OnTokenValidated` via `LastActivityAtUtc` (with 30-second throttled sliding updates) and 60-second client-side `/session/keepalive` pings in `idle-timeout.js` redirecting idle users to `/login?reason=idle`.
- **Strict Route & Screenshot Protection (`server.js`):**
  - Required `pgms_token` authentication cookie on `/uploads/payment-screenshots/:file` in addition to `/api/payments/:id/screenshot` and `/api/guests/stays/:stayId/aadhaar/:side`.

## [Hybrid PG Directory (Registered + Google Maps) & Public Navbar Settings Dropdown] - 2027-01-01
### Added & Updated
- **Public Navbar (`frontend/views/partials/navbar.ejs`):** Removed `Contact` button from the top-right header, added a `Settings` dropdown with `Light Mode`, `Dark Mode`, and `Auto (System)` theme controls, and kept `Sign In` beside it.
- **Hybrid PG Directory (`frontend/services/googleMapsPgService.js`, `frontend/routes/authRoutes.js`, `frontend/views/public/landing.ejs`):**
  - Always displays registered PGMS Pro properties first with `Verified Partner` badge, live bed availability, and `#pgDetailModal` (`View Details` -> `Proceed to Self-Onboarding`).
  - Merges Google Maps PG listings alongside them (using `GOOGLE_MAPS_API_KEY` Places Text Search with 15-minute cache when configured, or curated Ahmedabad PG listings as zero-cost fallback) with `Google Maps` badge, star rating, and `View on Maps` external link, all filterable by `City / Area / PG Name`, `PG Type`, and `Max Rent`.

## [13-Bug Production Audit Fix Pass (P0-P3)] - 2027-01-01
### Fixed & Added
- **P0 (Critical):**
  - **BUG-01 (`/admin?tab=payments` HTTP 500):** Fixed undefined `normalizeWaPhone` call in `payments-section.ejs` (using `normalizeWhatsAppPhone` + null-safe fallbacks), added `normalizeWaPhone` alias in `server.js`, and added `.catch()` fallback on `onboardingPaymentsPromise` in `adminRoutes.js`.
  - **BUG-02 (Demo Logins):** Added idempotent `SeedDemoAccountsIfMissingAsync` in `DbSeeder.cs` so `owner@demo.local` (`Owner@123`) and `manager@demo.local` (`Manager@123`) with demo property/rooms/beds seed cleanly in both Development and Production.
  - **BUG-03 (Render 502 & Cold-Start):** Bound Render `PORT` env var in `Program.cs`, added structured startup fatal logging around `DbSeeder.SeedAsync`, and added unhandled rejection/exception logging + `0.0.0.0` bind in `server.js`.
- **P1 (High):**
  - **BUG-04 (Login Race):** Prevented `#loginForm` double-submit in `login.ejs` and added 25s cold-start timeout + `req.user` guard in `authRoutes.js`.
  - **BUG-05 (Email Failure Logs):** Included exact `ErrorMessage` in `CommunicationLog.MessageBody` (`CommunicationService.cs`) and `admin/dashboard.ejs` Activity Feed.
  - **BUG-06 (Contact & Legal Placeholders):** Replaced `[Company/App Name]`, `[Support Email]`, `[Privacy/Legal Email]`, and `[Website URL]` across `contact.ejs`, `cookie-policy.ejs`, `privacy-policy.ejs`, and `terms.ejs`.
- **P2 (Medium):**
  - **BUG-07 (Button Centering):** Added `justify-content: center; text-align: center;` for `.btn:not(.btn-close):not(.btn-xs):not(.text-start)` in `theme.css`.
  - **BUG-08 (Landing View Details):** Added `#pgDetailModal` in `landing.ejs` showing photo, location, rent, free beds, and all amenities before linking to `/join/<code>`.
  - **BUG-09 (Table Overflow & Spacing):** Wrapped action buttons cleanly with `flex-wrap` and `gap-1`/`gap-2` in `admin/dashboard.ejs` and added `pe-1 gap-2` in `occupancy-grid.ejs`.
  - **BUG-10 (Guest OTP Tab Flash & Placeholder):** Removed `.fade` from login tab panes and changed OTP placeholder to `Enter 6-digit OTP` in `login.ejs`.
  - **BUG-11 (Form Validation):** Enforced 10-digit phone & 4–20 char ID proof validation in `join-pg.ejs` & `publicRoutes.js`, top-to-bottom field order (`Full Name` before `WhatsApp Number`) in `onboarding-wizard.ejs`, and domain-dot email validation in `admin/dashboard.ejs` & `UsersController.cs`.
  - **BUG-12 (Canonical E.164 Logs):** Added `WhatsAppLinkHelper.FormatE164` and normalized all logged `CommunicationLog.RecipientPhone` values to `+91XXXXXXXXXX`.
- **P3 (Low):**
  - **BUG-13 (Auth Flows, Footer Year, Sample Data):** Added `POST /api/auth/register-owner`, `POST /api/auth/forgot-password`, `#ownerSignupModal`, and `#forgotPasswordModal` on `/login`; made `footer.ejs` copyright year dynamic (`new Date().getFullYear()`); cleaned duplicate city text and `Ahemdabad`/`Gujrat` typos in `landing.ejs`.

## [Guest Quick-View Streamlining & Deposit Adjustment Settlement] - 2026-12-27
### Added & Updated
- **Guest Quick-View Drawer (`frontend/public/js/app.js`):** Removed `Email` line from `GUEST PROFILE & KYC` and removed `View Full Guest Details`, `Send WhatsApp Link`, and `Generate Current Bill` buttons, keeping only `Check-Out & Deposit Settlement`.
- **Deposit Settlement Options (`Enums.cs`, `GuestStayDtos.cs`, `DomainMappers.cs`, `GuestsController.cs`, `ops-modals.ejs`, `opsRoutes.js`):**
  - Added `PaymentMode.DepositAdjusted` and `SettlementMode` (`RefundAndCheckOut`, `AdjustCurrentBill`, `AdjustNextMonthBill`) to `POST /api/guests/stays/{stayId}/check-out`.
  - `AdjustCurrentBill` and `AdjustNextMonthBill` deduct the applied deposit from `Stay.DepositPaid`, keep the stay `Active` and bed `Occupied`, update/create the target `RentInvoice`, and record a `PaymentTransaction` with `PaymentMode = DepositAdjusted`, `ApprovedByUserName`, and `"Adjusted from Security Deposit"`.
  - Added `DepositRefundPolicy` badge and interactive settlement mode radio options to `#checkOutModal`.

## [Next Due Date Column in Registered Guests] - 2026-12-27
### Added & Updated
- **Guest Stay DTO (`GuestStayDtos.cs`, `DomainMappers.cs`):** Exposed `NextDueDate` on `GuestStayDto` for active non-checked-out stays.
- **Registered Guests (`frontend/views/owner/dashboard.ejs`):** Added `Next Due Date` column after `Monthly Rent` in the desktop table and `Next Due: <DD MMM YYYY>` in mobile guest cards.

## [Auto-Supersede Stale Duplicate Pending Approvals on Approval] - 2026-12-27
### Fixed
- **Sibling Pending Record Cleanup (`PaymentsController.cs`, `OnboardingPaymentsController.cs`):** When an `OnboardingPayment` is approved via `VerifyScreenshot` or `MarkCashPaid`, all other `Pending` `OnboardingPayment` rows for the same `PropertyId` + normalized last-10-digit phone / `GuestStayId` / `GuestUserId` are automatically marked `VerificationStatus = "Superseded"`.
- **Paid/Active Exclusion (`InvoicesController.cs`):** `GetPendingApprovals` now skips any `Pending` `OnboardingPayment` row if a `Paid` `OnboardingPayment` already exists for that same `PropertyId` + `GuestStayId` or `(Last10(GuestPhone), RoomNumber, BedLabel)`.

## [Mobile-Fullscreen Payment Screenshot Lightbox] - 2026-12-27
### Updated
- **Payment Screenshot Lightbox (`frontend/views/partials/community-section.ejs`):** Updated `#upiProofLightboxModal` with `modal-fullscreen-sm-down`, compact single-line header, dark backdrop (`rgba(0, 0, 0, 0.85)`), full-width responsive image (`max-height: 78vh; object-fit: contain;`), `Open Full Image` link, and bottom `Close` button.

## [Payment Approval Deduplication, Exact Sidebar Count & Screenshot Card Preview] - 2026-12-27
### Fixed & Updated
- **Sidebar Badge Sync (`frontend/views/partials/layout.ejs`):** Derived `pendingCount` strictly from `pendingApprovals.length` so the sidebar badge always matches the rendered `Pending UPI Receipt Approvals` + `Pending Cash Collection Approvals` cards 1:1.
- **Deduplication & Stale Pending Superseding (`GuestOnboardingService.cs`, `InvoicesController.cs`):**
  - Auto-superseded older `Pending` `OnboardingPayment` rows for the same `PropertyId` + normalized last-10-digit phone + bed when a new `Cash/UPI` self-registration is submitted.
  - Deduplicated `GET /api/invoices/pending-approvals` by `(PropertyId, Last10(GuestPhone), RoomNumber, BedLabel)` (prioritizing `ScreenshotReceived` / `HasDbScreenshot` and newest timestamp) and routed screenshot-received `OnboardingPayment` rows to `DirectUpi`.
- **Approval Card Screenshot Preview (`frontend/views/partials/community-section.ejs`):** Rendered a clickable thumbnail preview (`<img src="...">`) opening `#upiProofLightboxModal` when a screenshot is saved in PostgreSQL, or a muted `Awaiting screenshot on WhatsApp` pill when no screenshot has arrived yet.

## [Hide Payment Mode & Inline QR When Cashfree Disabled] - 2026-12-27
### Updated
- **Guest Self-Registration (`frontend/views/public/onboard-guest.ejs`):**
  - When `enableCashfree === false`, hid the entire `Payment Mode *` section and inline `Pay via UPI / QR` card, keeping `<input type="hidden" name="paymentMode" value="Cash" />` so submission routes cleanly to `Cash/UPI` and triggers the single WhatsApp QR + UPI caption message.
  - Kept the `Payment Mode *` selector (`Online (Cashfree / UPI)` vs `Cash/UPI`) visible when `enableCashfree === true`.

## [Phone-Only Contact Column in Registered Guests] - 2026-12-27
### Updated
- **Registered Guests (`frontend/views/owner/dashboard.ejs`):** Removed `guest.email` (and `Not provided` fallback) from both the desktop `Contact` column and mobile guest summary cards so only the guest's phone number is displayed.

## [Single-Message WhatsApp QR, Centered Large QR, Post-Submit Confirmation & Room Label Fix] - 2026-12-27
### Fixed & Updated
- **Duplicate `"Room "` Label (`GuestOnboardingService.cs`):** Updated `CreateInviteAsync`, `VerifyInvitePaymentAsync`, `CompleteInviteOnboarding`, and `BuildPaymentShareMessage` to use `FormatRoomBedLabel` so unit names like `Room 101` never output `Room Room 101`.
- **Single-Message WhatsApp QR (`WhatsAppNotificationService.cs`):** Combined the Direct UPI QR image and full payment details into a single WhatsApp `image` message caption (`TrySendFollowUpImageMessageAsync`), falling back to the template only when no QR image is uploaded or the image send fails.
- **Self-Registration QR & Confirmation UI (`frontend/views/public/onboard-guest.ejs`):**
  - Centered and enlarged the inline UPI QR (`width: 240px`) with centered `UPI ID` + `Copy` button, banking name, and instructions below.
  - Added `#soSubmittedConfirmationCard` (`Registration Completed!`) when `submitted || invite.onboardingStatus === 'DetailsSubmitted'` so the registration form, inputs, QR box, and rules are hidden after `Cash/UPI` submission.

## [Block Outbound WhatsApp Messages to Checked-Out Guests] - 2026-12-27
### Fixed
- **Checked-Out Guest WhatsApp Guard (`CommunicationService.cs`, `InvoicesController.cs`, `InvoiceReceiptService.cs`):**
  - `CommunicationService.RunDailyNotificationsAsync`: Filtered daily due/overdue rent reminders and birthday wishes strictly to stays where `IsActive && StayStatus == GuestStayStatus.Active && !CheckOutDate.HasValue`.
  - `CommunicationService.SendFestivalBroadcastAsync`: Excluded checked-out guests from both active stay targets and `extraGuests` fallback queries.
  - `InvoicesController`: Filtered `SendBulkRentReminders` and added an early guard in `DispatchRentReminderForInvoiceAsync` to skip checked-out stays (`!IsActive || StayStatus == CheckedOut || CheckOutDate.HasValue`).
  - `InvoiceReceiptService.TrySendPaymentReceiptAsync`: Skipped outbound WhatsApp receipt dispatch when the linked stay is checked out.

## [Inline UPI QR & WhatsApp QR Dispatch on Self-Registration Cash/UPI] - 2026-12-27
### Added & Updated
- **Guest Self-Registration (`frontend/views/public/onboard-guest.ejs`):**
  - Added inline `#soCashUpiDetailsCard` below `Payment Mode` that automatically displays when `Cash/UPI` is selected (or when `enableCashfree === false`), showing the PG's uploaded UPI QR image, copyable `UpiId` with one-click `Copy` (`"Copied!"` feedback), banking name, and screenshot reply instructions; hidden when `Online (Cashfree / UPI)` is selected.
- **Backend WhatsApp QR Dispatch (`WhatsAppNotificationService.cs`, `GuestOnboardingService.cs`):**
  - Added `forceDirectUpi` option to `SendExclusivePaymentRequestAsync` and triggered it non-blockingly when `Cash/UPI` is submitted on `/register/:token` for properties with UPI QR/ID configured, sending the QR image + UPI instructions in the same WhatsApp chat so incoming screenshot replies route to `Pending UPI Receipt Approvals`.
- **Payment Approval Lightbox (`frontend/views/partials/community-section.ejs`):**
  - Restored the `Screenshot` preview button + `#upiProofLightboxModal` on `Pending UPI Receipt Approvals` cards.

## [Conditionally Hide Online Payment Mode on Self-Registration] - 2026-12-27
### Updated
- **Guest Self-Registration (`frontend/views/public/onboard-guest.ejs`):**
  - When `invite.paymentSettings.enableCashfree === false`, hid the `Online (Cashfree / UPI)` option, auto-selected `Cash/UPI` (`paymentMode="Cash"`), and updated the submit CTA to `Submit Registration` so guests route straight to `Pending Cash Collection Approvals`.

## [Guest Profile Details Streamlining & Total Paid Till Date History] - 2026-12-27
### Added & Updated
- **Guest Profile Details (`frontend/views/shared/guest-details.ejs`):**
  - Simplified `Personal Details` card to display only `Full Name` and `Phone` (removed `Email`, `Date of Birth`, `Gender`, `Occupation / College`, and `Permanent Address`).
  - Simplified top-right header action bar to keep only the red `Check-Out` button (removed `Resend WhatsApp`, `Open wa.me`, `Generate Bill`, and invoice action shortcuts).
  - Moved clickable `Total Paid Till Date` card into the top KPI row (`col-lg` 5-column desktop / 2x2 + full-width mobile) and removed the `Invoices & Payments` table.
  - Updated `#paidHistoryModal` to show 3 columns (`Month`, `Payment Date`, `Amount Paid`) sorted most recent first for `Paid` invoices.

## [10-Item UI/Backend Polish, Change Password, Structured Address, Multi-PG QR & Receipt Next Due Date] - 2026-12-27
### Added & Updated
- **SuperAdmin Dropdown & Password Change (`AuthController.cs`, `authRoutes.js`, `layout.ejs`, `layout-footer.ejs`):**
  - Added `POST /api/auth/change-password` and BFF `POST /change-password` with `#changePasswordModal` for authenticated users.
  - Removed `Quick Register Guest` and `Public PG Directory` from the `SuperAdmin` profile dropdown.
- **Create / Edit Property Form (`property-setup-form.ejs`, `propertySetupRoutes.js`):**
  - Replaced Google Maps search, OSM fallback, `Latitude`, and `Longitude` with 4 structured fields (`Street`, `City`, `State`, `Pincode`) formatted cleanly as `Street, City, State - Pincode`.
- **Property QR & Payment Rules (`owner/dashboard.ejs`, `payment-rules-section.ejs`, `opsRoutes.js`, `property-layout.ejs`):**
  - Removed default `QR: <propertyCode>` display on property cards when no UPI QR is uploaded; added multi-PG QR scope (`This PG only`, `All Properties`, or `Select specific PGs`) in Rules & Payment Settings.
  - Removed `Edit Property & Amenities` and `All Properties` buttons from `property-layout.ejs` header.
- **Self-Registration & Mobile Guest Cards (`onboard-guest.ejs`, `owner/dashboard.ejs`):**
  - Renamed `Cash (Pay at PG Desk)` to `Cash/UPI`, removed the `KYC Details Saved — Complete Payment to Activate` card + `Pay via Cashfree` / `Refresh Status` buttons, and fixed mobile `Unassigned` badge overflow.
- **Payment Approval Queue (`community-section.ejs`):**
  - Replaced wide approval tables with compact mobile-first cards (`Guest Name`, `Mobile Number`, `Room Number`, `Cash/UPI`, `Reject`, `Approve`) and added a `Show QR` modal for the active PG's uploaded UPI QR.
- **WhatsApp Receipt & Room Label (`WhatsAppNotificationService.cs`, `InvoiceReceiptService.cs`, `GuestOnboardingService.cs`, `WHATSAPP_TEMPLATES.md`):**
  - Added `{{8}}` (`Next Payment Date` in `dd/MM/yyyy`) to `pg_payment_receipt_pdf` and documented the Meta WhatsApp Manager template update reminder in `WHATSAPP_TEMPLATES.md`.
  - Fixed `FormatRoomBedLabel` and `BuildWhatsappReceiptUrl` so `"Room Room 201"` / `"Room Hall 1"` no longer double-prefix `"Room "`.

## [Suppress Gateway Link on Online Self-Registration & Fix Currency Prefix] - 2026-12-27
### Fixed
- **Self-Registration Online Flow (`GuestOnboardingService.cs`):** Suppressed `pg_gateway_payment_link` WhatsApp dispatch when `PaymentMode == "Online"` (Cashfree), redirecting straight to Cashfree while keeping Direct UPI instructions (`!allowCashfreeSelf`) and automatic `pg_payment_receipt_pdf` after verified payment.
- **Template Currency Formatting (`WhatsAppNotificationService.cs`):** Removed duplicate `INR ` prefix in `SendExclusivePaymentRequestAsync` (`pg_gateway_payment_link`) and `SendPaymentReceiptPdfTemplateAsync` (`pg_payment_receipt_pdf`) so Meta templates render `INR 10,145.00` / `₹10,145.00` cleanly.

## [PG-Scoped Active Stay Check & Re-Check-In Support] - 2026-12-27
### Fixed
- **Active Stay Duplicate Validation (`GuestOnboardingService.cs`, `GuestCheckInService.cs`):**
  - Scoped active-stay duplicate checks strictly to `PropertyId == currentPropertyId`, `StayStatus == Active && IsActive && CheckOutDate == null`, and normalized last-10-digit phone number match (removing global cross-property and email/name blocking).
  - Allowed guests with `CheckedOut` / `Rejected` / `Inactive` stays to re-check in at the same PG and allowed the same phone number to hold an active stay in a different PG property.

## [Global Top-Bar Property Context Persistence] - 2026-12-27
### Added & Updated
- **Global Property Selector (`ownerRoutes.js`, `managerRoutes.js`, `layout.ejs`, `layout-footer.ejs`):**
  - Persisted the active top-bar `propertyId` in `pgms_selected_property_id` cookie (and `localStorage` on change) alongside URL `?propertyId=`.
  - Automatically propagated `propertyId` across all desktop sidebar, mobile drawer, and mobile bottom navigation links so switching tabs never resets a selected PG back to `All Properties`.
- **Dashboard & Tab Sync (`owner/dashboard.ejs`, `communications-section.ejs`):**
  - Pre-selected `#dashPropertyFilter` on `Dashboard & Beds` and `#festivalNameInput`'s Target Property dropdown on `Broadcast & Logs` to match the global `propertyId`, and synced changes on `#dashPropertyFilter` back to the global property context.

## [WhatsApp Audit & Self-Registration Cash vs. Online Routing] - 2026-12-27
### Added & Fixed
- **WhatsApp Template & Trigger Audit (`GuestOnboardingService.cs`, `OnboardingPaymentsController.cs`, `onboard-guest.ejs`, `publicRoutes.js`):**
  - Added `PaymentMode` (`Online` vs `Cash`) to `/register/:token` (`CompleteSelfOnboardingRequest` / `onboard-guest.ejs`).
  - When `Cash` is selected during self-registration, suppressed all outbound WhatsApp messages at submission time and routed the record to `Pending Cash Collection Approvals` (`AwaitingCashApproval`).
  - Updated `OnboardingPaymentsController.MarkCashPaid` so approving a pending Cash onboarding payment records `ApprovedByUserName`, activates the `GuestStay` + `Bed` (`Occupied`) + `RentInvoice` (`Paid`) + `GuestOnboardingInvite` (`Active`), and dispatches `pg_payment_receipt_pdf` via `InvoiceReceiptService`.

## [12-Item UI & Backend Streamlining, Aadhaar Front/Back & Cash Approval Audit] - 2026-12-27
### Added & Updated
- **Dashboard & Beds (`occupancy-grid.ejs`, `owner/dashboard.ejs`):**
  - Made room cards collapsible accordions (default collapsed) with chevron indicator while preserving room metadata and bed click drawers.
  - Scoped `Owner Portfolio Dashboard` header exclusively to `Dashboard & Beds`, kept only `Revenue Collected` & `Pending Dues` KPIs with Month & PG Property filters, removed `Pending UPI Proof Approvals` widget, and expanded the Revenue chart.
- **Guest Onboarding & Self-Registration (`onboarding-wizard.ejs`, `RentCalculationService.cs`, `onboard-guest.ejs`, `GuestStay.cs`, `GuestOnboardingService.cs`, `GuestsController.cs`):**
  - Streamlined `/owner?tab=onboarding` to WhatsApp Self-Onboarding only with 4 cascading dropdowns (`PG Property`, `Floor`, `Room / Hall`, `Free Bed`), `Collect Security Deposit?` checkbox, and updated `CalendarFirst` pro-rata + next month's full rent (`NextDueDate = 1st of month+2`).
  - Simplified `/register/:token` KYC to `Emergency Contact Name`, `Emergency Contact Mobile Number`, and `Aadhaar Card — Front & Back` images stored in PostgreSQL (`bytea` via migration `20261226191005_AddAadhaarImagesAndApproverAudit`) and viewable via `GET /api/guests/stays/{stayId}/aadhaar/{side}` (with `ETag`/`304`).
- **Navigation, Bookings, Billing, Payments, Approvals & Broadcast (`layout.ejs`, `ownerRoutes.js`, `billing-section.ejs`, `payments-section.ejs`, `community-section.ejs`, `communications-section.ejs`, `InvoicesController.cs`, `PaymentsController.cs`):**
  - Disabled `PG Managers` and `Profit & Expenses` with `Coming Soon` badges and route guards; renamed `Ops & Approvals` to `Payment Approval`.
  - Added two-part guest search (`Name`, `Mobile Number` 4+ digits, `Floor`) on `Bookings & Guests`.
  - Split `Billing & Invoices` into `Pending Dues`, `Overdue`, and `Paid` tabs with PG selector, row checkboxes, and `Send Reminder (Selected)` / `Send Bulk Reminder (All)`.
  - Filtered `Payment Records` to completed payments only; added `Pending Cash Collection Approvals` queue and `ApprovedByUserName` audit on `Payment Approval` & `Payment Records`.
  - Streamlined `Broadcast & Logs` to WhatsApp-only Festival Broadcast (active users) and WhatsApp-only Communication Logs.

## [End-to-End DB Screenshot Storage, Self-Onboarding Routing & Auto Receipt PDF] - 2026-12-24
### Added & Fixed
- **Persistent DB Screenshot Storage (`PaymentTransaction.cs`, `OnboardingPayment.cs`, `AppDbContext.cs`, `AddDbScreenshotStorageAndPhoneNormalization`, `PaymentsController.cs`, `frontend/server.js`):**
  - Added `ScreenshotImageData` (`byte[]?`), `ScreenshotContentType` (`string?`), and `GuestPhoneNormalized` (`string?`, last 10 digits) on `PaymentTransaction` and `OnboardingPayment`.
  - Updated `POST /api/webhooks/whatsapp` to store incoming WhatsApp payment screenshots directly in PostgreSQL (zero `/app/wwwroot` disk writes) and match `OnboardingPayments` / `RentInvoices` by last 10 digits.
  - Added `[Authorize] GET /api/payments/{id}/screenshot` and proxied `GET /api/payments/:id/screenshot` in `frontend/server.js`.
- **Self-Onboarding WhatsApp Routing & Meta Media API Upload (`WhatsAppNotificationService.cs`, `GuestOnboardingService.cs`):**
  - Added `UploadMediaAsync` (`POST /{PhoneNumberId}/media`) so `SendExclusivePaymentRequestAsync` uploads `UpiQrImageData` directly to Meta and attaches `media_id` to `pg_upi_qr_verification_request` (falling back to URL if needed).
  - Updated `CompleteSelfOnboardingAsync` to dispatch `pg_upi_qr_verification_request` (when `EnableCashfree == false`) or `pg_gateway_payment_link` (when `EnableCashfree == true`) non-blockingly.
- **Pending UPI Receipt Approvals & Auto `pg_payment_receipt_pdf` (`InvoicesController.cs`, `community-section.ejs`, `PaymentsController.cs`, `InvoiceReceiptService.cs`):**
  - Updated `GET /api/invoices/pending-approvals` to include both `PaymentTransactions` and `OnboardingPayments` (`ScreenshotReceived`).
  - Updated `community-section.ejs` with screenshot thumbnail preview + `#upiProofLightboxModal` lightbox, optional `UTR / Ref`, **`Approve & Mark Paid`**, and **`Reject / Request Again`**.
  - Added `SendPaymentReceiptPdfTemplateAsync` (`pg_payment_receipt_pdf`, `{{1}}–{{7}}`) in `WhatsAppNotificationService.cs`, wired into `InvoiceReceiptService.TrySendPaymentReceiptAsync`, and ensured `VerifyScreenshot` activates stays/beds and marks linked `GuestOnboardingInvites` as `Active`.
- **WhatsApp `pg_upi_qr_verification_request` Header Fix (`WhatsAppNotificationService.cs`):**
  - Removed the `header` image parameter from `pg_upi_qr_verification_request` template payloads (fixing Meta `#132018`) so only the 8 `body` parameters (`{{1}}–{{8}}`) are sent.
  - Added non-blocking `TrySendFollowUpImageMessageAsync` (`type: "image"`) after template delivery when `UpiQrImageData` / `UpiQrImageUrl` is available, logging a warning if outside the 24-hour window.
- **Incoming WhatsApp Screenshot Webhook & Matching Hardening (`WebhooksController.cs`, `WhatsAppNotificationService.cs`):**
  - Added structured logging for incoming message `type`, `from`, normalized last 10 digits, `mediaId`, Meta media download errors, matched record IDs, and unmatched warnings.
  - Added support for `document` messages with `image/*` MIME type in addition to `image` messages, removed the `.Take(50)` / narrow `VerificationStatus` filter on pending `OnboardingPayments` & `RentInvoices`, and wrapped webhook processing in `try/catch` to always return `200 OK` quickly.

## [DB-Backed UPI QR Storage & Render Dockerfile Permissions] - 2026-12-24
### Fixed
- **Permanent DB Storage for UPI QR Codes (`PropertyPaymentSettings.cs`, `AppDbContext.cs`, `AddPropertyUpiQrBinaryStorage`, `PropertyPaymentSettingsController.cs`, `frontend/server.js`):**
  - Added `UpiQrImageData` (`byte[]?`) and `UpiQrContentType` (`string?`) to `PropertyPaymentSettings` so uploaded UPI QR codes are stored permanently in PostgreSQL instead of `/app/wwwroot` on ephemeral container disks.
  - Updated `POST /api/properties/{propertyId}/payment-settings/qr` to save bytes directly to PostgreSQL and set `UpiQrImageUrl` to `/api/properties/{propertyId}/payment-settings/qr?v={timestamp}`.
  - Added `[AllowAnonymous] GET /api/properties/{propertyId}/payment-settings/qr` streaming the saved QR image bytes with `Content-Type` and `Cache-Control`, and proxied `/api/properties/:propertyId/payment-settings/qr` in `frontend/server.js`.
- **Docker Container Permissions (`backend/Dockerfile`):**
  - Created `/app/wwwroot/uploads/upi-qr` and `/app/wwwroot/uploads/payment-screenshots` and set ownership to `$APP_UID:$APP_UID` so non-root runtime writes never hit `UnauthorizedAccessException`.

## [Rules & Payment Settings, Exclusive WhatsApp Routing & Screenshot Verification] - 2026-12-20
### Added & Changed
- **Database & EF Core Migration (`AddPropertyPaymentSettingsAndScreenshotVerification`):**
  - Added `PropertyPaymentSettings` (`ITenantEntity`, 1-to-1 per `PgProperty`) with `DepositRefundPolicy` (`Refundable` | `PartiallyRefundable` | `NonRefundable`), `DepositPolicyNote`, `EnableCashfree`, `EnableDirectUpi`, `EnableCash`, `UpiId`, `UpiMobileNumber`, `BankAccountHolderName`, and `UpiQrImageUrl`.
  - Extended `PaymentTransaction`, `OnboardingPayment`, `AdvanceBooking`, and `RentInvoice` with `PaymentMethod`, `VerificationStatus`, `ScreenshotImageUrl`, `ScreenshotReceivedAt`, `UtrReference`, `VerifiedByUserId`, `VerifiedAt`, and `Notes`.
- **Rules & Payment Settings API & UI (`PropertyPaymentSettingsController.cs`, `payment-rules-section.ejs`, `layout.ejs`, `opsRoutes.js`, `ownerRoutes.js`, `managerRoutes.js`, `server.js`):**
  - Added `GET/PUT /api/properties/{propertyId}/payment-settings` and `POST /api/properties/{propertyId}/payment-settings/qr` (PNG/JPEG/WebP, max 5 MB).
  - Added **Rules & Payment Settings** under **Operations & Comms** in the sidebar (editable by `PgOwner`, read-only for `PgManager`) and proxied `/uploads/upi-qr/*` and `/uploads/payment-screenshots/*` in `frontend/server.js`.
- **Mandatory Deposit, Live Policy Badge & Dynamic Payment Modes (`BookingsController.cs`, `InvoicePdfService.cs`, `payment-mode-step.ejs`, `ops-modals.ejs`, `onboarding-wizard.ejs`, `onboarding-wizard.js`, `app.js`):**
  - Enforced `TokenAmount > 0` on `Reserve Bed (Advance Booking)`.
  - Displayed live deposit policy badges and dynamically filtered payment modes (`Cashfree`, `Direct UPI`, `Cash`) with Direct UPI QR/ID/Mobile/Exact Banking Name/`upi://pay` preview across Reserve Bed, Onboarding, and Record Payment modals, plus Policy notice on Emerald PDF receipts.
- **Exclusive WhatsApp Payment Routing & Screenshot Webhook (`WhatsAppNotificationService.cs`, `OnboardingPaymentService.cs`, `WebhooksController.cs`, `PaymentsController.cs`, `payments-section.ejs`):**
  - Strictly routed WhatsApp payment requests: `EnableCashfree=true` sends only `pg_gateway_payment_link`; `EnableCashfree=false` sends only `pg_upi_qr_verification_request` (QR header + UPI ID/Mobile/Exact Banking Name + screenshot instruction).
  - Added `GET/POST /api/webhooks/whatsapp` to download incoming WhatsApp payment screenshots, save to `wwwroot/uploads/payment-screenshots/`, and mark `VerificationStatus = ScreenshotReceived`.
  - Added **Pending Verification** filter/badge, `#screenshotVerifyModal`, `POST /api/payments/{id}/verify-screenshot` (auto-sending Emerald PDF receipt), and `POST /api/payments/{id}/reject-screenshot`.
- **Billing & Invoices UI Cleanup & Overdue Confirmation (`billing-section.ejs`, `opsRoutes.js`, `app.js`, `WhatsAppNotificationService.cs`, `InvoicesController.cs`, `BillingDtos.cs`):**
  - Removed the `Pro-Rata Rent Preview` card, expanded `Monthly Billing & Late Fees` across full width (`col-12`), and removed the `Actions` column from `Rent Invoices` while keeping `Remind All Unpaid Guests (X)` and adding `Remind Overdue Guests (X)`.
  - Suppressed the late-fee flash banner when `0` invoices/late fees are added.
  - Added `#overdueReminderConfirmModal` asking `Apply Late Fee before sending reminder?` (`No` default vs `Yes, apply late fee`), passing `applyLateFee` and `overdueOnly: true` to `POST /api/invoices/send-reminders-bulk` with distinct `Overdue reminders: ... overdue` vs `Rent reminders: ... unpaid` toasts.
  - Added `WhatsApp:Templates:OverduePaymentReminder = "pg_overdue_payment_reminder"` (`SendOverduePaymentReminderAsync`) with `{{1}}–{{9}}` parameters, exclusive Cashfree vs. Direct UPI QR header + screenshot instructions, and `wa.me` fallback logging.
- **Onboarding Payment Rules Enforcement (`onboarding-wizard.ejs`, `onboarding-wizard.js`, `onboard-guest.ejs`, `GuestOnboardingDtos.cs`, `GuestOnboardingService.cs`, `opsRoutes.js`):**
  - Fetched `PropertyPaymentSettings` on property selection (`GET /ops/properties/:propertyId/payment-settings`) and rendered the live Deposit Policy badge in Step 2, Payable Summary, and `/onboard/:token`.
  - Filtered onboarding payment modes (`Cashfree`, `Direct UPI`, `Cash`) dynamically, showing QR code, UPI ID + copy button, UPI Mobile, Exact Banking Name, `upi://pay` deep link (using exact full or pro-rata `Due Now` amount), optional UTR, and `AwaitingScreenshot` toggle.
  - Enforced exclusive WhatsApp routing (`pg_gateway_payment_link` vs `pg_upi_qr_verification_request`) in both `OnboardManualAsync` and `CompleteSelfOnboardingAsync`.

## [Property Defaults, Maps/Photos, Unit Bathrooms & Floor-Room Onboarding Pills] - 2026-12-19
### Added & Changed
- **Backend Schema & Migration (`AddPropertyLocationImagesAndCommonBathroom`):**
  - Added `Latitude` (`double?`) and `Longitude` (`double?`) to `PgProperty`, new `PropertyImage` entity/table (`ImageData`, `ContentType`, `FileName`, `SortOrder`, `IsCover` with tenant query filter in `AppDbContext`), and `HasCommonBathroom` (`bool`) to `Unit`.
  - Updated `PropertiesController` & `PropertySetupService` to persist coordinates, sync up to 10 PNG/JPEG/WebP photos (max 5 MB each), enforce mutual exclusivity between `HasAttachedBathroom` and `HasCommonBathroom`, and map `CoverImageUrl`/`ImageCount`/`Images` in `PropertySummaryDto`.
  - Added `[AllowAnonymous] GET /api/public/property-images/{imageId}` in `PublicController` (proxied via `GET /property-images/:imageId` in `frontend/routes/publicRoutes.js`) and exposed `CoverImageUrl`/`ImageCount` in `PublicPgListingDto` & `PublicPgDetailDto`.
  - Updated `RoomsController` to expose `HasCommonBathroom` on `RoomMatrixDto`.
- **Create/Edit Property Form (`property-setup-form.ejs`, `property-setup.js`, `propertySetupRoutes.js`, `server.js`):**
  - Defaulted **PG Type** to **Boys** and **all** predefined **Amenities & Facilities** checkboxes to **checked** on new property creation (preserving saved choices on edit).
  - Added **Search address on Google Maps** autocomplete (`GOOGLE_MAPS_API_KEY`) with OpenStreetMap/Nominatim + Leaflet fallback that autofills `Address`, `City`, `Latitude`, and `Longitude`.
  - Added **Property Photos** multi-file upload (max 10 PNG/JPEG/WebP, removable live thumbnail previews, cover badge), raised Express JSON/URL-encoded body limit to `25mb`, and updated CSP headers for Google Maps / Nominatim / Leaflet.
  - Fixed **Cashfree, Tax & House Rules (Optional)** expand/collapse toggle (`#advancedPropToggleBtn`) with smooth chevron rotation and Bootstrap/fallback toggling in Light & Dark modes.
- **Properties List Card & Public Directory (`owner/dashboard.ejs`, `public/find-pg.ejs`):**
  - Added cover photo thumbnail and photo count badge when photos exist.
  - Removed the `Self-Onboarding` button from the Properties & Rooms card footer next to `QR: ...`.
- **Room / Bulk Add Units Facilities (`property-layout.ejs`, `property-setup.js`):**
  - Added **AC**, **Attached Bathroom**, **Common Bathroom**, and **Balcony** chips in both Single Add/Edit Drawer and Bulk Add Modal, enforcing mutual exclusivity between `Attached Bathroom` and `Common Bathroom`.
  - Strict defaults for new rooms/bulk add: `AC` checked, `Attached Bathroom` unchecked, `Common Bathroom` unchecked, `Balcony` unchecked.
  - Displayed `Common Bath` badges on unit cards and onboarding bed cards.
- **Bed Detail Drawer Walk-In & Reserve Bed Flows (`occupancy-grid.ejs`, `ops-modals.ejs`, `app.js`, `onboarding-wizard.ejs`, `onboarding-wizard.js`, `opsRoutes.js`, `GuestOnboardingDtos.cs`, `GuestOnboardingService.cs`):**
  - Added `data-property-id` and `data-room-id` to `.bed-tile` elements and fixed `makeModalButton` in `app.js` to wait for `hidden.bs.offcanvas` before opening modals (eliminating stuck backdrops).
  - Updated **Direct Walk-In Check-In** on vacant beds to close the drawer and navigate to `?tab=onboarding&propertyId=...&roomId=...&bedId=...&mode=walkin`, pre-selecting the exact property/floor/room/bed in Mode A.
  - Upgraded **Reserve Bed (`#bookBedModal`)** with Reservation/Security Deposit default (from room deposit or bed rent), WhatsApp Number, Expected Check-In Date, Payment Mode, and optional Notes.
  - Updated **Reserved** bed drawer with **Complete Check-In** linking to `?tab=onboarding&...&bookingId=...&paidDeposit=...&mode=walkin`, crediting the paid booking deposit in both the UI summary and `GuestOnboardingService.OnboardManualAsync` while marking the `AdvanceBooking` as `CheckedIn` and triggering the Emerald PDF receipt when paid.
- **Billing Cycles (Anniversary vs. 1st-of-Month Pro-Rata) & T-2 / Due-Day Reminders (`GuestStay.cs`, `GuestOnboardingInvite.cs`, `AddGuestBillingCycleAndReminders`, `RentCalculationService.cs`, `GuestOnboardingService.cs`, `CommunicationService.cs`, `onboarding-wizard.ejs`, `onboarding-wizard.js`, `opsRoutes.js`):**
  - Added `BillingCycleType` (`Anniversary` | `CalendarFirst`), `NextDueDate`, `InitialProrataDays`, `InitialProrataAmount`, `PreDueReminderSentForDueDate`, and `DueDayReminderSentForDueDate` with EF Core migration `AddGuestBillingCycleAndReminders`.
  - Added `RentCalculationService.ComputeBillingCycleTerms` (inclusive pro-rata rounded to nearest rupee for `CalendarFirst`, clamped next-month anniversary for `Anniversary`) and cycle-aware `ComputeMonthlyDueDate`.
  - Updated `CommunicationService.RunDailyNotificationsAsync` to send `pg_rent_payment_reminder` at **T-2 days** and **on the Due Date** (plus existing overdue reminders), deduplicating per due date and logging `wa.me` fallback URLs if Meta fails.
  - Added **Billing Cycle** toggle and live **Payment & Reminder Summary Card** in Step 2 of `onboarding-wizard.ejs` + `onboarding-wizard.js`.
- **Owner Properties Location & Name Filter Bar (`owner/dashboard.ejs`):**
  - Added client-side **Location** dropdown (populated dynamically from unique `city` and comma-separated `address` segments) + real-time **PG Name** search input (`AND` logic) above the property cards on `/owner?tab=properties`.
  - Default-sorted property cards alphabetically by Location (`city`/`address`) then PG Name, with a live `Showing X of Y properties` badge, `Clear` button, and empty-state `Reset Filters` card.
- **Role-Based Top Header CTA (`layout.ejs`, `admin/dashboard.ejs`):**
  - Updated the authenticated top-right CTA in `layout.ejs` so `SuperAdmin` sees **`+ Register PG`** (linking to `/admin?tab=owners#create-pg-owner`) while `PgOwner` and `PgManager` retain **`+ Onboard Guest`**.
  - Added `#create-pg-owner` anchor and `#createPgOwnerFullName` auto-scroll + focus handling on `/admin?tab=owners` when clicking **`+ Register PG`** from anywhere in the SuperAdmin Console.
- **Pre-Production Check (2026-12-19):**
  - Verified `dotnet build --no-restore` (`0 Error(s)`), zero secrets staged or hardcoded in tracked files, `App:FrontendUrl` separation (`https://pg-management-app-0byq.onrender.com` vs `http://localhost:3000`), and idempotent EF Core migration `20261219090109_AddBillingRules`.
- **Cashfree, Tax & House Rules Toggle Fix (`property-setup-form.ejs`, `property-setup.js`):**
  - Replaced Bootstrap's `.collapse` / `bootstrap.Collapse` on `#advancedPropFields` with a self-contained vanilla JS toggle (`d-none` + `hidden` + `aria-expanded` + 180° chevron rotation) so clicking **Cashfree, Tax & House Rules (Optional)** reliably expands and collapses in Light, Dark, and Auto modes without submitting the form.
- **Public Landing Page & Centered PG Directory as Default Entry Route (`landing.ejs`, `authRoutes.js`, `PublicController.cs`, `Phase6Dtos.cs`):**
  - Updated `GET /` to redirect logged-in users to their role dashboard and render `public/landing` (instead of redirecting to `/login`) for logged-out visitors.
  - Enriched `GET /api/public/pgs` and `PublicPgListingDto` with `PgType`, `Amenities`, and `ListingType` (`Partner`, ready for future `Listed`/external PGs) plus `search`, `pgType`, and `maxRent` filters.
  - Added centered hero (`Find Your Next PG Stay`), search/filter bar, and responsive 1/2/3-column card grid with cover photo/placeholder, `Verified`/`Listed` + `PG Type` badges, rent, available beds, amenities pills (`+N more`), and `View Details`.
- **Sidebar & Public Header Cleanup (`layout.ejs`, `navbar.ejs`, `theme-toggle.ejs`):**
  - Removed `Public Directory` from the logged-in sidebar across `SuperAdmin`, `PgOwner`, and `PgManager` (and removed the empty `Property & Beds` group for `PgManager`), keeping `/find-pg` accessible from the landing page & footer.
  - Added `iconOnly` support to `theme-toggle.ejs` with `title` and `aria-label` attributes (`Light mode`, `Dark mode`, `System default`).
  - Updated public `navbar.ejs` to render only the icon-only theme toggle, `Contact`, and `Sign In` (removing `Find a PG`) with `flex-nowrap` / `text-nowrap` so mobile headers stay single-row without wrapping.
- **PG-Level & Room-Level Billing Rules + Targeted WhatsApp Notices (`BillingRule.cs`, `AddBillingRules`, `BillingRulesController.cs`, `RentCalculationService.cs`, `ownerRoutes.js`, `opsRoutes.js`, `billing-section.ejs`, `billing-rules-section.ejs`):**
  - Added `BillingRule` entity (`PropertyId`, nullable `RoomId`, `RuleType`: `RentIncrease`/`LateFee`, `RentDeltaAmount`, `EffectiveMonth`, `LateFeeType`: `Fixed`/`PerDay`, `LateFeeAmount`, `GraceDays`, `MaxLateFeeCap`, `Note`, `IsActive`, `CreatedAtUtc`, `LastNotifiedAtUtc`) with tenant query filter and idempotent migration `20261219090109_AddBillingRules`.
  - Updated `GenerateMonthlyInvoicesAsync` and `GenerateInvoiceForStayAsync` to apply active `RentIncrease` rules matching `EffectiveMonth <= BillingMonth` (Room-Level overrides PG-Level).
  - Updated `ApplyLateFeesAsync` to apply active `LateFee` rules (`Fixed` or `PerDay`, `GraceDays`, optional `MaxLateFeeCap`), falling back to global options when no rule exists.
  - Added `WhatsApp:Templates:RentRuleNotice = "pg_rent_rule_notice"` and `POST /api/billing-rules/{id}/notify-guests` (6-param Meta template or `wa.me` fallback checklist), updating `LastNotifiedAtUtc` and logging to `CommunicationLogs`.
  - Added **Configure Rules (Rent & Late Fees)** 2-tab modal, **Active Rules** list with `Entire PG` / `Room` badges & **Notify Affected Guests on WhatsApp** button, and **Affected Guests WhatsApp Checklist Modal** in `/owner?tab=billing`.
- **Compact Mobile-First Emerald Receipt PDF & WhatsApp Delivery (`InvoicePdfService.cs`, `InvoiceReceiptService.cs`, `WhatsAppNotificationService.cs`, `InvoicesController.cs`, `GuestOnboardingService.cs`, `publicRoutes.js`, `onboard-guest.ejs`, `pay-invoice.ejs`, `billing-section.ejs`, `guest/dashboard.ejs`):**
  - Added `QuestPDF` (Community license) and `QRCoder` packages to `/backend`.
  - Built `InvoicePdfService` with the **Option 3 Emerald Card** layout (`#10B981` banner with white building icon & property name only — zero "PGMS Pro" branding, `Payment Successful` hero, `PAID` badge, key-value summary rows, amount breakdown with `#ECFDF5` total row, minimal footer + verification QR code).
  - Added `[AllowAnonymous] GET /api/invoices/{id}/pdf` supporting signed `?token=` or authenticated access (proxied via `GET /invoices/:id/pdf` in Express).
  - Added `SendDocumentMessageAsync` (Meta `/media` upload + `document` message) and `InvoiceReceiptService.TrySendPaymentReceiptAsync`, triggered non-blockingly on Cashfree activation, manual payment recording, and UPI proof approval.
  - Added **Download Receipt PDF** and **Send Receipt on WhatsApp** buttons across `/onboard/:token`, `/pay/:id`, **Billing & Invoices**, and **Guest Portal**.
- **Frontend Base URL Config Separation (`appsettings*.json`, `frontend/.env.development`, `InvoicesController.cs`, `GuestOnboardingService.cs`, `OnboardingInvitesController.cs`):**
  - Added `App:FrontendUrl` (`http://localhost:3000` in `appsettings.Development.json`, `https://pg-management-app-0byq.onrender.com` in `appsettings.json`) and `FRONTEND_URL=http://localhost:3000` in `frontend/.env.development`.
  - Updated all three `ResolveFrontendBaseUrl` helpers to read `App:FrontendUrl` first, falling back to `FRONTEND_URL` then `http://localhost:3000`.
- **Meta `pg_rent_payment_reminder` Automated Job Wiring (`NotificationOptions.cs`, `appsettings*.json`, `WhatsAppNotificationService.cs`, `CommunicationService.cs`):**
  - Added `WhatsApp:Templates:RentPaymentReminder = "pg_rent_payment_reminder"` (with `WhatsAppTemplateNames` binding alongside `RentReminderTemplateName`) and set `Notifications:ReminderDaysBeforeDue = 2`.
  - Wired `CommunicationService.RunDailyNotificationsAsync` to call `IWhatsAppNotificationService.SendRentPaymentReminderAsync` when `Provider != WaLink`, exclude `PendingVerification` stays, and persist `LastReminderSentAt` on success.
  - Preserved the exact Meta-approved template schema (5 body parameters + dynamic `Pay Rent Now` URL button passing `{invoiceId}`) to prevent `#132000` parameter-count rejections.
- **Check-In-Anchored Monthly Due Dates & 2-Day WhatsApp Reminders (`RentCalculationService.cs`, `BillingDtos.cs`, `DomainMappers.cs`, `InvoicesController.cs`, `opsRoutes.js`, `billing-section.ejs`, `app.js`):**
  - Added `ComputeMonthlyDueDate(checkInDate, year, month)` so monthly invoices anchor to the guest's `CheckInDate` (`CheckIn = 01/12/2026` → `DueDate = 01/01/2027`, clamping 29/30/31 safely via `DateOnly.AddMonths(1)` / `Math.Min`).
  - Added `ReminderDate` (`DueDate.AddDays(-2)`) and `CheckInDate` to `RentInvoiceDto`.
  - Added `POST /api/invoices/{id}/mark-reminded` (and Express proxy `POST /ops/invoices/:id/mark-reminded`) to persist `LastReminderSentAt` and log a `RentReminder` communication entry.
  - Updated `Rent Invoices` (`billing-section.ejs`) to format dates as `DD/MM/YYYY`, show `Reminder on DD/MM/YYYY` badge (highlighted amber/yellow when `Today >= DueDate - 2 days` and unpaid), keep compact wrapping/mobile-friendly actions, and open `wa.me` with the exact pre-filled rent amount, due date, and payment URL while simultaneously marking reminded.
  - Updated existing Invoice `#7` (`Chandan Kumar`, `CheckInDate = 2026-12-01`) to `DueDate = 2027-01-01` (`ReminderDate = 2026-12-30`).
- **Onboarding Billing Mismatch Fix (`RentCalculationService.cs`, `GuestOnboardingService.cs`, `billing-section.ejs`, `onboard-guest.ejs`):**
  - Root cause: `ApplyLateFeesAsync` applied a `₹1,000` late fee to initial onboarding Invoice `#7` (`CheckInDate = 2026-12-01` -> `DueDate = 2026-12-04`) while the stay was still `PendingVerification`, inflating `₹8,500 + ₹5,000 = ₹13,500` to `₹14,500` and causing Cashfree verification to reject with `amount_mismatch`.
  - Excluded `GuestStayStatus.PendingVerification` stays from `RentCalculationService.ApplyLateFeesAsync`.
  - Clamped initial onboarding invoice `DueDate` in `CompleteSelfOnboardingAsync` to at least `today + 3 days`, and validated `ComputeInitialPayable` matches `CalculateInvoiceTotal` before creating Cashfree links.
  - Updated `VerifyOnboardingPaymentAsync` to return `Status = "AMOUNT_MISMATCH"` with a descriptive discrepancy message and stopped polling immediately on `onboard-guest.ejs`.
  - Split `Rent`, `Deposit / Extras`, `Late Fee`, and `Total` into separate labeled columns in `frontend/views/partials/billing-section.ejs` (showing `Elec:` and `Disc:` sub-labels cleanly when non-zero).
  - Corrected existing Invoice `#7` (`Chandan Kumar`, `2026-12`) in `PgManagementDb` to `LateFee = 0.00`, `TotalAmount = 13500.00`, `DueDate = 2026-12-22`, `Status = Unpaid`.
- **Guest Self-Onboarding Cashfree Active Payment Verification (`CashfreeService.cs`, `GuestOnboardingService.cs`, `PublicController.cs`, `publicRoutes.js`, `onboard-guest.ejs`):**
  - Appended `order_id={linkId}` to Cashfree `return_url` in `CompleteSelfOnboardingAsync`.
  - Added active Cashfree verification endpoints (`GET /api/public/onboard/{token}/status` and `POST /api/public/onboard/{token}/verify-payment`) backed by `VerifyOnboardingPaymentAsync`, querying Cashfree's Links API (with 404 fallback to Orders API) and checking `/orders/{id}/payments` for `SUCCESS` status.
  - Idempotently calls `ActivateFromCashfreeWebhookAsync` on confirmed `PAID` to record the `PaymentTransaction`, mark `RentInvoice` Paid, activate `GuestStay`, move `Bed` from `Reserved` to `Occupied`, and mark `GuestOnboardingInvite` Active.
  - Added structured request/response HTTP status logging in `CashfreeService`.
  - Proxied `GET /onboard/:token/status` in Express and triggered immediate active verification on `GET /onboard/:token?payment=returned`.
  - Replaced infinite reload loop in `onboard-guest.ejs` with bounded polling (15 attempts / ~60s at 4s intervals), stopping the spinner cleanly with the returned Cashfree status or API error, and wired the **Refresh Status** button to the same active check.
- **Guest Self-Onboarding OTP Gate Removed (`onboard-guest.ejs`, `GuestOnboardingService.cs`):**
  - Removed Step 1 WhatsApp OTP card (`Send OTP`, `6-digit OTP`, `Verify OTP`, and OTP JS handlers) from `/onboard/:token` & `/register/:token`, rendering the **Guest Registration & KYC Form** directly below the summary card with the invite phone pre-filled and locked (`readonly`).
  - Removed the `OtpVerifiedAtUtc` requirement in `GuestOnboardingService.CompleteSelfOnboardingAsync` (still validates token existence, expiry, not already completed/cancelled, and house rules/KYC), and resolved masked phone submissions cleanly from `invite.WhatsAppNumber`.
- **Guest Onboarding Default Mode & Floor/Room Pill Selector (`onboarding-wizard.ejs`, `onboarding-wizard.js`):**
  - Defaulted **Step 0: Choose Onboarding Mode** to **Guest fills the details** (Mode B — WhatsApp self-onboarding active border/checked state, Mode A manual KYC form hidden, right-hand Payable Summary showing 48-hour hold & WhatsApp link button) on page load, property switch, and Reset, while preserving seamless manual switching to **I will fill the details**.
  - Removed `All Floors` as the default active selection on page load, property switch, and Reset; now automatically selects the lowest floor with at least 1 vacant bed and activates the first vacant room/hall in ascending natural order (`localeCompare(..., { numeric: true, sensitivity: 'base' })`).
  - Displays horizontally scrollable (mobile) / wrapping (desktop) selectable pills for each room/hall on the selected floor beside the floor pills and renders only that selected room/hall's bed grid below, while keeping `All Floors` and all search/AC/Sharing/Max Rent/Bath filters working seamlessly.

## [Mobile-Ready UI, 3-Way Theme System & Effortless Detail Views] - 2026-12-05
### Added & Changed
- **Zero-Flicker Light / Dark / System Theme System:** Created `frontend/public/css/theme.css` with semantic Light (`#F8FAFC`/`#FFFFFF`) and Dark (`#0B1120`/`#111827`) CSS custom properties, dark-mode Bootstrap 5.3 & Chart.js styling, inline anti-flicker script in `frontend/views/partials/head.ejs`, live `prefers-color-scheme` listener in `frontend/public/js/theme.js`, and 3-way segmented pill toggle (`frontend/views/partials/theme-toggle.ejs`) in top header, mobile drawer, and public navbar (`/login`, `/onboard/:token`, `/find-pg`).
- **PWA & Mobile-App Ready Shell:** Added `frontend/public/manifest.json`, SVG icons (`frontend/public/icons/icon-192.svg`, `icon-512.svg`), `viewport-fit=cover` + `env(safe-area-inset-*)` padding, `44px` minimum touch targets, `1rem` mobile input sizing, `overflow-x: hidden`, updated `< 768px` bottom navigation (`Home`, `Rooms & Beds`, `Guests`, `Billing`, `More` / Guest `My Stay`, `Payments`, `Food & Help`, `Profile`), and stacked mobile summary cards (`d-md-none`) across `admin/dashboard.ejs`, `owner/dashboard.ejs`, `manager/dashboard.ejs`, `guest/dashboard.ejs`, `billing-section.ejs`, `payments-section.ejs`, `staff-section.ejs`, and `onboarding-wizard.ejs`.
- **Guest Portal & Instant Guest/Bed Detail Drawer:** Enriched `GuestStayDto` (`backend/DTOs/GuestStayDtos.cs`, `DomainMappers.cs`) and added `PUT /api/guests/my-profile` (`backend/Controllers/GuestsController.cs`) + `POST /guest/profile` (`frontend/routes/guestRoutes.js`). Upgraded `frontend/views/guest/dashboard.ejs` with Digital PG Stay Card (AC/Bath badges & emergency contact), Current Due card, vertical Rent Receipt Timeline, and editable Profile & KYC Details. Unified `#bedDetailDrawer` in `frontend/views/partials/ops-modals.ejs` + `frontend/public/js/app.js` (bottom sheet on mobile) for both bed tiles and guest cards/rows with KYC status, open balance due, and 1-tap WhatsApp/Record Payment actions.

## [Session Security, Server-Side Token Revocation & 10-Minute Auto-Logout] - 2026-12-05
### Added & Changed
- **Backend Token Revocation & 10-Minute JWTs:** Added `TokenVersion` and `LastActivityAtUtc` to `User` (`backend/Domain/Entities/User.cs`, `AppDbContext.cs`, migration `20261205104054_AddAuthTokenVersion`). Updated `JwtTokenService` and `appsettings*.json` (`ExpiryMinutes: 10`) to include `"tv"` claim with 10-minute expiration, configured `JwtBearerEvents.OnTokenValidated` (`ClockSkew = TimeSpan.Zero`) in `backend/Program.cs` to reject revoked/deactivated tokens with `401 Unauthorized`, and added `POST /api/auth/logout` and `POST /api/auth/refresh` in `AuthController` (plus `TokenVersion` bump on deactivation in `UsersController`).
- **Frontend Cookie Hardening, No-Cache & Global 401 Redirect:** Set 10-minute `maxAge` default in `frontend/middleware/cookieConfig.js`, added `noCacheProtectedRoutes` and `handleApiUnauthorized` in `frontend/middleware/authMiddleware.js` (wired across `server.js`, `authRoutes.js`, `adminRoutes.js`, `ownerRoutes.js`, `managerRoutes.js`, `guestRoutes.js`, `opsRoutes.js`, and `app.js`), added `POST/GET /logout` backend revocation and `/login?msg=logged_out|session_expired` banners in `views/auth/login.ejs`, and added `pageshow` bfcache reload in `views/partials/layout.ejs`.
- **10-Minute Inactivity Auto-Logout & Keep-Alive:** Added `frontend/public/js/idle-timeout.js` (throttled activity listeners, 9-minute warning modal with 60s live countdown and **Stay Logged In**, automatic `POST /logout?reason=timeout` at 10 minutes, and 4-minute background `POST /session/keepalive` sliding refresh).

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
