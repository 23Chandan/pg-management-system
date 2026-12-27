# WhatsApp Message Templates Reference

This document is a read-only reference generated from the Meta WhatsApp Business API templates payload (`data` array, 3 templates).

---

## Summary Table

| # | Template Name | ID | Status | Category | Language | Header | Variables | Buttons |
|---|---|---|---|---|---|---|---|---|
| 1 | `hello_world` | `3541983679317063` | `APPROVED` | `UTILITY` | `en_US` | `TEXT` (`Hello World`) | None | None |
| 2 | `jaspers_market_order_confirmation_v1` | `2469903480420520` | `APPROVED` | `UTILITY` | `en_US` | `TEXT` (`Order confirmed`) | `{{1}}`, `{{2}}`, `{{3}}` | URL (`Visit order details`) |
| 3 | `jaspers_market_plain_text_v1` | `992889966914553` | `APPROVED` | `MARKETING` | `en_US` | None | None | None |

---

## 1. `hello_world`

- **Template ID:** `3541983679317063`
- **Status:** `APPROVED`
- **Category:** `UTILITY`
- **Language Code:** `en_US`
- **Parameter Format:** `POSITIONAL`
- **Header (`TEXT`):** `Hello World`
- **Body Text:**
  > Welcome and congratulations!! This message demonstrates your ability to send a WhatsApp message notification from the Cloud API, hosted by Meta. Thank you for taking the time to test with us.
- **Variables:** None
- **Footer:** `WhatsApp Business Platform sample message`
- **Buttons:** None

---

## 2. `jaspers_market_order_confirmation_v1`

- **Template ID:** `2469903480420520`
- **Status:** `APPROVED`
- **Category:** `UTILITY`
- **Language Code:** `en_US`
- **Parameter Format:** `POSITIONAL`
- **Header (`TEXT`):** `Order confirmed`
- **Body Text:**
  ```text
  Hi {{1}},

  Thank you for your purchase! Your order number is {{2}}.

  We'll start getting your farm fresh groceries ready to ship.

  Estimated delivery:  {{3}}.

  We will let you know when your order ships.
  ```
- **Variables:**
  - `{{1}}`: Customer's name
  - `{{2}}`: Order number / identifier
  - `{{3}}`: Estimated delivery date or timeframe
- **Footer:** `developers.facebook.com`
- **Buttons:**
  - **Type:** `URL`
  - **Text:** `Visit order details`
  - **URL:** `https://developers.facebook.com/docs/whatsapp/business-management-api/message-templates/utility-templates`

---

## 3. `jaspers_market_plain_text_v1`

- **Template ID:** `992889966914553`
- **Status:** `APPROVED`
- **Category:** `MARKETING`
- **Language Code:** `en_US`
- **Parameter Format:** `POSITIONAL`
- **Header:** None
- **Body Text:**
  > Welcome to Jasper’s Market, your local grocery store providing farm-fresh produce and high-quality goods!
- **Variables:** None
- **Footer:** None
- **Buttons:** None

---

## PGMS Pro Production Templates — Meta WhatsApp Manager Notes

### `pg_payment_receipt_pdf` (Language: `en`)
> [!IMPORTANT]
> **Meta WhatsApp Manager Update Required:** Ensure the `pg_payment_receipt_pdf` template body in Meta WhatsApp Manager includes `{{8}}` for **Next Payment Date** (`dd/MM/yyyy`).
- **Body Parameters:**
  - `{{1}}`: Guest Full Name
  - `{{2}}`: PG Property Name
  - `{{3}}`: Floor / Room / Bed label
  - `{{4}}`: Invoice Number (e.g., `INV-007`)
  - `{{5}}`: Amount Paid (formatted, e.g., `10,145.00`)
  - `{{6}}`: Payment Date (`dd/MM/yyyy`)
  - `{{7}}`: Public Receipt PDF URL (`/invoices/{id}/pdf?token=...`)
  - `{{8}}`: Next Payment Date (`dd/MM/yyyy` from `Stay.NextDueDate` or `Invoice.DueDate`, fallback `N/A`)
