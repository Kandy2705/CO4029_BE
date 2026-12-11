-- Profile pictures for the mobile app (PUT/DELETE /api/v1/users/avatar).
-- The column holds the object path inside the "avatars" bucket; the API returns a signed link (valid one day),
-- so the bucket stays private and no storage policy is needed: only the API's service-role client reads or writes it.

ALTER TABLE public."user" ADD COLUMN IF NOT EXISTS avatar_path text;

INSERT INTO storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
VALUES ('avatars', 'avatars', false, 2097152, ARRAY['image/jpeg', 'image/png'])
ON CONFLICT (id) DO NOTHING;
