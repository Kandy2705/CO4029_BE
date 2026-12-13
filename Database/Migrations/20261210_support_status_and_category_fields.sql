-- Run this migration in the Supabase SQL editor before deploying the updated API.
-- Adds what the support-center design needs (report section 4.2.1.g):
--   * question: processing status and an internal note for the support staff;
--   * category: description, display order and an active flag.
-- Existing rows keep working: every new NOT NULL column has a default.

ALTER TABLE public.question
ADD COLUMN IF NOT EXISTS status text NOT NULL DEFAULT 'Pending',
ADD COLUMN IF NOT EXISTS note text;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'question_status_check'
    ) THEN
        ALTER TABLE public.question
        ADD CONSTRAINT question_status_check
        CHECK (status IN ('Pending', 'InProgress', 'Resolved'));
    END IF;
END $$;

COMMENT ON COLUMN public.question.status IS
'Processing status set by support staff: Pending (chưa xử lý), InProgress (đang xử lý), Resolved (đã xử lý).';
COMMENT ON COLUMN public.question.note IS
'Internal note written by support staff; not shown to the person who asked.';

ALTER TABLE public.category
ADD COLUMN IF NOT EXISTS description text,
ADD COLUMN IF NOT EXISTS display_order integer NOT NULL DEFAULT 0,
ADD COLUMN IF NOT EXISTS is_active boolean NOT NULL DEFAULT true;

COMMENT ON COLUMN public.category.display_order IS
'Smaller numbers are listed first; ties are ordered by name.';
COMMENT ON COLUMN public.category.is_active IS
'Inactive categories stay attached to old questions but cannot be chosen for new ones.';
