-- Run this migration in the Supabase SQL editor before deploying the updated API.
-- Gap features (docs/GAP_FEATURES_CONTRACT.md, section 1):
--   * navigation_log: search/navigation events of the app (access statistics, route history);
--   * error_log: errors reported by the app and the API's own unexpected 500s;
--   * feedback: ratings and comments from users and guests;
--   * campus_event: events in a building, published after an Admin review;
--   * content_change_request: building changes proposed by Employees, applied when an Admin approves;
--   * staff_area_assignment: the campuses/buildings an Employee is responsible for.
-- It is idempotent. Like the other tables: row level security on and no policies, so only the API
-- (service-role key) reads or writes them.
-- The unique index on staff_area_assignment uses NULLS NOT DISTINCT (PostgreSQL 15+).

create table if not exists public.navigation_log (
    id text primary key default (gen_random_uuid())::text,
    user_id text references public."user"(id) on delete set null,
    guest_id text,
    session_id text,
    event_type text not null,
    building_id text references public.building(id) on delete set null,
    room_id text references public.room(id) on delete set null,
    destination_name text not null,
    query text,
    platform text not null default 'Other',
    distance_meters double precision,
    duration_seconds double precision,
    created_at timestamptz not null default now()
);

create table if not exists public.error_log (
    id text primary key default (gen_random_uuid())::text,
    source text not null,
    level text not null,
    message text not null,
    detail text,
    context text,
    user_id text references public."user"(id) on delete set null,
    guest_id text,
    platform text not null default 'Other',
    app_version text,
    resolved boolean not null default false,
    resolved_at timestamptz,
    resolved_by text references public."user"(id) on delete set null,
    admin_note text,
    created_at timestamptz not null default now()
);

create table if not exists public.feedback (
    id text primary key default (gen_random_uuid())::text,
    user_id text references public."user"(id) on delete set null,
    guest_id text,
    rating integer not null,
    category text not null,
    content text,
    building_id text references public.building(id) on delete set null,
    platform text not null default 'Other',
    status text not null default 'New',
    admin_note text,
    reviewed_by text references public."user"(id) on delete set null,
    reviewed_at timestamptz,
    created_at timestamptz not null default now()
);

create table if not exists public.campus_event (
    id text primary key default (gen_random_uuid())::text,
    title text not null,
    description text,
    building_id text not null references public.building(id) on delete cascade,
    room_id text references public.room(id) on delete set null,
    location_note text,
    start_time timestamptz not null,
    end_time timestamptz not null,
    status text not null default 'Draft',
    created_by text references public."user"(id) on delete set null,
    reviewed_by text references public."user"(id) on delete set null,
    reviewed_at timestamptz,
    review_note text,
    created_at timestamptz not null default now(),
    updated_at timestamptz not null default now()
);

create table if not exists public.content_change_request (
    id text primary key default (gen_random_uuid())::text,
    entity_type text not null,
    entity_id text,
    action text not null,
    payload jsonb not null,
    previous jsonb,
    status text not null default 'Pending',
    requested_by text not null references public."user"(id) on delete cascade,
    reviewed_by text references public."user"(id) on delete set null,
    reviewed_at timestamptz,
    review_note text,
    created_at timestamptz not null default now()
);

create table if not exists public.staff_area_assignment (
    id text primary key default (gen_random_uuid())::text,
    user_id text not null references public."user"(id) on delete cascade,
    campus_id text references public.campus(id) on delete cascade,
    building_id text references public.building(id) on delete cascade,
    created_by text references public."user"(id) on delete set null,
    created_at timestamptz not null default now()
);

