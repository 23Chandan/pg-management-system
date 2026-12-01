# PG Management System (PGMS)

Multi-tenant SaaS platform for managing PG / Co-Living properties, rooms, beds, advance bookings, guest check-ins, automated pro-rata & monthly rent billing, Razorpay online payments, and WhatsApp/SMTP guest notifications.

## Tech Stack
- **Backend (`/backend`):** ASP.NET Core Web API (`.NET 10`), Entity Framework Core 10, SQL Server LocalDB, JWT Bearer Auth, BCrypt, Meta WhatsApp Cloud API, SMTP Email.
- **Frontend (`/frontend`):** Node.js, Express 5 BFF, EJS, Bootstrap 5.3, HTTP-only JWT cookie authentication.

## Quick Start

### 1. Backend (`PgManagement.Api`)
```bash
dotnet restore backend/PgManagement.Api.csproj
dotnet run --project backend/PgManagement.Api.csproj
```
On startup, EF Core migrations (`InitialCreate`, `AddInvoiceGatewayOrderId`) run automatically against SQL Server LocalDB (`PgManagementDb`) and seed demo accounts:
- **SuperAdmin:** `superadmin@pgms.local` / `Admin@123`
- **Demo PgOwner:** `owner@demo.local` / `Owner@123`
- **Demo PgManager:** `manager@demo.local` / `Manager@123`

### 2. Frontend BFF (`/frontend`)
Copy `frontend/.env.example` to `frontend/.env`, install dependencies, and start Express:
```bash
cd frontend
npm install
node server.js
```
Open `http://localhost:3000`.
