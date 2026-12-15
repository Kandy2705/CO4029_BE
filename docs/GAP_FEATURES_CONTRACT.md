# Gap features: shared contract (backend ↔ admin site ↔ Unity app)

Written 15/12/2026. These features close the gap between the design in the thesis
(chapters 3–4) and the implementation: access statistics, error log, user feedback,
PDF/Excel export, route history, guest mode, events, review before publishing, and
per-area permissions for support staff.

All three code bases implement against this file. Do not change a field name or a
route in one place without changing it here.

## 0. Conventions (same as the existing API)

* Base path `/api/v1`. JSON is camelCase. Every response is wrapped:
  `{ "success": bool, "data": T|null, "message": string|null, "errorCode": string|null }`.
* Paged lists: `data = { items: T[], page, pageSize, totalItems, totalPages }`;
  query `page` (default 1, ≥1) and `pageSize` (default 20, 1..100).
* Errors: 400 `BAD_REQUEST`, 401 `UNAUTHORIZED`, 403 `FORBIDDEN`, 404 `NOT_FOUND`,
  409 `CONFLICT`, 429 `RATE_LIMITED`, 500 `INTERNAL_ERROR` (message never shows internals).
* Roles: `Customer`, `Employee` (support staff), `Admin`. **Guest** = no `Authorization` header.
* Guest identity: optional header `X-Guest-Id` (a UUID the app generates once and keeps).
  Stored only to group a guest's own events; never shown with personal data.
* Times are ISO-8601 UTC (`2026-12-15T03:00:00Z`). Query `from`/`to` are ISO dates or
  date-times; `from` defaults to `to − 30 days`, `to` defaults to now; range ≤ 366 days.
  Grouping "by day" and "by hour" uses Vietnam time (UTC+7).
* Text limits are checked on the server (trimmed; over-long → 400).
* `platform` values: `Android`, `iOS`, `Editor`, `Web`, `Other` (anything else → `Other`).

## 1. Database (migration `Database/Migrations/20261215_gap_features.sql`)

New tables, all `id text primary key default gen_random_uuid()::text`, RLS enabled with
no policies (the API uses the service-role key; anon/PostgREST access stays closed).

### navigation_log
| column | type | notes |
|---|---|---|
| user_id | text null → user(id) on delete set null | null for guests |
| guest_id | text null | from `X-Guest-Id` |
| session_id | text null | client UUID linking Start → Arrive/Cancel of one trip |
| event_type | text not null | `Search`, `NavigationStart`, `NavigationArrive`, `NavigationCancel` |
| building_id | text null → building(id) on delete set null | |
| room_id | text null → room(id) on delete set null | |
| destination_name | text not null | ≤ 200 |
| query | text null | ≤ 200, only for `Search` |
| platform | text not null default 'Other' | |
| distance_meters | double precision null | ≥ 0 |
| duration_seconds | double precision null | ≥ 0 |
| created_at | timestamptz not null default now() | indexes on (created_at), (user_id, created_at), (building_id) |

### error_log
| column | type | notes |
|---|---|---|
| source | text not null | `App`, `Api`, `Assistant`, `Admin` |
| level | text not null | `Warning`, `Error`, `Fatal` |
| message | text not null | ≤ 1000 |
| detail | text null | ≤ 8000 (stack trace) |
| context | text null | ≤ 200 (screen, scene or endpoint) |
| user_id | text null → user(id) on delete set null | |
| guest_id | text null | |
| platform | text not null default 'Other' | |
| app_version | text null | ≤ 50 |
| resolved | boolean not null default false | |
| resolved_at | timestamptz null | |
| resolved_by | text null → user(id) on delete set null | |
| admin_note | text null | ≤ 1000 |
| created_at | timestamptz not null default now() | index (created_at), (resolved) |

### feedback
| column | type | notes |
|---|---|---|
| user_id | text null → user(id) on delete set null | |
| guest_id | text null | |
| rating | int not null check 1..5 | |
| category | text not null | `Navigation`, `Assistant`, `Content`, `App`, `Other` |
| content | text null | ≤ 2000 |
| building_id | text null → building(id) on delete set null | |
| platform | text not null default 'Other' | |
| status | text not null default 'New' | `New`, `Reviewed`, `Resolved` |
| admin_note | text null | ≤ 1000 |
| reviewed_by | text null → user(id) on delete set null | |
| reviewed_at | timestamptz null | |
| created_at | timestamptz not null default now() | index (created_at) |