-- Allowed values. The API normalises unknown platforms to 'Other' before writing.
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'navigation_log_event_type_check') THEN
        ALTER TABLE public.navigation_log ADD CONSTRAINT navigation_log_event_type_check
        CHECK (event_type IN ('Search', 'NavigationStart', 'NavigationArrive', 'NavigationCancel'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'navigation_log_platform_check') THEN
        ALTER TABLE public.navigation_log ADD CONSTRAINT navigation_log_platform_check
        CHECK (platform IN ('Android', 'iOS', 'Editor', 'Web', 'Other'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'navigation_log_measures_check') THEN
        ALTER TABLE public.navigation_log ADD CONSTRAINT navigation_log_measures_check
        CHECK ((distance_meters IS NULL OR distance_meters >= 0) AND (duration_seconds IS NULL OR duration_seconds >= 0));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'error_log_source_check') THEN
        ALTER TABLE public.error_log ADD CONSTRAINT error_log_source_check
        CHECK (source IN ('App', 'Api', 'Assistant', 'Admin'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'error_log_level_check') THEN
        ALTER TABLE public.error_log ADD CONSTRAINT error_log_level_check
        CHECK (level IN ('Warning', 'Error', 'Fatal'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'error_log_platform_check') THEN
        ALTER TABLE public.error_log ADD CONSTRAINT error_log_platform_check
        CHECK (platform IN ('Android', 'iOS', 'Editor', 'Web', 'Other'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'feedback_rating_check') THEN
        ALTER TABLE public.feedback ADD CONSTRAINT feedback_rating_check CHECK (rating BETWEEN 1 AND 5);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'feedback_category_check') THEN
        ALTER TABLE public.feedback ADD CONSTRAINT feedback_category_check
        CHECK (category IN ('Navigation', 'Assistant', 'Content', 'App', 'Other'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'feedback_status_check') THEN
        ALTER TABLE public.feedback ADD CONSTRAINT feedback_status_check
        CHECK (status IN ('New', 'Reviewed', 'Resolved'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'feedback_platform_check') THEN
        ALTER TABLE public.feedback ADD CONSTRAINT feedback_platform_check
        CHECK (platform IN ('Android', 'iOS', 'Editor', 'Web', 'Other'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'campus_event_time_check') THEN
        ALTER TABLE public.campus_event ADD CONSTRAINT campus_event_time_check CHECK (end_time > start_time);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'campus_event_status_check') THEN
        ALTER TABLE public.campus_event ADD CONSTRAINT campus_event_status_check
        CHECK (status IN ('Draft', 'PendingReview', 'Published', 'Rejected'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'content_change_request_entity_type_check') THEN
        ALTER TABLE public.content_change_request ADD CONSTRAINT content_change_request_entity_type_check
        CHECK (entity_type IN ('Building'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'content_change_request_action_check') THEN
        ALTER TABLE public.content_change_request ADD CONSTRAINT content_change_request_action_check
        CHECK (action IN ('Create', 'Update'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'content_change_request_status_check') THEN
        ALTER TABLE public.content_change_request ADD CONSTRAINT content_change_request_status_check
        CHECK (status IN ('Pending', 'Approved', 'Rejected', 'Cancelled'));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'staff_area_assignment_one_target_check') THEN
        ALTER TABLE public.staff_area_assignment ADD CONSTRAINT staff_area_assignment_one_target_check
        CHECK ((campus_id IS NULL) <> (building_id IS NULL));
    END IF;
END $$;

create index if not exists idx_navigation_log_created_at on public.navigation_log(created_at);
create index if not exists idx_navigation_log_user_created_at on public.navigation_log(user_id, created_at);
create index if not exists idx_navigation_log_building_id on public.navigation_log(building_id);
create index if not exists idx_error_log_created_at on public.error_log(created_at);
create index if not exists idx_error_log_resolved on public.error_log(resolved);
create index if not exists idx_feedback_created_at on public.feedback(created_at);
create index if not exists idx_campus_event_status_start_time on public.campus_event(status, start_time);
create index if not exists idx_content_change_request_status_created_at on public.content_change_request(status, created_at);
create unique index if not exists uq_staff_area_assignment_target
    on public.staff_area_assignment(user_id, campus_id, building_id) nulls not distinct;

alter table public.navigation_log enable row level security;
alter table public.error_log enable row level security;
alter table public.feedback enable row level security;
alter table public.campus_event enable row level security;
alter table public.content_change_request enable row level security;
alter table public.staff_area_assignment enable row level security;

COMMENT ON COLUMN public.navigation_log.user_id IS
'Null for guests, and after the user deleted their route history (the row stays for the statistics).';
COMMENT ON COLUMN public.navigation_log.guest_id IS
'X-Guest-Id of a guest (a UUID the app keeps); only groups a guest''s own events.';
COMMENT ON COLUMN public.navigation_log.session_id IS
'Client UUID linking NavigationStart to the NavigationArrive/NavigationCancel of the same trip.';
COMMENT ON COLUMN public.navigation_log.query IS
'What the user typed; only kept for Search events.';
COMMENT ON COLUMN public.error_log.source IS
'App (Unity app), Api (unexpected 500 of the API), Assistant (chatbot service), Admin (admin site).';
COMMENT ON COLUMN public.error_log.context IS
'Screen, scene or endpoint ("<METHOD> <route template>" for the API).';
COMMENT ON COLUMN public.feedback.status IS
'New (chưa xem), Reviewed (đã xem), Resolved (đã xử lý).';
COMMENT ON COLUMN public.campus_event.status IS
'Draft -> PendingReview -> Published or Rejected. Only Published events are shown in the app.';
COMMENT ON COLUMN public.campus_event.room_id IS
'Optional; the API checks that the room belongs to building_id.';
COMMENT ON COLUMN public.content_change_request.payload IS
'Proposed building values {name, content, latitude, longitude, campusId}; an omitted key means unchanged, campusId "" detaches.';
COMMENT ON COLUMN public.content_change_request.previous IS
'Snapshot of the building when an Update request was made.';
COMMENT ON COLUMN public.staff_area_assignment.user_id IS
'An Employee (checked by the API). Exactly one of campus_id / building_id is set.';
