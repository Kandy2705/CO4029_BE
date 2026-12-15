# Admin backend deployment

## Required Supabase migration

Run `Database/Migrations/20260907_add_user_is_active.sql` in the Supabase SQL editor before deploying the updated API. The migration keeps every existing user enabled by using `NOT NULL DEFAULT true`.

Run `Database/Migrations/20261007_building_coordinates_double_precision.sql` as well. It widens `building.latitude/longitude` from `real` (about 7 significant digits, so longitude kept only about 4 decimals and could be several metres off) to `double precision`, which matches the `double?` properties in the API. Existing values stay as they are, so re-pick buildings on the admin map to get full precision.

Run `Database/Migrations/20261210_add_user_avatar.sql` for profile pictures. It adds `user.avatar_path` (nullable) and creates the private Storage bucket `avatars` (2 MB, JPEG/PNG only). The bucket stays private: the API writes with the service-role key and returns signed links (valid one day) as `avatarUrl` in `GET /users/me`, `PUT /users/update-customer` and the avatar endpoints.

Run `Database/Migrations/20261213_add_campus_and_entrances.sql` **before** deploying the multi-campus API: building reads and writes now use `building.campus_id` and the `campus` table, so the old schema makes them fail. It creates `campus` (each with its own ENU origin) and `building_entrance`, adds `building.campus_id`, puts every existing building on the seeded campus `campus-ly-thuong-kiet`, and turns each building's lat/lon into its primary entrance "Cổng chính". It is idempotent.

Run `Database/Migrations/20261210_support_status_and_category_fields.sql` too. It adds `question.status` (`Pending`, `InProgress`, `Resolved`, default `Pending`) and `question.note`, and `category.description`, `category.display_order` (default 0) and `category.is_active` (default true). Every new `NOT NULL` column has a default, so existing questions and categories keep working. The admin portal's support pages need this migration and the new endpoints `PUT /contacts/questions/{id}/status` and `POST /contacts/categories/bulk-delete`.

## Bootstrap the first Admin

The public registration API intentionally continues to create only `Customer` accounts. After creating the first account through the existing registration flow, promote that account from a trusted Supabase SQL session:

```sql
UPDATE public."user"
SET role = 'Admin', is_active = true
WHERE email = '<admin-email>';
```

Do not expose an unauthenticated "create admin" endpoint.

## Environment variables / Azure App Settings

Required:

- `Supabase__Url`
- `Supabase__ServiceRoleKey`

Configure each production web origin as an indexed setting:

- `Cors__AllowedOrigins__0`
- `Cors__AllowedOrigins__1`

Existing optional integrations continue to use:

- `ChatbotUrl`
- `ChatbotApiKey`
- `GmailSender`
- `GmailAppPassword`

Legacy keys `supabaseUrl`, `supabaseApiKey`, and `SupabaseAdminKey` are still read as a temporary backward-compatible fallback. New deployments should use the nested environment keys above.

## Mobile account endpoints

`Supabase__ServiceRoleKey` is also required by the mobile account flows: registration creates the Auth user
already confirmed (the email was proven by OTP), and password reset / email change update the Auth user through
the admin API. `GmailSender` and `GmailAppPassword` must be set for any OTP to be delivered.

| Endpoint | Auth | Purpose |
|---|---|---|
| `POST /api/v1/users/register/request-otp` | – | Send a registration code (409 if the email is taken) |
| `POST /api/v1/users/verify-otp` | – | Check a `register`/`reset` code without consuming it |
| `POST /api/v1/users/create-customer` | – | Create a customer; `otpCode` is now required |
| `POST /api/v1/users/forgot-password` | – | Send a reset code (same answer for unknown emails) |
| `POST /api/v1/users/reset-password` | – | Set a new password with the reset code |
| `POST /api/v1/users/request-email-change` | Bearer | Send a code to the new address |
| `POST /api/v1/users/change-email` | Bearer | Change the email with that code |
| `POST /api/v1/users/refresh-token` | – | Exchange a refresh token for a new session |
| `GET /api/v1/campus/map` | Bearer | Buildings → floors → rooms for any active user |
| `PUT /api/v1/users/update-customer` | Bearer | Name, phone, gender, birthday (only the fields sent change) |
| `PUT /api/v1/users/avatar` | Bearer | Replace the profile picture: multipart field `file`, JPEG or PNG (checked by content), at most 2 MB |
| `DELETE /api/v1/users/avatar` | Bearer | Remove the profile picture |

