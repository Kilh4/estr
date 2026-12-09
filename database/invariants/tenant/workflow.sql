-- Workflow (slice 13, docs/business-rules/workflow.md). Each row is a finding: (subject, problem).

-- BR-WF06: an open request has exactly one step to decide now.
SELECT 'request ' || r.id, 'pending with ' || count(*) FILTER (WHERE s.status = 'pending') || ' pending steps'
FROM approval_requests r JOIN approval_request_steps s ON s.tenant_id = r.tenant_id AND s.request_id = r.id
WHERE r.status IN ('pending', 'returned')
GROUP BY r.id
HAVING count(*) FILTER (WHERE s.status = 'pending') <> 1

UNION ALL
-- BR-WF06: an approved request was approved at every step that applied.
SELECT 'request ' || r.id, 'approved with a step ' || s.status
FROM approval_requests r JOIN approval_request_steps s ON s.tenant_id = r.tenant_id AND s.request_id = r.id
WHERE r.status IN ('approved', 'partially_approved') AND s.status NOT IN ('approved', 'skipped')

UNION ALL
-- BR-WF04 (constitution 6): nobody approved their own request.
SELECT 'request ' || r.id || ' step ' || s.step_no, 'approved by the requester'
FROM approval_requests r JOIN approval_request_steps s ON s.tenant_id = r.tenant_id AND s.request_id = r.id
WHERE s.status = 'approved' AND s.acted_by = r.requested_by

UNION ALL
-- BR-WF05: nobody approved two steps of one request.
SELECT 'request ' || s.request_id, 'user ' || s.acted_by || ' approved ' || count(*) || ' steps'
FROM approval_request_steps s
WHERE s.status = 'approved'
GROUP BY s.request_id, s.acted_by
HAVING count(*) > 1

UNION ALL
-- BR-WF01: every route has a first version.
SELECT 'route ' || r.id, 'has no version'
FROM approval_routes r
WHERE NOT EXISTS (SELECT 1 FROM approval_route_versions v WHERE v.tenant_id = r.tenant_id AND v.route_id = r.id)

UNION ALL
-- BR-WF12: an open exception about a request points at a request that is still waiting (the engine closes it otherwise).
SELECT 'exception ' || e.id, 'open for request ' || e.subject_id || ' which is ' || coalesce(q.status, 'missing')
FROM exception_items e
LEFT JOIN approval_requests q ON q.tenant_id = e.tenant_id AND q.id = e.subject_id
WHERE e.status = 'open' AND e.subject_type = 'approval_request' AND (q.id IS NULL OR q.status NOT IN ('pending', 'returned'))


UNION ALL
-- BR-WF16: what was finally approved is what the last approving step approved, and no step approved more than the one before.
SELECT 'request ' || r.id, 'approved ' || r.approved_amount || ' but its last step approved ' || last.approved_amount
FROM approval_requests r
JOIN LATERAL (SELECT s.approved_amount FROM approval_request_steps s WHERE s.tenant_id = r.tenant_id AND s.request_id = r.id AND s.status = 'approved'
              ORDER BY s.step_no DESC LIMIT 1 -- estr-allow:order-unique step_no is unique within one request (primary key)
              ) last ON true
WHERE r.status IN ('approved', 'partially_approved') AND last.approved_amount <> r.approved_amount

UNION ALL
SELECT 'request ' || a.request_id || ' step ' || b.step_no, 'approved more than an earlier step'
FROM approval_request_steps a
JOIN approval_request_steps b ON b.tenant_id = a.tenant_id AND b.request_id = a.request_id AND b.step_no > a.step_no
WHERE a.status = 'approved' AND b.status = 'approved' AND b.approved_amount > a.approved_amount

UNION ALL
-- BR-MNY01 (docs/business-rules/money.md): one currency per request; its steps carry the currency of the request.
SELECT 'request ' || r.id || ' step ' || s.step_no, 'step in ' || s.currency || ' but the request is in ' || r.currency
FROM approval_requests r JOIN approval_request_steps s ON s.tenant_id = r.tenant_id AND s.request_id = r.id
WHERE s.currency <> r.currency
