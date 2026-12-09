-- A list or item name is limited to 100 characters as the reader sees them (graphemes), with a separate storage limit
-- (owner, D105, 2026-12-09). ChoiceRules.Name counts the graphemes; a voweled Arabic name of 100 letters holds up to twice
-- as many code points, which the old CHECK (char_length <= 100) refused. The tables now hold the storage limit only:
-- 400, the same as ChoiceRules.MaxStoredNameUnits (UTF-16 units, never fewer than code points). Loosening a CHECK cannot
-- make an existing row invalid.

ALTER TABLE choice_lists DROP CONSTRAINT choice_lists_name_check;
ALTER TABLE choice_lists ADD CONSTRAINT choice_lists_name_check CHECK (char_length(name) BETWEEN 1 AND 400);

ALTER TABLE choice_items DROP CONSTRAINT choice_items_name_check;
ALTER TABLE choice_items ADD CONSTRAINT choice_items_name_check CHECK (char_length(name) BETWEEN 1 AND 400);
