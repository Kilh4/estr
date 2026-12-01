-- after: 0012
-- Rows 0013 would refuse. Read-only; valid on any schema from 0012 on (which added the currency columns). Each row:
-- (table, column, row, value). The conditions mirror 0013 exactly: money_amount (no NaN or infinity; at most 4 decimals and 15
-- integer digits already hold in numeric(19,4)), amount_at_currency_scale (SAR at 2 decimals, any other currency unknown),
-- and a request step in its request's currency.
WITH amounts (tbl, col, row_ref, amount, currency) AS (
    SELECT 'approval_route_steps', 'min_amount', route_id || ' version ' || version || ' step ' || step_no, min_amount, currency FROM approval_route_steps
    UNION ALL SELECT 'approval_route_steps', 'max_amount', route_id || ' version ' || version || ' step ' || step_no, max_amount, currency FROM approval_route_steps
    UNION ALL SELECT 'approval_requests', 'amount', id::text, amount, currency FROM approval_requests
    UNION ALL SELECT 'approval_requests', 'approved_amount', id::text, approved_amount, currency FROM approval_requests
    UNION ALL SELECT 'approval_request_steps', 'min_amount', request_id || ' step ' || step_no, min_amount, currency FROM approval_request_steps
    UNION ALL SELECT 'approval_request_steps', 'max_amount', request_id || ' step ' || step_no, max_amount, currency FROM approval_request_steps
    UNION ALL SELECT 'approval_request_steps', 'approved_amount', request_id || ' step ' || step_no, approved_amount, currency FROM approval_request_steps
    UNION ALL SELECT 'general_requests', 'amount', id::text, amount, currency FROM general_requests
)
SELECT tbl, col, row_ref, amount::text || ' ' || currency
FROM amounts
WHERE amount IS NOT NULL AND (amount = 'NaN' OR currency <> 'SAR' OR amount <> round(amount, 2))
UNION ALL
SELECT 'approval_request_steps', 'currency', s.request_id || ' step ' || s.step_no, s.currency || ' (request ' || q.currency || ')'
FROM approval_request_steps s JOIN approval_requests q ON q.tenant_id = s.tenant_id AND q.id = s.request_id
WHERE s.currency <> q.currency