### campus_event
| column | type | notes |
|---|---|---|
| title | text not null | ≤ 200 |
| description | text null | ≤ 4000 |
| building_id | text not null → building(id) on delete cascade | |
| room_id | text null → room(id) on delete set null | room must be in that building |
| location_note | text null | ≤ 200 (e.g. "Sảnh tầng trệt") |
| start_time | timestamptz not null | |
| end_time | timestamptz not null | check end_time > start_time |
| status | text not null default 'Draft' | `Draft`, `PendingReview`, `Published`, `Rejected` |
| created_by | text null → user(id) on delete set null | |
| reviewed_by | text null → user(id) on delete set null | |
| reviewed_at | timestamptz null | |
| review_note | text null | ≤ 1000 |
| created_at, updated_at | timestamptz not null default now() | index (status, start_time) |

### content_change_request
| column | type | notes |
|---|---|---|
| entity_type | text not null | `Building` (only value for now) |
| entity_id | text null | null when `action = Create` |
| action | text not null | `Create`, `Update` |
| payload | jsonb not null | proposed values: `{name, content, latitude, longitude, campusId}` (omitted = unchanged) |
| previous | jsonb null | snapshot of the building when the request was made |
| status | text not null default 'Pending' | `Pending`, `Approved`, `Rejected`, `Cancelled` |
| requested_by | text not null → user(id) on delete cascade | |
| reviewed_by | text null → user(id) on delete set null | |
| reviewed_at | timestamptz null | |
| review_note | text null | ≤ 1000 |
| created_at | timestamptz not null default now() | index (status, created_at) |

### staff_area_assignment
| column | type | notes |
|---|---|---|
| user_id | text not null → user(id) on delete cascade | must have role Employee |
| campus_id | text null → campus(id) on delete cascade | |
| building_id | text null → building(id) on delete cascade | |
| created_by | text null → user(id) on delete set null | |
| created_at | timestamptz not null default now() | |
| | | check exactly one of campus_id / building_id is set; unique (user_id, campus_id, building_id) with NULLS NOT DISTINCT |

## 2. Permission rules

* **Area rule** `CanManageBuilding(user, building)`: Admin → yes. Employee → yes only if the
  building id is assigned to them, or the building's `campus_id` is assigned to them.
  Everyone else → no (403 `FORBIDDEN`, message "Bạn không phụ trách khu vực của tòa nhà này").
* Applied to every write on: floors, rooms, building entrances (of that building), events
  (of that building), and building change requests.
* Reading lists (buildings, floors, rooms, events) stays open to Employee+ as today.
* **Buildings**:
  * Admin: create / update / delete apply directly (unchanged).
  * Employee: `POST /buildings` and `PUT /buildings/{id}` do **not** write the building; they
    create a `content_change_request` (`Create` needs the target campus assigned to them when
    `campusId` is given, otherwise 403; `Update` needs the area rule) and answer
    **202 Accepted** with `data = ChangeRequestResponse`, message
    "Đã gửi yêu cầu thay đổi, chờ quản trị viên duyệt".
  * Employee: `DELETE /buildings/{id}` → 403 (Admin only).

## 3. Endpoints

### 3.1 Guest-accessible (no token needed; token used if present)
Rate limit per client IP: 60 requests/min (policy `public`), guest chat 10/min (policy
`guest-chat`). Over the limit → 429 `RATE_LIMITED`.

| Method | Route | Body / query | data |
|---|---|---|---|
| GET | `/campus/map` | — | unchanged `CampusMapResponse` (token now optional) |
| POST | `/navigation/logs` | `NavigationLogRequest` | `{ id }` |
| POST | `/feedback` | `FeedbackRequest` | `{ id }` |
| POST | `/error-logs` | `ErrorReportRequest` | `{ id }` |
| GET | `/events/upcoming` | `buildingId?`, `days?` (1..90, default 30) | `CampusEventResponse[]` (Published, `end_time ≥ now`, `start_time ≤ now+days`, by start) |
| POST | `/guest/chat` | `{ message }` (1..1000) | `{ reply: string }` (assistant answer, nothing stored) |

```jsonc
// NavigationLogRequest
{ "eventType": "NavigationStart", "sessionId": "uuid", "buildingId": "…"?, "roomId": "…"?,
  "destinationName": "Tòa B9", "query": null, "platform": "Android",
  "distanceMeters": 152.4?, "durationSeconds": 95.0? }
// unknown buildingId / roomId are stored as null (logging never fails because of them)

// FeedbackRequest
{ "rating": 4, "category": "Navigation", "content": "…"?, "buildingId": "…"?, "platform": "iOS" }

// ErrorReportRequest  (source is always stored as "App" for this route)
{ "level": "Error", "message": "NullReferenceException: …", "detail": "stack…"?,
  "context": "ArNavigation/B9"?, "platform": "Android", "appVersion": "1.0.3"? }
```

