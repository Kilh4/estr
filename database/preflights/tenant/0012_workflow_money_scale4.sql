-- after: 0010
-- Rows 0012 cannot widen: numeric(18,2) holds up to 16 integer digits, numeric(19,4) up to 15, so an amount of 10^15 or more
-- fails the column change with 22003 (numeric field overflow) and the whole schema is rolled back. Read-only; valid on any
-- schema from 0010 on (the last migration that added an amount column before 0012). Each row: (table, column, row, value).
SELECT 'approval_route_steps', 'min_amount', route_id || ' version ' || version || ' step ' || step_no, min_amount::text
FROM approval_route_steps WHERE min_amount <> 'NaN' AND abs(min_amount) >= 1e15
UNION ALL
SELECT 'approval_route_steps', 'max_amount', route_id || ' version ' || version || ' step ' || step_no, max_amount::text
FROM approval_route_steps WHERE max_amount <> 'NaN' AND abs(max_amount) >= 1e15
UNION ALL
SELECT 'approval_requests', 'amount', id::text, amount::text
FROM approval_requests WHERE amount <> 'NaN' AND abs(amount) >= 1e15
UNION ALL
SELECT 'approval_requests', 'approved_amount', id::text, approved_amount::text
FROM approval_requests WHERE approved_amount <> 'NaN' AND abs(approved_amount) >= 1e15
UNION ALL
SELECT 'approval_request_steps', 'min_amount', request_id || ' step ' || step_no, min_amount::text
FROM approval_request_steps WHERE min_amount <> 'NaN' AND abs(min_amount) >= 1e15
UNION ALL
SELECT 'approval_request_steps', 'max_amount', request_id || ' step ' || step_no, max_amount::text
FROM approval_request_steps WHERE max_amount <> 'NaN' AND abs(max_amount) >= 1e15
UNION ALL
SELECT 'approval_request_steps', 'approved_amount', request_id || ' step ' || step_no, approved_amount::text
FROM approval_request_steps WHERE approved_amount <> 'NaN' AND abs(approved_amount) >= 1e15
UNION ALL
SELECT 'general_requests', 'amount', id::text, amount::text
FROM general_requests WHERE amount <> 'NaN' AND abs(amount) >= 1e15
