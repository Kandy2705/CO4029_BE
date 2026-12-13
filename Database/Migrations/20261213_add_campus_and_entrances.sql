-- Multi-campus support: campuses with their own ENU origin, buildings linked to a campus,
-- and several destination points (entrances/gates) per building.
-- Run this migration in the Supabase SQL editor before deploying the updated API. It is idempotent.
-- Like building/floor/room: row level security on and no policies, so only the API (service-role key) reads or writes them.

create table if not exists public.campus (
    id text primary key default (gen_random_uuid())::text,
    name text not null unique,
    address text,
    origin_latitude double precision not null,
    origin_longitude double precision not null,
    origin_altitude double precision not null default 0,
    radius_meters double precision not null default 1000,
    created_at timestamptz not null default now()
);

comment on column public.campus.origin_latitude is 'WGS 84 latitude of the ENU origin used by the mobile app for ECEF->ENU conversion.';
comment on column public.campus.origin_longitude is 'WGS 84 longitude of the ENU origin used by the mobile app for ECEF->ENU conversion.';
comment on column public.campus.origin_altitude is 'Ellipsoidal altitude (metres) of the ENU origin.';

alter table public.building add column if not exists campus_id text references public.campus(id) on delete set null;

create index if not exists idx_building_campus_id on public.building(campus_id);

create table if not exists public.building_entrance (
    id text primary key default (gen_random_uuid())::text,
    building_id text not null references public.building(id) on delete cascade,
    name text,
    latitude double precision not null,
    longitude double precision not null,
    is_primary boolean not null default false,
    sort_order integer not null default 0
);

create index if not exists idx_building_entrance_building_id on public.building_entrance(building_id);

alter table public.campus enable row level security;
alter table public.building_entrance enable row level security;

-- Seed: the current (implicit) campus, every existing building attached to it,
-- and each building's lat/lon turned into its primary entrance.
insert into public.campus (id, name, address, origin_latitude, origin_longitude, origin_altitude, radius_meters)
values ('campus-ly-thuong-kiet', 'Cơ sở Lý Thường Kiệt', null, 10.7734854, 106.6590233, 0, 1000)
on conflict do nothing;

update public.building
set campus_id = 'campus-ly-thuong-kiet'
where campus_id is null
  and exists (select 1 from public.campus where id = 'campus-ly-thuong-kiet');

insert into public.building_entrance (building_id, name, latitude, longitude, is_primary, sort_order)
select b.id, 'Cổng chính', b.latitude, b.longitude, true, 0
from public.building b
where b.latitude is not null
  and b.longitude is not null
  and not exists (select 1 from public.building_entrance e where e.building_id = b.id);
