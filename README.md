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
On startup, the API applies the existing EF Core migrations and seeds demo data only when the database is empty. No default passwords are created. Before first startup, configure these values using .NET User Secrets locally or a secret manager in hosted environments:
```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<your-postgresql-connection-string>" --project backend/PgManagement.Api.csproj
dotnet user-secrets set "Jwt:Key" "<random-secret-at-least-32-bytes>" --project backend/PgManagement.Api.csproj
dotnet user-secrets set "SUPERADMIN_INITIAL_PASSWORD" "<unique-initial-password>" --project backend/PgManagement.Api.csproj
dotnet user-secrets set "DEMO_OWNER_INITIAL_PASSWORD" "<unique-demo-password>" --project backend/PgManagement.Api.csproj
dotnet user-secrets set "DEMO_MANAGER_INITIAL_PASSWORD" "<unique-demo-password>" --project backend/PgManagement.Api.csproj
```
Configure payment, WhatsApp, and SMTP credentials through environment variables or a secret manager (for example `Jwt__Key`, `WhatsApp__AccessToken`, `Razorpay__WebhookSecret`, and `Cashfree__WebhookSecret`). Never commit real values.

### 2. Frontend BFF (`/frontend`)
Copy `frontend/.env.example` to `frontend/.env`, install dependencies, and start Express:
```bash
cd frontend
npm install
node server.js
```
Open `http://localhost:3000`.