### 3.2 Signed-in user (any role)
| Method | Route | data |
|---|---|---|
| GET | `/navigation/history?limit=20` (1..100) | `RouteHistoryItem[]`, newest first |
| DELETE | `/navigation/history` | `true` — detaches the user's logs (user_id/guest_id set null, rows kept for statistics) |
| GET | `/users/me/areas` | `{ isAdmin: bool, campusIds: string[], buildingIds: string[] }` |

```jsonc
// RouteHistoryItem — one per NavigationStart session (sessionId; a start without sessionId is its own item)
{ "sessionId": "…", "destinationName": "Tòa B9", "buildingId": "…"?, "roomId": "…"?,
  "startedAt": "…", "endedAt": "…"?, "status": "Arrived" | "Cancelled" | "Started",
  "distanceMeters": 152.4?, "durationSeconds": 95.0? }
```

### 3.3 Statistics and logs (Employee + Admin unless marked Admin)
| Method | Route | query | data |
|---|---|---|---|
| GET | `/admin/statistics/navigation` | `from,to,campusId?,buildingId?,platform?` | `NavigationStatisticsResponse` |
| GET | `/admin/navigation-logs` | paging, `userId?,eventType?,buildingId?,from,to` | paged `NavigationLogResponse` (Admin) |
| GET | `/admin/error-logs` | paging, `source?,level?,resolved?,search?,from,to` | paged `ErrorLogResponse` (Admin) |
| GET | `/admin/error-logs/summary` | `from,to` | `ErrorLogSummaryResponse` (Admin) |
| PATCH | `/admin/error-logs/{id}` | body `{ resolved: bool, adminNote?: string }` | `ErrorLogResponse` (Admin) |
| GET | `/admin/feedback` | paging, `status?,category?,rating?,from,to` | paged `FeedbackResponse` (Admin) |
| GET | `/admin/feedback/summary` | `from,to` | `FeedbackSummaryResponse` (Admin) |
| PATCH | `/admin/feedback/{id}` | body `{ status, adminNote?: string }` | `FeedbackResponse` (Admin) |

```jsonc
// NavigationStatisticsResponse
{ "from": "…", "to": "…",
  "totalSearches": 120, "totalNavigations": 80, "totalArrivals": 61, "totalCancellations": 9,
  "arrivalRate": 0.7625,            // arrivals / navigations, 0 when no navigation
  "uniqueUsers": 14, "guestSessions": 5,
  "topDestinations": [ { "buildingId": "…"?, "destinationName": "Tòa B9",
                         "searches": 30, "navigations": 25, "arrivals": 20 } ],   // top 10 by navigations, then searches
  "topQueries": [ { "query": "b9", "count": 12 } ],                                // top 10, lower-cased, trimmed
  "byDay":  [ { "date": "2026-12-14", "searches": 3, "navigations": 2, "arrivals": 1 } ], // every day in range, zeros included
  "byHour": [ { "hour": 7, "count": 10 } ],                                         // 0..23, all hours, Start events
  "byPlatform": [ { "platform": "Android", "count": 50 } ] }

// NavigationLogResponse
{ "id", "eventType", "sessionId"?, "userId"?, "userName"?, "userEmail"?, "isGuest": bool,
  "buildingId"?, "buildingName"?, "roomId"?, "destinationName", "query"?, "platform",
  "distanceMeters"?, "durationSeconds"?, "createdAt" }

// ErrorLogResponse
{ "id", "source", "level", "message", "detail"?, "context"?, "userId"?, "userEmail"?,
  "platform", "appVersion"?, "resolved", "resolvedAt"?, "resolvedByName"?, "adminNote"?, "createdAt" }
// ErrorLogSummaryResponse
{ "total", "unresolved", "bySource": [{ "key", "count" }], "byLevel": [{ "key", "count" }],
  "byDay": [{ "date", "count" }] }

// FeedbackResponse
{ "id", "rating", "category", "content"?, "buildingId"?, "buildingName"?, "platform",
  "status", "adminNote"?, "userId"?, "userName"?, "userEmail"?, "isGuest",
  "reviewedByName"?, "reviewedAt"?, "createdAt" }
// FeedbackSummaryResponse
{ "total", "averageRating" /* 0 when none, 2 decimals */, "newCount",
  "byRating": [{ "rating": 1..5, "count" }], "byCategory": [{ "key", "count" }] }
```

