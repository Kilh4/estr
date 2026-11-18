-- Workflow (slice 13, docs/business-rules/workflow.md). Each row is a finding: (subject, problem).

-- BR-WF06: an open request has exactly one step to decide now.
SELECT 'request ' || r.id, 'pending with ' || count(s.step_no) FILTER (WHERE s.status = 'pending') || ' pending steps'
FROM approval_requests r JOIN approval_request_steps s ON s.tenant_id = r.tenant_id AND s.request_id = r.id
WHERE r.status = 'pending'
GROUP BY r.id
HAVING count(s.step_no) FILTER (WHERE s.status = 'pending') <> 1

UNION ALL
-- BR-WF06: an approved request was approved at every step that applied.
SELECT 'request ' || r.id, 'approved with a step ' || s.status
FROM approval_requests r JOIN approval_request_steps s ON s.tenant_id = r.tenant_id AND s.request_id = r.id
WHERE r.status = 'approved' AND s.status NOT IN ('approved', 'skipped')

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
WHERE NOT EXISTS (SELECT 1 FROM approval_route_versions v WHERE v.tenant_id = r.tenant_id AND v.route_id = r.id);