OTP rules: 4 digits from a cryptographic RNG, valid 5 minutes, 60 s resend cooldown (HTTP 429 with
`Retry-After`), single use, 5 wrong guesses invalidate the code.

Tests: `dotnet test Tests/CO4029_BE.Tests` (in-memory fakes, no Supabase or SMTP needed).

## Credential rotation

The previous Supabase service-role credential was committed to source control. Removing it from the current file does not remove it from Git history. Rotate that credential in Supabase, update Azure App Settings, and revoke the old credential.

Development permits any CORS origin only when no origins are configured. Non-development environments allow cross-origin requests only from configured origins.

## Gap features (statistics, error log, feedback, events, review, area permissions, guest mode)

Run `Database/Migrations/20261215_gap_features.sql` **before** deploying this API version. It creates
`navigation_log`, `error_log`, `feedback`, `campus_event`, `content_change_request` and `staff_area_assignment`
(row level security on, no policies) and is idempotent. The unique index on `staff_area_assignment` uses
`NULLS NOT DISTINCT` (PostgreSQL 15+, which Supabase runs). The full contract is `docs/GAP_FEATURES_CONTRACT.md`.

Behaviour changes for existing clients:

- `GET /api/v1/campus/map` no longer needs a token (a token that is sent must still be valid, otherwise 401).
- Employees: `POST /buildings` and `PUT /buildings/{id}` now answer **202** with a change request instead of
  writing the building; `DELETE /buildings/{id}` is Admin only (403). Admin behaviour is unchanged.
- Writes on floors, rooms, entrances and events need the area rule: an Employee must have the building, or its
  campus, assigned in `/admin/area-assignments` (403 otherwise). An Employee with no assignment can only read.

| Endpoint | Auth | Purpose |
|---|---|---|
| `POST /api/v1/navigation/logs` | optional (rate limit `public`) | Search / NavigationStart / NavigationArrive / NavigationCancel event |
| `POST /api/v1/feedback` | optional (`public`) | Rating 1–5 with a category and an optional comment |
| `POST /api/v1/error-logs` | optional (`public`) | Error reported by the app (stored with source `App`) |
| `GET /api/v1/events/upcoming` | optional (`public`) | Published events not over yet, `days` 1..90 |
| `POST /api/v1/guest/chat` | optional (`guest-chat`) | One assistant answer, nothing stored |
| `GET/DELETE /api/v1/navigation/history` | Bearer | Route history; delete detaches the logs (kept for statistics) |
| `GET /api/v1/users/me/areas` | Bearer | `{ isAdmin, campusIds, buildingIds }` |
| `GET /api/v1/admin/statistics/navigation` | Employee+ | Access statistics (by day / hour in Vietnam time) |
| `GET /api/v1/admin/navigation-logs` | Admin | Paged navigation logs |
| `GET /api/v1/admin/error-logs`, `/summary`, `PATCH /{id}` | Admin | Error log, summary, resolve |
| `GET /api/v1/admin/feedback`, `/summary`, `PATCH /{id}` | Admin | Feedback list, summary, review |
| `GET/POST /api/v1/events`, `GET/PUT/DELETE /events/{id}`, `POST /events/{id}/submit` | Employee+ (area rule) | Events |
| `POST /api/v1/events/{id}/review` | Admin | Publish or reject (a note is required to reject) |
| `GET /api/v1/change-requests`, `GET /{id}`, `POST /{id}/cancel` | Employee+ | Own requests (Admin: all) |
| `POST /api/v1/change-requests/{id}/review` | Admin | Approve (applies the change) or reject |
| `GET/POST /api/v1/admin/area-assignments`, `DELETE /{id}` | Admin | Assign a campus or a building to an Employee |

Guest routes accept the optional header `X-Guest-Id` (a UUID; anything else is ignored). Rate limits are per client
IP: 60 requests/min for `public`, 10/min for `guest-chat`, answered with 429 `RATE_LIMITED`. The client IP comes
from `X-Forwarded-For` (last entry only, as appended by the App Service front end). Optional settings
`RateLimiting__PublicPerMinute` and `RateLimiting__GuestChatPerMinute` change the limits.

Unexpected 500 errors of the API are written to `error_log` with source `Api` and context `<METHOD> <route>`
(exception type, message and stack frames only; tokens are masked). Writing is best-effort and happens in the
background, so a failure there never changes the response.