The API also records its own unexpected 500 errors in `error_log` with `source = "Api"`,
`context = "<METHOD> <route template>"`, message = exception type + message (no secrets,
no request bodies, no tokens). Recording is best-effort and never changes the response.

### 3.4 Events (Employee + Admin)
| Method | Route | notes |
|---|---|---|
| GET | `/events` | `status?, buildingId?, from?, to?` → `CampusEventResponse[]` (by start desc) |
| GET | `/events/{id}` | |
| POST | `/events` | `CampusEventRequest`; area rule. Admin with `publish: true` → `Published`; otherwise `Draft` |
| PUT | `/events/{id}` | area rule; an Employee editing a `Published`/`Rejected` event moves it back to `Draft` |
| POST | `/events/{id}/submit` | area rule; `Draft`/`Rejected` → `PendingReview` (else 409) |
| POST | `/events/{id}/review` | **Admin**; body `{ approve: bool, note?: string }`; `PendingReview` → `Published`/`Rejected` (else 409); reject needs a note |
| DELETE | `/events/{id}` | area rule |

```jsonc
// CampusEventRequest
{ "title": "Ngày hội việc làm", "description": "…"?, "buildingId": "…", "roomId": "…"?,
  "locationNote": "…"?, "startTime": "…", "endTime": "…", "publish": false? }
// CampusEventResponse
{ "id", "title", "description"?, "buildingId", "buildingName"?, "roomId"?, "roomCode"?,
  "locationNote"?, "startTime", "endTime", "status", "isHappeningNow": bool,
  "createdByName"?, "reviewedByName"?, "reviewedAt"?, "reviewNote"?, "createdAt", "updatedAt" }
```

### 3.5 Change requests (review before publishing)
| Method | Route | notes |
|---|---|---|
| GET | `/change-requests` | `status?`; Admin sees all, Employee sees their own → `ChangeRequestResponse[]` newest first |
| GET | `/change-requests/{id}` | Admin or requester |
| POST | `/change-requests/{id}/review` | **Admin**; `{ approve, note? }`; `Pending` only (else 409). Approve applies the payload (Create → new building with `user_id = requester`; Update → building fields). If the building no longer exists → 409 and the request becomes `Rejected` with note "Tòa nhà đã bị xóa". Reject needs a note |
| POST | `/change-requests/{id}/cancel` | requester; `Pending` → `Cancelled` |

```jsonc
// ChangeRequestResponse
{ "id", "entityType": "Building", "entityId"?, "entityName"?, "action": "Create" | "Update",
  "payload": { "name"?, "content"?, "latitude"?, "longitude"?, "campusId"? },
  "previous": { … }?, "status", "requestedById", "requestedByName"?, "reviewedByName"?,
  "reviewedAt"?, "reviewNote"?, "createdAt" }
```

### 3.6 Area assignments (Admin)
| Method | Route | notes |
|---|---|---|
| GET | `/admin/area-assignments` | `userId?` → `AreaAssignmentResponse[]` |
| POST | `/admin/area-assignments` | `{ userId, campusId?, buildingId? }` exactly one target; user must be an active Employee (400 otherwise); duplicate → 409 |
| DELETE | `/admin/area-assignments/{id}` | |

```jsonc
// AreaAssignmentResponse
{ "id", "userId", "userName"?, "userEmail"?, "campusId"?, "campusName"?,
  "buildingId"?, "buildingName"?, "createdAt" }
```

## 4. Clients

### Admin site
* Sign-in accepts Admin **and** Employee. Admin keeps every page. Employee sees: Tòa nhà
  (writes only inside their areas; building edits become change requests), Sự kiện,
  Hỗ trợ, Thống kê, Yêu cầu thay đổi (their own). The periodic role check accepts both roles.
* New pages: Thống kê truy cập, Nhật ký lỗi, Phản hồi, Sự kiện, Xét duyệt (change requests +
  events pending review), Phân quyền khu vực, Lịch sử lộ trình (navigation logs).
* Export: Excel (.xlsx) and PDF (print-ready report → browser "Save as PDF") on statistics,
  error log, feedback and navigation logs; CSV stays where it already exists.

### Unity app
* Guest mode: "Tiếp tục không cần đăng nhập" on the sign-in screen. Guests can search,
  navigate (outdoor + indoor), ask the assistant through `/guest/chat` (no history), see
  events and send feedback. Account-only screens ask the guest to sign in.
* Sends `Search`, `NavigationStart`, `NavigationArrive`, `NavigationCancel` logs; reports
  uncaught exceptions/errors (throttled); feedback form; route history screen; upcoming events.
