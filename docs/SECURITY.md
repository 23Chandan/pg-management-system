# Security configuration and operations

## Required configuration

- PostgreSQL: `ConnectionStrings__DefaultConnection` or `DATABASE_URL`
- JWT: `Jwt__Key` (random, at least 32 bytes), `Jwt__Issuer`, and `Jwt__Audience`
- First-time empty-database provisioning: `SUPERADMIN_INITIAL_PASSWORD`, `DEMO_OWNER_INITIAL_PASSWORD`, and `DEMO_MANAGER_INITIAL_PASSWORD`
- Frontend BFF: `API_BASE_URL` and `FRONTEND_ORIGIN` (comma-separated trusted origins outside Development)
- Payment, WhatsApp, and SMTP credentials only when the corresponding integration is enabled

Use .NET User Secrets for local backend development and ignored `.env.development.local` / `.env.qa.local` files for local frontend configuration. Use the hosting platform's secret manager in deployed environments. Do not commit credentials or paste them into logs/issues.

## Authentication lifecycle

JWTs are short-lived and include a token-version claim. Logout increments the user's token version; API token validation checks the current version and active status on every authenticated request. Refresh currently issues a new short-lived access token using the same token-version mechanism. It is not a rotating persisted refresh-token implementation; that requires a separately approved schema change.

## CSRF and cookies

The Express BFF rejects POST, PUT, PATCH, and DELETE requests unless the Origin (or Referer origin) matches a configured trusted frontend origin. Keep `FRONTEND_ORIGIN` exact and narrow. Session cookies remain HttpOnly and use Secure in production with SameSite=Lax by default.

## Tenant selection

SuperAdmin owner overrides are accepted only as positive integers and are checked against an active PgOwner record before the request reaches controllers. Other roles continue to use their JWT tenant scope.

## Development payment simulation

Guest payment simulation endpoints are available only in Development and require explicit `RAZORPAY_WEBHOOK_SECRET` / `CASHFREE_WEBHOOK_SECRET` values. They have no built-in fallback secrets.

## Credential rotation required

Credentials previously committed to repository history must be considered compromised even after removal from the current branch. Rotate/revoke database credentials, WhatsApp access tokens, JWT signing keys, Razorpay/Cashfree webhook secrets, and any deployed demo credentials in their respective providers/environments. Coordinate repository history cleanup separately; this code change cannot rotate credentials.
