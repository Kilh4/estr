# تقرير AUDIT-B

خط الأساس `aaa7a1abd93e972595ff3b02c03923a828296f19`، وفرع العمل `ext/codex-gpt-6.2-sol/audit-b`. التزام نتائج التدقيق والاختبار هو `af1131e`.

- `docs/rebuild/audit/audit.md` يحصر كاتبي السجل والرأس ونتائج الفحوص والتثبيت، مع 36 موضع استدعاء مباشر للتدقيق.
- `docs/rebuild/audit/organization.md` يتتبع إنشاء الكيان والوحدة والنقل والإغلاق والربط، ويطابق قفل الشجرة وثابت المسارات.
- `docs/rebuild/audit/lists.md` يتتبع تعريف القوائم وإضافة عناصرها وتعديلها واستخدام عقد القراءة. النتيجة LST-1 هي النتيجة الوحيدة من فئة «مثبت».
- `tests/Estr.UnitTests/AuditListsFindings.cs` اختبار وحدة جديد يثبت أن فحص تفرد الاسم يغفل التداخل في آخر يوم يدعمه `DateOnly`. تحقق الاختبار أولًا من سريان العنصر الموجود في ذلك اليوم، ثم فشل عند توقع `lists.name_taken`.

تعذر البناء المباشر عند إنشاء مخرجات `obj` و`bin` بخطأ صلاحيات `MSB3191`. البناءان عبر الوسيط أخذا القفل وأتما بناء الحل. بعد إضافة الاختبار سجل البناء `Build succeeded.` ثم `0 Warning(s)` و`0 Error(s)` خلال `00:00:03.23`. تشغيل الاختبار المصفّى عبر الوسيط بلغ التأكيد المطلوب وأخرج `Assert.Throws() Failure: No exception was thrown`. النتيجة `total: 1, failed: 1, succeeded: 0, skipped: 0`. منصة الاختبار أرجعت 2، وطلب الوسيط أرجع 1. هذا فشل متوقع على تنفيذ الخط الأساسي.

فُحص وجود 485 إحالة في 50 ملفًا متتبعًا من خط الأساس، واتساق أعمدة الجداول، وتغطية معرّفات القواعد وبنود قائمة العيوب. هذه فحوص جرد؛ نتائج التشغيل محصورة في البناء واختبار الوحدة المذكور. حاولت استخدام توجيه Ruflo بموجب تعليمات المستودع، وأرجعت الأداة `MCP tool call requires approval, but approval policy is never`.

## سجل الأوامر ومخرجاتها الأخيرة

أسطر المصدر الواردة في المخرجات مقتطفات من آخر أسطر كل عملية. كل طلب عبر الوسيط أرسل أمرًا واحدًا. تحفظ عملية الالتزام التالية هذا التقرير بعد الالتزام المسجل أدناه.

1. رمز الخروج 0

   ````text
   Get-Content -LiteralPath AGENTS.md -Encoding utf8
   Before adding a module, document type, field, rule, report or integration read `docs/engineering/evolvability.md`: use the extension point, do not edit core. Every merge must keep `docs/engineering/fitness-functions.md` green. New terms go into `docs/glossary.md` first. Open ADRs in `docs/adr/` block the work they touch.
   ````

2. رمز الخروج 0

   ````text
   Get-Content -LiteralPath docs/constitution.md -Encoding utf8
   ## الحوكمة
   يعدَّل هذا الدستور بقرار مالك المنتج، في ADR، مع رفع رقم الإصدار. كل خطة تذكر نتيجة فحص الدستور، وأي استثناء يُكتب بسببه.
   ````

3. رمز الخروج 0

   ````text
   Get-Content -LiteralPath .work/audit-b/SPEC.md -Encoding utf8
   ## 10. REPORT ends with four Arabic points
   ١. ما تغيّر وأين. ٢. أي قاعدة صارت مضمونة، وبأي اختبار. ٣. أي سيناريو اختُبر فعلًا، بالأمر والنتيجة. ٤. ما بقي غير متحقق منه، ولماذا.
   ````

4. رمز الخروج 0

   ````text
   Get-Content -LiteralPath docs/rebuild/STATE.md -Encoding utf8
   | الدورة | المخطط | المقبول | ملاحظة |
   | --- | --- | --- | --- |
   | 1 | — | — | لم تُقدَّر الشرائح بالنقاط بعد؛ لا موعد قبل ثلاث دورات مقيسة (خطة التسليم §5) |
   ````

5. رمز الخروج 0

   ````text
   git status --short --branch
   ## ext/codex-gpt-6.2-sol/audit-b
   ````

6. رمز الخروج 0

   ````text
   git rev-parse HEAD aaa7a1a
   aaa7a1abd93e972595ff3b02c03923a828296f19
   aaa7a1abd93e972595ff3b02c03923a828296f19
   ````

7. رمز الخروج 0

   ````text
   rg --files src/Platform/Audit src/Platform/Organization src/Platform/Lists database/invariants/tenant .work/audit-b docs/rebuild/audit docs/business-rules
   src/Platform/Organization\Estr.Platform.Organization\Application\Ports.cs
   src/Platform/Organization\Estr.Platform.Organization\Api\OrganizationResponses.cs
   src/Platform/Organization\Estr.Platform.Organization\Api\OrganizationEndpoints.cs
   ````

8. رمز الخروج 0

   ````text
   rg -in 'Audit|Organization|Lists|audit_log|org_unit|list_item' docs/engineering/defect-checklist-estr.md
   443:| D177 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES backup-location audit | Check independence from the primary failure domain. |
   465:| D248 | ينطبق مستقبلًا | Tenant module registry P1-31 (docs/rebuild/MASTER-PLAN-2026-11-25.md:352) | YES tenant rollout invariant | Keep organization members on a compatible workflow. |
   510:| D234 | لا ينطبق | No anonymous conversion funnel (docs/rebuild/MASTER-PLAN-2026-11-25.md:409) | NO | Scope is authenticated organizational transactions. |
   ````

9. رمز الخروج 0

   ````text
   rg -n '^#|^\|.*\|' docs/rebuild/audit/access.md docs/rebuild/audit/workflow.md docs/rebuild/audit/identity.md | Select-Object -First 32
   docs/rebuild/audit/identity.md:7:| الطريق | الدالة | ما يحرسه |
   docs/rebuild/audit/identity.md:8:| --- | --- | --- |
   docs/rebuild/audit/identity.md:9:| الدخول | `LoginHandler.HandleAsync` | قفل صف التقييد للاسم أولًا (المحاولات على اسم واحد متسلسلة)، وكلفة تجزئة واحدة للاسم المجهول (`DummyHash`)، والمعطّل يُعدّ فشلًا، والفشل يُحفظ قبل الرد |
   ````

10. رمز الخروج 0

   ````text
   rg -n --no-heading . docs/business-rules/audit.md docs/business-rules/organization.md docs/business-rules/lists.md
   docs/business-rules/audit.md:25:- الفحص من آخر نقطة سليمة بدل السلسلة كاملة حين يكبر السجل (TD-034).
   docs/business-rules/audit.md:26:- العمل بالنيابة نفسه (TD-031). السجل جاهز له: `on_behalf_of` داخل التجزئة منذ المرحلة 0.
   docs/business-rules/audit.md:27:- نسخ السجل كاملًا والاستعادة الشهرية على بيئة معزولة (المرحلة 8).
   ````

11. رمز الخروج 0

   ````text
   rg -n -i 'create table|create( or replace)? (function|trigger|procedure)|references' database/migrations/tenant -g '*.sql' | Select-String -Pattern 'audit|org_unit|legal_entit|list_definition|list_item|org_functions|org_unit_types'
   database/migrations/tenant\0008_workflow.sql:22:    scope_unit_id  uuid NOT NULL REFERENCES org_units (id),
   database/migrations/tenant\0008_workflow.sql:67:    unit_id        uuid NOT NULL REFERENCES org_units (id),
   database/migrations/tenant\0008_workflow.sql:109:    unit_id     uuid NOT NULL REFERENCES org_units (id),
   ````

12. رمز الخروج 1

   ````text
   dotnet build Estr.sln -warnaserror --no-restore
       160 Error(s)

   Time Elapsed 00:00:01.66
   ````

13. رمز الخروج 0

   ````text
   Get-Content -LiteralPath .work/audit-b/run/request.ps1 -Encoding utf8
   Start-Sleep -Milliseconds 300
   Get-Content -LiteralPath (Join-Path $run "$id.out") -Encoding UTF8
   exit [int](Get-Content -LiteralPath $rc -TotalCount 1)
   ````

14. رمز الخروج 0

   ````text
   rg -n '^\| BR-' docs/business-rules/audit.md docs/business-rules/lists.md
   docs/business-rules/lists.md:22:| BR-LST08 | المنشأة تنشئ قوائمها الخاصة (مستوى «قائمة المنشأة») لما يخصها، وتُستعمل مع الحقول المرنة لاحقًا | `CreateListAsync` | `A_tenant_makes_its_own_lists…` | منفّذ (الربط بالحقول المرنة مع محرك الشاشات) |
   docs/business-rules/lists.md:23:| BR-LST09 | قراءة القوائم لكل مستخدم داخل (كل نموذج يختار منها)؛ الإضافة والتعديل لمن يملك «إدارة عناصر القوائم» على المنشأة، وإنشاء القوائم لمن يملك «إنشاء قوائم المنشأة». كل تغيير بسطر تدقيق وحدث في الصادر ومفتاح منع تكرار | `ListEndpoints`، `ListCommands` | `Everyone_reads_lists…` | منفّذ |
   docs/business-rules/lists.md:24:| BR-LST10 | **عقد الوحدات الأخرى (`IChoiceLists`):** `ResolveAsync` للقيمة التي تُختار الآن (موجودة وسارية في تاريخ المستند، وإلا رسالة تسمّي القائمة)، و`DescribeAsync` لعرض قيمة محفوظة أيًا كان تاريخها | `ChoiceListsService` | `What_a_user_adds…`، `An_ended_item_stays_readable…` | منفّذ |
   ````

15. رمز الخروج 0

   ````text
   rg -n -i -U '(?:insert\s+into|update|delete\s+from|truncate(?:\s+table)?)\s+(?:(?:\{[^}\n]+\}|\w+)\.)?(?:audit_\w+|org_\w+|legal_entities|choice_\w+)\b' src database/migrations/tenant --glob '!**/obj/**'
   src\BuildingBlocks\Estr.Persistence\SchemaMigrator.cs:202:        await using (var head = new NpgsqlCommand($"INSERT INTO {quoted}.audit_chain_head (tenant_id, last_seq, last_hash) VALUES (@id, 0, @g)", connection, tx))
   src\BuildingBlocks\Estr.Persistence\NpgsqlUnitOfWork.cs:188:            INSERT INTO audit_log (tenant_id, seq, occurred_at, actor, on_behalf_of, correlation_id, action, entity, entity_id, data, prev_hash, hash, hash_version, session_id)
   src\BuildingBlocks\Estr.Persistence\NpgsqlUnitOfWork.cs:209:        await using (var move = Command("UPDATE audit_chain_head SET last_seq = @seq, last_hash = @hash WHERE tenant_id = @t"))
   ````

16. رمز الخروج 0

   ````text
   rg --files src | rg 'Audit(Log|Chain|Anchor)|Migrator|Outbox|IdempotentCommand|UnitOfWork'
   src\BuildingBlocks\Estr.Persistence\AuditChain.cs
   src\BuildingBlocks\Estr.Persistence\AuditAnchors.cs
   src\BuildingBlocks\Estr.Application\IdempotentCommand.cs
   ````

17. رمز الخروج 0

   ````text
   rg -n 'AuditIntegrityWorker|AddAudit|MapAudit|MapOrganization|MapLists' src/Hosts
   src/Hosts\Estr.Api\Program.cs:76:app.MapOrganization();
   src/Hosts\Estr.Api\Program.cs:78:app.MapAudit();
   src/Hosts\Estr.Api\Program.cs:79:app.MapLists();
   ````

18. رمز الخروج 0

   ````text
   rg -n --no-heading . src/Platform/Lists -g '*.cs'
   src/Platform/Lists\Estr.Platform.Lists\Application\Ports.cs:32:    /// <summary>Writes name, description, sort order and end date; the rest of an item never changes (choice_item_guard).</summary>
   src/Platform/Lists\Estr.Platform.Lists\Application\Ports.cs:33:    Task UpdateItemAsync(IUnitOfWork unit, ChoiceItem item, DateTime at, string by, CancellationToken cancellationToken);
   src/Platform/Lists\Estr.Platform.Lists\Application\Ports.cs:34:}
   ````

19. رمز الخروج 0

   ````text
   rg -n --no-heading . database/migrations/tenant/0007_lists.sql database/invariants/tenant/lists.sql
   database/invariants/tenant/lists.sql:26:WHERE lower(regexp_replace(btrim(replace(a.name, 'ـ', '')), '\s+', ' ', 'g')) = lower(regexp_replace(btrim(replace(b.name, 'ـ', '')), '\s+', ' ', 'g'))
   database/invariants/tenant/lists.sql:27:  AND a.valid_from < coalesce(b.valid_to, DATE '9999-12-31')
   database/invariants/tenant/lists.sql:28:  AND b.valid_from < coalesce(a.valid_to, DATE '9999-12-31');
   ````

20. رمز الخروج 0

   ````text
   rg -n 'IChoiceLists|ChoiceRef|ResolveAsync\(.+Choice|org_functions|integrity_runs' src database/migrations/tenant
   src\Platform\Organization\Estr.Platform.Organization\Infrastructure\NpgsqlOrganizationStore.cs:88:        await using var cmd = s.Command("SELECT code, name, is_system FROM org_functions WHERE tenant_id = @t AND code = @c");
   src\Platform\Organization\Estr.Platform.Organization\Infrastructure\NpgsqlOrganizationStore.cs:98:        await using var cmd = s.Command("SELECT code, name, is_system FROM org_functions WHERE tenant_id = @t ORDER BY sort_order, code");
   src\Platform\Organization\Estr.Platform.Organization\Infrastructure\NpgsqlOrganizationStore.cs:226:            LEFT JOIN org_functions f ON f.tenant_id = u.tenant_id AND f.code = u.function_code
   ````

21. جلسة 61075 قيد التنفيذ، تتبعها نتيجة الاستعلام عنها أدناه

   ````text
   powershell -NoProfile -ExecutionPolicy Bypass -File .work/audit-b/run/request.ps1 "dotnet build Estr.sln -warnaserror --no-restore"
   (لا مخرجات)
   ````

22. رمز الخروج 0

   ````text
   rg -n '^\s*(public|private)|Lock|Demand|AuditAsync|Emit|Valid|Ensure|Count' src/Platform/Lists/Estr.Platform.Lists/Application/Commands.cs src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs
   src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs:300:    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
   src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs:302:    private static string Collapse(string? value)
   src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs:328:    private static partial Regex CodePattern();
   ````

23. رمز الخروج 0

   ````text
   rg -n '^\s*(public|private)|Map(Get|Post|Patch|Put)|body\.|onDate|COUNT|count|FOR UPDATE|pg_advisory' src/Platform/Lists/Estr.Platform.Lists/Api/ListEndpoints.cs src/Platform/Lists/Estr.Platform.Lists/Application/Queries.cs src/Platform/Lists/Estr.Platform.Lists/Infrastructure/NpgsqlListStore.cs
   src/Platform/Lists/Estr.Platform.Lists/Application/Queries.cs:56:        var item = ChoiceRules.InForce(list, await store.FindItemAsync(unit, listCode, itemCode, cancellationToken), itemCode, onDate);
   src/Platform/Lists/Estr.Platform.Lists/Application/Queries.cs:60:    public async Task<ChoiceRef?> DescribeAsync(IUnitOfWork unit, string listCode, string itemCode, CancellationToken cancellationToken) =>
   src/Platform/Lists/Estr.Platform.Lists/Application/Queries.cs:63:    private static ChoiceRef Ref(ChoiceItem i) => new(i.ListCode, i.Code, i.Name, i.Behavior, i.IsProduct);
   ````

24. رمز الخروج 0

   ````text
   rg -n 'choice_lists|choice_items|audit_log|audit_chain_head|org_unit_paths|org_unit_moves|integrity_runs' src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs database -g '*.sql'
   database\current\tenant\policies\integrity_runs.tenant_isolation.sql:1:CREATE POLICY tenant_isolation ON tenant.integrity_runs AS PERMISSIVE FOR ALL TO public USING ((tenant_id = (NULLIF(current_setting('app.tenant_id'::text, true), ''::text))::uuid)) WITH CHECK ((tenant_id = (NULLIF(current_setting('app.tenant_id'::text, true), ''::text))::uuid));
   database\current\tenant\policies\org_unit_moves.tenant_isolation.sql:1:CREATE POLICY tenant_isolation ON tenant.org_unit_moves AS PERMISSIVE FOR ALL TO public USING ((tenant_id = (NULLIF(current_setting('app.tenant_id'::text, true), ''::text))::uuid)) WITH CHECK ((tenant_id = (NULLIF(current_setting('app.tenant_id'::text, true), ''::text))::uuid));
   database\current\tenant\policies\org_unit_paths.tenant_isolation.sql:1:CREATE POLICY tenant_isolation ON tenant.org_unit_paths AS PERMISSIVE FOR ALL TO public USING ((tenant_id = (NULLIF(current_setting('app.tenant_id'::text, true), ''::text))::uuid)) WITH CHECK ((tenant_id = (NULLIF(current_setting('app.tenant_id'::text, true), ''::text))::uuid));
   ````

25. رمز الخروج 0

   ````text
   rg -n '^\s*(public|private)|Map(Get|Post|Patch|Put)|LockTree|Demand|AuditAsync|Enqueue|Ensure|State|IsDescendant' src/Platform/Organization -g '*.cs' -g '!**/obj/**' | ForEach-Object { $_ -replace '^src/Platform/Organization\\Estr.Platform.Organization(?:.Contracts)?\\','' }
   Api\OrganizationEndpoints.cs:69:        structure.MapPost("/units/{id:guid}/move", async (HttpContext http, Guid id, MoveOrgUnit body, OrganizationCommands commands, CancellationToken cancellationToken) =>
   Api\OrganizationEndpoints.cs:81:        structure.MapPost("/units/{id:guid}/close", async (HttpContext http, Guid id, OrganizationCommands commands, CancellationToken cancellationToken) =>
   Api\OrganizationEndpoints.cs:93:        structure.MapPut("/units/{id:guid}/legal-entity", async (HttpContext http, Guid id, SetUnitLegalEntity body, OrganizationCommands commands, CancellationToken cancellationToken) =>
   ````

26. رمز الخروج 0

   ````text
   rg -n '^|.' database/invariants/tenant/organization.sql database/migrations/tenant/0003_organization.sql database/grants/tenant.sql | Select-String 'organization|tenant.sql:(3|6|1[2-9]|25|2[7-9]):'
   database/invariants/tenant/organization.sql:26:SELECT 'org_units ' || c.code, 'active under closed ' || p.code
   database/invariants/tenant/organization.sql:27:FROM org_units c JOIN org_units p ON p.id = c.parent_id
   database/invariants/tenant/organization.sql:28:WHERE c.status = 'active' AND p.status = 'closed';
   ````

27. رمز الخروج 0

   ````text
   rg -n 'LockTreeAsync|InsertUnitAsync|MoveUnitAsync|CloseUnitAsync|SetLegalEntityAsync|InsertLegalEntityAsync|LegalEntityRules.Create|OrgRules.Function|organization.structure.manage|organization.legal_entity.manage' src -g '*.cs' -g '!**/obj/**'
   src\Platform\Organization\Estr.Platform.Organization\Api\OrganizationEndpoints.cs:71:                ? http.Answer(await commands.MoveUnitAsync(http.CommandContext(), id, body, key, cancellationToken))
   src\Platform\Organization\Estr.Platform.Organization\Api\OrganizationEndpoints.cs:83:                ? http.Answer(await commands.CloseUnitAsync(http.CommandContext(), id, key, cancellationToken))
   src\Platform\Organization\Estr.Platform.Organization\Api\OrganizationEndpoints.cs:95:                ? http.Answer(await commands.SetLegalEntityAsync(http.CommandContext(), id, body, key, cancellationToken))
   ````

28. رمز الخروج 0

   ````text
   rg -n '^(\s*(public|private|internal)|.*(RepeatableRead|ReadOnly|VerifyAsync|AnchoredSeq|Map(Get|Post)|DemandCompany|AuditAsync|InsertRunAsync|TimeSpan|PeriodicTimer|MissingGrace))' src/Platform/Audit -g '*.cs' -g '!**/obj/**' | ForEach-Object { $_ -replace '^src/Platform/Audit[/\\]Estr.Platform.Audit(?:.Contracts)?[/\\]','' }
   Application\Integrity.cs:9:    IReadOnlyList<FindingView> Findings);
   Application\Integrity.cs:15:public interface IAuditIntegrityChecks
   Application\Integrity.cs:21:    Task<IReadOnlyList<IntegrityRun>> RunsAsync(ICommandContext context, int limit, CancellationToken cancellationToken);
   ````

29. رمز الخروج 0

   ````text
   rg -n -i 'pg_advisory|for update|isolationlevel|FOR SHARE|Verify[A-Za-z]+Async|AuditAnchors|AuditChainVerifier|ConfigureTenant|ApplyTenantAsync' src/BuildingBlocks/Estr.Persistence src/Hosts/Estr.Migrator -g '*.cs' -g '!**/obj/**'
   src/BuildingBlocks/Estr.Persistence\SchemaMigrator.cs:367:    private async Task<IReadOnlyList<VerifyFinding>> VerifyRlsAsync(string schema, CancellationToken cancellationToken)
   src/BuildingBlocks/Estr.Persistence\SchemaMigrator.cs:410:    private async Task<IReadOnlyList<VerifyFinding>> VerifyScopeAsync(string scope, string schema, CancellationToken cancellationToken)
   src/BuildingBlocks/Estr.Persistence\SchemaMigrator.cs:568:        await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@k)", connection, tx))
   ````

30. رمز الخروج 0

   ````text
   rg -n '\.AuditAsync\(' src -g '*.cs' -g '!**/obj/**' | ForEach-Object { $_ -replace ':\s+.*$', '' }
   src\Platform\Identity\Estr.Platform.Identity\Application\Sessions.cs:108
   src\Platform\Identity\Estr.Platform.Identity\Application\Sessions.cs:127
   src\Platform\Diagnostics\Estr.Platform.Diagnostics\Application\CreatePing.cs:47
   ````

31. رمز الخروج 0

   ````text
   rg -n -i 'insert\s+into\s+integrity_runs|update\s+integrity_runs|delete\s+from\s+integrity_runs|copy\s+(audit_log|org_units|choice_items)|repository\.AuditAsync|\.AppendAuditAsync|\.RecordRunAsync|\.DailyAsync|\.CheckOnDemandAsync' src database
   src\Platform\Audit\Estr.Platform.Audit\Infrastructure\NpgsqlAuditStore.cs:117:            INSERT INTO integrity_runs (id, tenant_id, ran_at, ran_by, ok, lines_checked, head_seq, anchoring, anchors_checked, anchored_seq, findings)
   src\Platform\Audit\Estr.Platform.Audit\Infrastructure\AuditIntegrityWorker.cs:92:            var report = await integrity.DailyAsync(tenant, cancellationToken);
   ````

32. رمز الخروج 0

   ````text
   متابعة طلب الوسيط (جلسة 61075)
       0 Error(s)

   Time Elapsed 00:00:16.44
   [heavy-lock] released by codex-gpt-6.2-sol
   ````

33. رمز الخروج 0

   ````text
   rg -n '^' src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrity.cs
   194:        }
   195:    }
   196:}
   ````

34. رمز الخروج 0

   ````text
   rg -n '^' src/BuildingBlocks/Estr.Application/IdempotentCommand.cs src/BuildingBlocks/Estr.Kernel/BusinessDate.cs
   src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:41:        return new CommandResult(response, Replayed: false);
   src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:42:    }
   src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:43:}
   ````

35. رمز الخروج 0

   ````text
   rg -n -A 52 '^    public Task<CommandResult> MoveUnitAsync|^    public Task<CommandResult> SetLegalEntityAsync' src/Platform/Organization/Estr.Platform.Organization/Application/Commands.cs
   222-        }
   223-    }
   224-
   ````

36. رمز الخروج 0

   ````text
   rg -n -A 5 'public bool Overlaps|public static void EnsureNameFree' src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs
   212-        var key = NameKey(name);
   213-        var clash = items.FirstOrDefault(i => i.Code != except && NameKey(i.Name) == key && i.Overlaps(from, to));
   214-        if (clash is not null)
   ````

37. رمز الخروج 0

   ````text
   rg -n 'class .*List|Overlaps\(|NameFree\(|ChoiceItem\(' tests/Estr.UnitTests tests/Estr.IntegrationTests -g '*.cs'
   tests/Estr.UnitTests\ChoiceRulesTests.cs:113:        Assert.Equal("lists.name_taken", Assert.Throws<DomainException>(() => ChoiceRules.EnsureNameFree(ended, "تعثر تمويل", Today.AddDays(-5), null, null)).Code);
   tests/Estr.UnitTests\ChoiceRulesTests.cs:114:        ChoiceRules.EnsureNameFree(ReasonItems, "تعثر تمويل", Today, null, except: "funding");
   tests/Estr.IntegrationTests\ListsTests.cs:13:public sealed class ListsTests(DatabaseFixture fx)
   ````

38. نتيجة الأداة

   ````text
   apply_patch — tests/Estr.UnitTests/AuditListsFindings.cs
   {}
   ````

39. جلسة 1047 قيد التنفيذ، تتبعها نتيجة الاستعلام عنها أدناه

   ````text
   powershell -NoProfile -ExecutionPolicy Bypass -File .work/audit-b/run/request.ps1 "dotnet test --no-restore --project tests/Estr.UnitTests --filter-class Estr.UnitTests.AuditListsFindings"
   (لا مخرجات)
   ````

40. رمز الخروج 0

   ````text
   rg -n '^|.' src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrityWorker.cs src/Platform/Audit/Estr.Platform.Audit/Api/AuditEndpoints.cs | ForEach-Object { $_ -replace '^src/Platform/Audit/Estr.Platform.Audit/','' }
   Api/AuditEndpoints.cs:56:        return routes;
   Api/AuditEndpoints.cs:57:    }
   Api/AuditEndpoints.cs:58:}
   ````

41. رمز الخروج 0

   ````text
   rg -n '^(\s*(public|private|internal)|.*(SetLocal|SET LOCAL|search_path|VerifyInvariants|current_setting|AnchoredSeqs|DisposeAsync|Allow|useWorker|RunOnce))' src/BuildingBlocks/Estr.Persistence/AuditChain.cs src/BuildingBlocks/Estr.Persistence/AuditAnchors.cs src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs src/Hosts/Estr.Migrator/Program.cs src/Hosts/Estr.Api/Program.cs src/Hosts/Estr.Worker/Program.cs src/BuildingBlocks/Estr.Persistence/NpgsqlUnitOfWork.cs | ForEach-Object { $_ -replace '^src/(BuildingBlocks/Estr.Persistence|Hosts)/','' }
   AuditChain.cs:76:public sealed record AuditHead(long Seq, string Hash);
   AuditChain.cs:82:public static class AuditChainVerifier
   AuditChain.cs:88:    public static IReadOnlyList<VerifyFinding> Verify(string subject, Guid tenantId, IEnumerable<AuditLine> lines, AuditHead? head)
   ````

42. رمز الخروج 0

   ````text
   rg -n '\bAuditAsync\b|\bWriteAsync\(AuditAnchors|\.VerifyAnchorsAsync\(' src -g '*.cs' -g '!**/obj/**' | ForEach-Object { $_ -replace '^src[/\\](?:Platform[/\\]([^/\\]+)[/\\](?:Estr.Platform.[^/\\]+)[/\\]|BuildingBlocks[/\\]|Hosts[/\\])','$1/' }
   /Estr.Persistence\SchemaMigrator.cs:329:                var path = await directory.WriteAsync(AuditAnchors.Create(key, tenant, head, now), cancellationToken);
   /Estr.Persistence\NpgsqlUnitOfWork.cs:162:    public async Task<long> AuditAsync(AuditEntry entry, CancellationToken cancellationToken)
   /Estr.Contracts.Abstractions\UnitOfWork.cs:26:    Task<long> AuditAsync(AuditEntry entry, CancellationToken cancellationToken);
   ````

43. رمز الخروج 1

   ````text
   rg -n '^(    (public|private|internal|protected)|.*(\.SubmitAsync\(|\.RespondAsync\(|RaiseExceptionAsync\(|\.Bootstrap|\.CreateTenantAsync\(|\.ApplyAsync\(|case "|SET TRANSACTION READ ONLY))' src/Platform/Workflow/Estr.Platform.Workflow/Application/Commands.cs src/Platform/Identity/Estr.Platform.Identity/Application/{Login,Passwords,Sessions}.cs src/Platform/Access/Estr.Platform.Access/Application/Commands.cs src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs src/Hosts/Estr.Migrator/Program.cs | ForEach-Object { $_ -replace '^src/Platform/[^/]+/[^/]+/Application/','' }
   Missing argument in parameter list.
       + CategoryInfo          : ParserError: (:) [], ParentContainsErrorRecordException
       + FullyQualifiedErrorId : MissingArgument
   ````

44. رمز الخروج 0

   ````text
   rg -n 'grant-role|create-tenant|audit-anchor|verify|\.ApplyAsync\(|\.CreateTenantAsync\(|unit\.AuditAsync|SystemContext' src/Hosts/Estr.Migrator/Program.cs src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs
   src/Hosts/Estr.Migrator/Program.cs:194:    case "verify":
   src/Hosts/Estr.Migrator/Program.cs:209:        Console.WriteLine(findings.Count == 0 ? $"verify: ok (migrations, RLS, audit chains, invariants{(anchored ? ", anchors" : string.Empty)})" : $"verify: {findings.Count} finding(s)");
   src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs:246:            return [new VerifyFinding("invariant", schema, $"invariants not run: migrations pending or not matching their scripts: {names}. Run apply, then verify again.")];
   ````

45. رمز الخروج 0

   ````text
   rg -n -A 25 'public async Task<int> ActiveChildrenAsync|public async Task<IReadOnlyList<OrgUnitRow>> TreeAsync|public async Task LockTreeAsync' src/Platform/Organization/Estr.Platform.Organization/Infrastructure/NpgsqlOrganizationStore.cs
   241-        var list = new List<OrgUnitRow>();
   242-        while (await r.ReadAsync(cancellationToken))
   243-        {
   ````

46. رمز الخروج 0

   ````text
   rg -n 'Public|session|actor|username|before|@to|ORDER BY|data' src/Platform/Audit/Estr.Platform.Audit/Infrastructure/NpgsqlAuditStore.cs | Select-Object -First 65
   179:            ORDER BY seq DESC LIMIT @limit
   183:        cmd.Parameters.AddWithValue("actor", actor);
   194:            FROM integrity_runs WHERE tenant_id = @t ORDER BY ran_at DESC, id DESC LIMIT @limit
   ````

47. رمز الخروج 0

   ````text
   rg -n 'AD[Rr]-020|audit-anchor' docs/business-rules/audit.md docs/adr | Select-Object -First 25
   docs/business-rules/audit.md:11:| BR-AUD05 | إعادة كتابة السلسلة كلها باتساق تكشفها **نقاط التثبيت الموقّعة خارج القاعدة**؛ والعامل لا يثبّت إلا حالة سليمة | `AuditAnchors`، `AuditIntegrity.DailyAsync`، ADR-020 | `A_consistent_rewrite_fools_the_chain_but_not_the_anchor`، `Anchors_outside_the_database_catch…` | منفّذ |
   docs/adr\ADR-020-audit-anchors.md:1:# ADR-020: تثبيت سجل التدقيق خارج القاعدة بنقاط موقّعة
   docs/adr\ADR-020-audit-anchors.md:22:- **الصيغة** `estr-audit-anchor/1`. يُوقَّع نص ثابت: الصيغة، ومعرّف المشترك، ورمزه، ورقم السطر، وتجزئته، والوقت، كلٌّ في سطر. المفتاح ECDSA P-256 والتجزئة SHA-256، ومعرّف المفتاح أول 16 خانة من تجزئة المفتاح العام.
   ````

48. رمز الخروج 1

   ````text
   متابعة طلب الوسيط (جلسة 1047)
     Expected: typeof(Estr.Kernel.DomainException)
       at Estr.UnitTests.AuditListsFindings.An_open_ended_item_reserves_its_name_on_the_last_supported_date() in C:\Users\bdalm\estr-workspace\wt\audit-b--codex-gpt-6.2-sol\tests\Estr.UnitTests\AuditListsFindings.cs:16
       at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
       at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
   C:\Users\bdalm\estr-workspace\wt\audit-b--codex-gpt-6.2-sol\tests\Estr.UnitTests\bin\Debug\net10.0\Estr.UnitTests.dll (net10.0|x64) failed with 1 error(s) (2s 286ms)
   Exit code: 2

   Test run summary: Failed!
     total: 1
     failed: 1
     succeeded: 0
     skipped: 0
     duration: 4s 372ms
   Test run completed with non-success exit code: 2 (see: https://aka.ms/testingplatform/exitcodes)
   [heavy-lock] released by codex-gpt-6.2-sol
   ````

49. رمز الخروج 0

   ````text
   rg -n '^    (public|private|internal|protected)|\.SubmitAsync\(|\.RespondAsync\(|RaiseExceptionAsync\(' src/Platform/Workflow/Estr.Platform.Workflow/Application/Commands.cs src/Platform/Identity/Estr.Platform.Identity/Application/Login.cs src/Platform/Identity/Estr.Platform.Identity/Application/Passwords.cs src/Platform/Identity/Estr.Platform.Identity/Application/Sessions.cs src/Platform/Access/Estr.Platform.Access/Application/Commands.cs | ForEach-Object { $_ -replace '^src/Platform/[^/]+/[^/]+/Application/','' }
   Commands.cs:241:    private async Task CompanyRolesStayAtHeadOfficeAsync(IUnitOfWork unit, Role role, UnitRef place, CancellationToken cancellationToken)
   Commands.cs:256:    private async Task<UnitRef> ActiveUnitAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
   Commands.cs:268:    private DateTime Now()
   ````

50. رمز الخروج 0

   ````text
   rg -n 'class |Demand|RequireEstr|Idempotency|begin|store\.|Enqueue' src/Platform/Lists/Estr.Platform.Lists/Api/ListEndpoints.cs src/Platform/Lists/Estr.Platform.Lists/Application/Commands.cs src/Platform/Organization/Estr.Platform.Organization/Api/OrganizationEndpoints.cs | ForEach-Object { $_ -replace '^src/Platform/[^/]+/[^/]+/','' }
   Api/ListEndpoints.cs:69:            http.IdempotencyKey() is { } key
   Api/ListEndpoints.cs:71:                : EstrProblems.MissingIdempotencyKey())
   Api/ListEndpoints.cs:72:            .RequireEstrPermission(ListsPermissions.ItemsManage)
   ````

51. رمز الخروج 0

   ````text
   rg -n -A 18 'public static string NameKey\(|private static string Collapse\(|public static DateOnly\? NewEnd\(|public static string\? BehavesLike\(' src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs
   318-            }
   319-
   320-            space = false;
   ````

52. رمز الخروج 0

   ````text
   rg -n -A 30 'public async Task<string> WriteAsync|public static IReadOnlyList<VerifyFinding> Verify\(' src/BuildingBlocks/Estr.Persistence/AuditAnchors.cs src/BuildingBlocks/Estr.Persistence/AuditChain.cs | ForEach-Object { $_ -replace '^src/BuildingBlocks/Estr.Persistence/','' }
   AuditAnchors.cs-181-                anchor = await JsonSerializer.DeserializeAsync<AuditAnchor>(stream, Json, cancellationToken);
   AuditAnchors.cs-182-            }
   AuditAnchors.cs-183-            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
   ````

53. رمز الخروج 0

   ````text
   rg -n 'Estr:Audit|Hours|AuditModule|Worker' src/Hosts/Estr.Worker/Program.cs src/Hosts/Estr.Api/Program.cs src/Platform/Audit/Estr.Platform.Audit/AuditModule.cs
   src/Hosts/Estr.Worker/Program.cs:28:if (string.IsNullOrWhiteSpace(configuration["Estr:Audit:AnchorDirectory"]) || string.IsNullOrWhiteSpace(configuration["Estr:Audit:AnchorKeyFile"]))
   src/Hosts/Estr.Worker/Program.cs:30:    log.LogWarning("Audit anchoring is not configured (Estr:Audit:AnchorDirectory / AnchorKeyFile): the daily check verifies the chain inside the database only");
   src/Hosts/Estr.Worker/Program.cs:33:log.LogInformation("Estr.Worker started: outbox dispatch and daily audit integrity; pulse directory {PulseDirectory}", pulseDirectory);
   ````

54. رمز الخروج 0

   ````text
   Get-Content -LiteralPath docs/adr/ADR-020-audit-anchors.md -Encoding utf8

   ## متى يُعاد النظر
   إن طلبت جهة رقابية ختمًا زمنيًا من جهة مستقلة، أو صار للمواقع اتصال دائم يجعل RFC 3161 عمليًا، أو تسرّب مفتاح التوقيع (يُبدَّل المفتاح، وتبقى النقاط القديمة قابلة للتحقق بمفتاحها العام المحفوظ).
   ````

55. جلسة 65516 قيد التنفيذ، تتبعها نتيجة الاستعلام عنها أدناه

   ````text
   powershell -NoProfile -ExecutionPolicy Bypass -File .work/audit-b/run/request.ps1 "dotnet build Estr.sln -warnaserror --no-restore"
   (لا مخرجات)
   ````

56. رمز الخروج 0

   ````text
   rg -n '^.{0,130}$' src/BuildingBlocks/Estr.Persistence/AuditLog.cs | Select-Object -First 75
   32:        return (lines, await h.ReadAsync(cancellationToken) ? new AuditHead(h.GetInt64(0), h.GetString(1)) : null);
   33:    }
   34:}
   ````

57. رمز الخروج 0

   ````text
   rg -n -A 11 'var head =|var locked|SetSystem|CREATE ROLE' src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs
   211-        log.WriteLine($"tenant {code}: schema {schema}, host {host}");
   212-        return new TenantInfo(new TenantId(id), code, host.ToLowerInvariant(), schema, displayName);
   213-    }
   ````

58. رمز الخروج 1

   ````text
   rg -n 'DemandAsync|DemandCompanyAsync|HasAny|NotFoundException|return' src/Platform/Access/Estr.Platform.Access/Application/AccessGuard.cs
   rg: src/Platform/Access/Estr.Platform.Access/Application/AccessGuard.cs: IO error for operation on src/Platform/Access/Estr.Platform.Access/Application/AccessGuard.cs: The system cannot find the file specified. (os error 2)
   ````

59. رمز الخروج 0

   ````text
   rg -n 'public (async Task|void) |AuditSeq' tests/Estr.IntegrationTests/AuditTests.cs tests/Estr.IntegrationTests/ListsTests.cs tests/Estr.IntegrationTests/OrganizationTests.cs
   tests/Estr.IntegrationTests/OrganizationTests.cs:290:    public async Task Concurrent_creates_of_one_code_leave_one_unit_and_a_clear_refusal()
   tests/Estr.IntegrationTests/OrganizationTests.cs:306:    public async Task A_tenant_neither_sees_nor_moves_another_tenants_units()
   tests/Estr.IntegrationTests/OrganizationTests.cs:323:    public async Task Verify_finds_a_closure_table_that_no_longer_matches_the_parents()
   ````

60. رمز الخروج 0

   ````text
   rg -n 'AuditIntegrity|ListCommands|OrganizationCommands|Insert(List|Item)Async|\.CreateListAsync\(|\.AddItemAsync\(|\.UpdateItemAsync\(' src/Hosts src/Platform/Lists -g '*.cs'
   src/Platform/Lists\Estr.Platform.Lists\Infrastructure\NpgsqlListStore.cs:116:    public async Task InsertItemAsync(IUnitOfWork unit, ChoiceItem item, DateTime at, string by, CancellationToken cancellationToken)
   src/Platform/Lists\Estr.Platform.Lists\Application\Ports.cs:28:    Task InsertListAsync(IUnitOfWork unit, ChoiceList list, DateTime at, string by, CancellationToken cancellationToken);
   src/Platform/Lists\Estr.Platform.Lists\Application\Ports.cs:30:    Task InsertItemAsync(IUnitOfWork unit, ChoiceItem item, DateTime at, string by, CancellationToken cancellationToken);
   ````

61. نتيجة الأداة

   ````text
   apply_patch — docs/rebuild/audit/lists.md
   {}
   ````

62. رمز الخروج 0

   ````text
   rg -n 'class AccessGuard|public.*(DemandAsync|DemandCompanyAsync)|unit_visible|Map.*Assignment' src/Platform/Access -g '*.cs' -g '!**/obj/**'
   src/Platform/Access\Estr.Platform.Access\Infrastructure\AccessGuard.cs:12:public sealed class AccessGuard(IUnitOfWorkFactory units, IAccessStore store, TimeProvider clock) : IAccessGuard
   src/Platform/Access\Estr.Platform.Access\Infrastructure\AccessGuard.cs:14:    public async Task DemandAsync(IUnitOfWork unit, ICommandContext context, string permission, Guid orgUnitId, CancellationToken cancellationToken)
   src/Platform/Access\Estr.Platform.Access\Infrastructure\AccessGuard.cs:34:    public async Task DemandCompanyAsync(IUnitOfWork unit, ICommandContext context, string permission, CancellationToken cancellationToken)
   ````

63. رمز الخروج 0

   ````text
   rg -n '^[0-9]*:|.' src/Platform/Organization/Estr.Platform.Organization/Application/Queries.cs | Select-Object -Last 45
   64:        return new OrgTreeView(tree, rows.Count, warnings);
   65:    }
   66:}
   ````

64. رمز الخروج 1

   ````text
   rg -n 'org_functions|org_units|org_unit_paths|org_unit_moves|legal_entities|audit_log|audit_chain_head|integrity_runs|choice_lists|choice_items' docs/engineering/defect-checklist-estr.md
   (لا مخرجات)
   ````

65. رمز الخروج 0

   ````text
   rg -n '\.VerifyAsync\(|public .*PreflightAsync|CreateTenantAsync\(|RunScopeAsync\(|RunScriptAsync\(' src -g '*.cs' -g '!**/obj/**'
   src\BuildingBlocks\Estr.Persistence\SchemaMigrator.cs:455:    private async Task<IReadOnlyList<string>> RunScopeAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string scope, string schema, CancellationToken cancellationToken)
   src\BuildingBlocks\Estr.Persistence\SchemaMigrator.cs:490:            await RunScriptAsync(connection, tx, scope, schema, script, cancellationToken);
   src\BuildingBlocks\Estr.Persistence\SchemaMigrator.cs:506:    private async Task RunScriptAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string scope, string schema, MigrationScript script, CancellationToken cancellationToken)
   ````

66. نتيجة الأداة

   ````text
   apply_patch — docs/rebuild/audit/organization.md
   {}
   ````

67. رمز الخروج 0

   ````text
   rg -n '^' src/Platform/Audit/Estr.Platform.Audit/Application/Queries.cs
   86:        }).ToList();
   87:    }
   88:}
   ````

68. رمز الخروج 0

   ````text
   rg -n 'audit|role_permissions|access.assignments' database/migrations/tenant/0005_audit.sql
   51:INSERT INTO role_permissions (tenant_id, role_code, permission)
   54:WHERE (r.code = 'system_administrator' AND p.code IN ('audit.log.view', 'audit.integrity.verify'))
   55:   OR (r.code = 'auditor' AND p.code IN ('audit.log.view', 'audit.integrity.verify', 'access.grants.view'));
   ````

69. رمز الخروج 0

   ````text
   rg -n -A 48 'public async Task<long> AuditAsync' src/BuildingBlocks/Estr.Persistence/NpgsqlUnitOfWork.cs
   208-
   209-        await using (var move = Command("UPDATE audit_chain_head SET last_seq = @seq, last_hash = @hash WHERE tenant_id = @t"))
   210-        {
   ````

70. رمز الخروج 0

   ````text
   rg -n 'state|integrity|Audit' docs/engineering/defect-checklist-estr.md | Select-Object -First 30
   398:| R93 | ينطبق الآن | tests/Estr.ArchitectureTests/InstructionFilesTests.cs:41, docs/engineering/engineering-rules.md:56 | YES duplicate documentation scan | Check repeated statements within function documentation. |
   399:| R94 | ينطبق الآن | Directory.Build.props:11, docs/engineering/engineering-rules.md:48 | YES unused-member analysis | Review obsolete state after removing an interface. |
   400:| R95 | ينطبق الآن | web/src/main.ts:41, web/src/screen-engine/field-rules.ts:20 | NO | Review duplicated previous state in change handlers. |
   ````

71. رمز الخروج 0

   ````text
   rg -n 'class .*Password|public .*Task.*Handle|var .*handler|case "create-user"|case "audit-key-new"|case "preflight"|Write.*Pem|EnsureApplicationRoleAsync' src/Platform/Identity/Estr.Platform.Identity/Application/Passwords.cs src/Hosts/Estr.Migrator/Program.cs
   src/Hosts/Estr.Migrator/Program.cs:123:        await SchemaMigrator.EnsureApplicationRoleAsync(admin, role, password, cts.Token);
   src/Hosts/Estr.Migrator/Program.cs:160:        var handler = new CreateUserHandler(new NpgsqlUnitOfWorkFactory(admin, tenants, TimeProvider.System), new NpgsqlIdentityStore(),
   src/Hosts/Estr.Migrator/Program.cs:163:        var id = await handler.HandleAsync(context, new CreateUser(Option("username"), Option("name"), password), cts.Token);
   ````

72. رمز الخروج 0

   ````text
   rg -n 'EnsureApproverAsync\(|RollbackAsync\(|PreflightOneAsync\(|case "preflight"|audit-key-new|SELECT tenant_id, seq|ReadChainAsync|if \(head|lastHash' src -g '*.cs' -g '!**/obj/**' | Select-String -Pattern 'EnsureApprover|SchemaMigrator|Estr.Migrator|AuditChain|AuditLog'
   cancellationToken);
   src\BuildingBlocks\Estr.Persistence\SchemaMigrator.cs:362:        var (lines, head) = await
   AuditLog.ReadChainAsync(connection, snapshot, q + ".", tenant, cancellationToken);
   ````

73. رمز الخروج 0

   ````text
   rg -n -A 27 '^    public async Task DemandAsync' src/Platform/Access/Estr.Platform.Access/Infrastructure/AccessGuard.cs
   39-
   40-    public async Task<bool> HoldsAnywhereAsync(ICommandContext context, string permission, CancellationToken cancellationToken)
   41-    {
   ````

74. رمز الخروج 0

   ````text
   rg -n -A 28 '^CREATE TABLE audit_log' database/migrations/tenant/0001_walking_skeleton.sql
   69-    RAISE EXCEPTION 'append-only table %: % is not allowed', TG_TABLE_NAME, TG_OP USING ERRCODE = 'P0001';
   70-END
   71-$$;
   ````

75. رمز الخروج 0

   ````text
   rg -n -A 26 '^CREATE TABLE choice_lists' database/migrations/tenant/0007_lists.sql
   33-    name          text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
   34-    description   text NOT NULL DEFAULT '' CHECK (char_length(description) <= 500),
   35-    sort_order    integer NOT NULL DEFAULT 0 CHECK (sort_order BETWEEN 0 AND 1000000),
   ````

76. رمز الخروج 0

   ````text
   rg -n 'Foundation|LockList|LockCatalog|INSERT|WITH|TRUNCATE|COPY' src/Platform/Lists/Estr.Platform.Lists/Infrastructure/NpgsqlListStore.cs
   20:    public Task LockCatalogAsync(IUnitOfWork unit, CancellationToken cancellationToken) =>
   99:            INSERT INTO choice_lists (tenant_id, code, name, description, level, module, origin, behavior_required, max_items, created_at, created_by)
   121:            INSERT INTO choice_items (tenant_id, list_code, code, name, description, sort_order, origin, behaves_like, valid_from, valid_to, created_at, created_by)
   ````

77. رمز الخروج 0

   ````text
   git status --short --branch
   ?? docs/rebuild/audit/lists.md
   ?? docs/rebuild/audit/organization.md
   ?? tests/Estr.UnitTests/AuditListsFindings.cs
   ````

78. رمز الخروج 1

   ````text
   rg -n '^' src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs | Select-Object -Skip 128 -First 39
   165:        var rows = await MigrationPreflight.RunAsync(connection, tx, check, cancellationToken);
   166:        await log.WriteLineAsync($"{schema}: preflight of {script.Name}: {(rows.Count == 0 ? "ok" : rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " row(s) it cannot take")}");
   167:        return rows.Select(o => new VerifyFinding("preflight", $"{schema}:{script.Name}", $"{o.Table}.{o.Column} {o.Row} = {o.Value}")).ToList();
   ````

79. رمز الخروج 0

   ````text
   rg -n 'class FileWorkerPulse|File\.Move|SerializeAsync' src/Hosts/Estr.Worker -g '*.cs'
   src/Hosts/Estr.Worker\FileWorkerPulse.cs:14:public sealed class FileWorkerPulse(string directory, TimeProvider clock, ILogger<FileWorkerPulse> logger) : IWorkerPulse
   src/Hosts/Estr.Worker\FileWorkerPulse.cs:67:            File.Move(temp, path, overwrite: true);   // atomic: the health check never reads half a file
   ````

80. رمز الخروج 0

   ````text
   rg -n -i 'audit|organization|lists' docs/engineering/defect-checklist-estr.md | Select-String 'src[/\\]|AuditAnchors'
   358:| R45 | ينطبق الآن | src/Hosts/Estr.Worker/Program.cs:33,
   src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrityWorker.cs:38 | YES worker dependency fitness test
   | Keep scheduled jobs with their owning runtime. |
   ````

81. رمز الخروج 0

   ````text
   rg -n -i -U '(?:insert\s+into|update|delete\s+from|truncate(?:\s+table)?|copy)\s+(?:(?:\{[^}\n]+\}|\w+)\.)?(?:audit_log|audit_chain_head|integrity_runs|legal_entities|org_functions|org_units|org_unit_paths|org_unit_moves|choice_lists|choice_items)\b' src -g '!**/obj/**' -g '!**/bin/**'
   src\BuildingBlocks\Estr.Persistence\SchemaMigrator.cs:202:        await using (var head = new NpgsqlCommand($"INSERT INTO {quoted}.audit_chain_head (tenant_id, last_seq, last_hash) VALUES (@id, 0, @g)", connection, tx))
   src\BuildingBlocks\Estr.Persistence\NpgsqlUnitOfWork.cs:188:            INSERT INTO audit_log (tenant_id, seq, occurred_at, actor, on_behalf_of, correlation_id, action, entity, entity_id, data, prev_hash, hash, hash_version, session_id)
   src\BuildingBlocks\Estr.Persistence\NpgsqlUnitOfWork.cs:209:        await using (var move = Command("UPDATE audit_chain_head SET last_seq = @seq, last_hash = @hash WHERE tenant_id = @t"))
   ````

82. نتيجة الأداة

   ````text
   apply_patch — docs/rebuild/audit/audit.md
   {}
   ````

83. نتيجة الأداة

   ````text
   apply_patch — تصحيح وصف preflight في organization.md
   {}
   ````

84. رمز الخروج 0

   ````text
   متابعة طلب الوسيط (جلسة 65516)

   Build succeeded.
       0 Warning(s)
       0 Error(s)

   Time Elapsed 00:00:03.23
   [heavy-lock] released by codex-gpt-6.2-sol
   ````

85. رمز الخروج 0

   ````text
   @'
   import re
   import subprocess
   from pathlib import Path

   paths = [Path(f"docs/rebuild/audit/{name}.md") for name in ("audit", "organization", "lists")]
   base = "aaa7a1a"
   cache = {}
   total = 0
   pattern = r"`((?:src|tests|docs|database)/[^ `]+?\.(?:cs|md|sql)):(\d+)`"
   for path in paths:
       content = path.read_text(encoding="utf-8")
       refs = re.findall(pattern, content)
       assert refs, path
       for name, number in refs:
           if name not in cache:
               result = subprocess.run(["git", "show", f"{base}:{name}"], check=True, capture_output=True)
               cache[name] = result.stdout.decode("utf-8").splitlines()
           assert 0 < int(number) <= len(cache[name]), f"{path}: {name}:{number}"
       for table in re.findall(r"(?m)(?:^\|[^\n]+\n)+", content):
           widths = {line.count("|") for line in table.splitlines()}
           assert len(widths) == 1, f"{path}: inconsistent table widths {widths}"
       total += len(refs)
       print(f"{path}: {len(refs)} base references and table widths checked")
   print(f"{total} references across {len(cache)} tracked base files")
   '@ | python -
   docs\rebuild\audit\organization.md: 130 base references and table widths checked
   docs\rebuild\audit\lists.md: 131 base references and table widths checked
   483 references across 50 tracked base files
   ````

86. رمز الخروج 0

   ````text
   rg -n '^[0-9]+|\S' database/migrations/tenant/0003_organization.sql | Select-Object -First 34
   35:    tenant_id  uuid NOT NULL,
   36:    code       text NOT NULL CHECK (code ~ '^[a-z][a-z_]{1,39}$'),
   37:    name       text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
   ````

87. رمز الخروج 0

   ````text
   rg -n 'public async Task|valid_to|LIKE|PRIMARY KEY' database/migrations/tenant/0007_lists.sql src/Platform/Lists/Estr.Platform.Lists/Infrastructure/NpgsqlListStore.cs | Select-Object -First 25
   src/Platform/Lists/Estr.Platform.Lists/Infrastructure/NpgsqlListStore.cs:121:            INSERT INTO choice_items (tenant_id, list_code, code, name, description, sort_order, origin, behaves_like, valid_from, valid_to, created_at, created_by)
   src/Platform/Lists/Estr.Platform.Lists/Infrastructure/NpgsqlListStore.cs:139:    public async Task UpdateItemAsync(IUnitOfWork unit, ChoiceItem item, DateTime at, string by, CancellationToken cancellationToken)
   src/Platform/Lists/Estr.Platform.Lists/Infrastructure/NpgsqlListStore.cs:144:            UPDATE choice_items SET name = @name, description = @description, sort_order = @sort, valid_to = @to, changed_at = @at, changed_by = @by
   ````

88. رمز الخروج 0

   ````text
   git check-ignore .work/audit-b/REPORT.md
   .work/audit-b/REPORT.md
   ````

89. رمز الخروج 0

   ````text
   $OutputEncoding = [System.Text.UTF8Encoding]::new($false)
   @'
   from pathlib import Path

   root = Path("docs/rebuild/audit")
   updates = {
       "organization.md": [
           ("0003_organization.sql:24`", "0003_organization.sql:28`"),
           ("0003_organization.sql:4`", "0003_organization.sql:10`"),
           ("0003_organization.sql:25`", "0003_organization.sql:16`"),
           ("0003_organization.sql:26`، `database/migrations/tenant/0003_organization.sql:28`", "0003_organization.sql:19`، `database/migrations/tenant/0003_organization.sql:29`"),
           ("تفرد الرمز لكل نوع", "تفرد الرمز في كل جدول"),
       ],
       "lists.md": [
           ("`verify` يقرأ الثوابت", "تهيئة اختبارات PostgreSQL تمر بنفس الترحيلات عبر `src/BuildingBlocks/Estr.Testing/PostgresFixture.cs:100`. `verify` يقرأ الثوابت"),
           ("0007_lists.sql:22`", "0007_lists.sql:23`"),
           ("0007_lists.sql:23`، `database/migrations/tenant/0007_lists.sql:48`", "0007_lists.sql:24`، `database/migrations/tenant/0007_lists.sql:48`"),
           ("المفتاح الأجنبي يفرض نفس المشترك والقائمة؛ الثابت يفحص غياب المرجع عندما يلزم. نوع المرجع وسريانه وملاءمته تغطيها طبقة الأمر", "المفتاح الأجنبي يفرض نفس المشترك والقائمة، وقيدا البادئة يحصران المرجع في رمز منتج. الثابت يفحص غياب المرجع عندما يلزم، وطبقة الأمر تفحص سريانه وملاءمته"),
           ("0007_lists.sql:47`، `database/invariants/tenant/lists.sql:9`", "0007_lists.sql:47`، `database/migrations/tenant/0007_lists.sql:49`، `database/invariants/tenant/lists.sql:9`"),
           ("ضمان سلوك عنصر منتج سارٍ أو غياب السلوك", "ضمان سريان مرجع السلوك أو غياب السلوك"),
       ],
       "audit.md": [
           ("من نص (تفاصيل) الحدث", "من تفاصيل الحدث"),
           ("حواجز الكتابة وترابط السطر والرأس مثبتة كمراجع كود.", "يوثق التقرير حواجز الكتابة وترابط السطر والرأس بإحالات إلى كود الخط الأساسي."),
       ],
   }

   for name, replacements in updates.items():
       path = root / name
       doc = path.read_text(encoding="utf-8")
       for original, updated in replacements:
           doc = doc.replace(original, updated)
       path.write_text(doc.replace("؛", "،"), encoding="utf-8", newline="\n")
       print(f"Reviewed {path}")
   '@ | python -
   Reviewed docs\rebuild\audit\organization.md
   Reviewed docs\rebuild\audit\lists.md
   Reviewed docs\rebuild\audit\audit.md
   ````

90. رمز الخروج 0

   ````text
   @'
   import re
   import subprocess
   from pathlib import Path

   paths = [Path(f"docs/rebuild/audit/{name}.md") for name in ("audit", "organization", "lists")]
   base = "aaa7a1a"
   cache = {}
   total = 0
   pattern = r"`((?:src|tests|docs|database)/[^ `]+?\.(?:cs|md|sql)):(\d+)`"
   for path in paths:
       content = path.read_text(encoding="utf-8")
       refs = re.findall(pattern, content)
       assert refs, path
       for name, number in refs:
           if name not in cache:
               result = subprocess.run(["git", "show", f"{base}:{name}"], check=True, capture_output=True)
               cache[name] = result.stdout.decode("utf-8").splitlines()
           assert 0 < int(number) <= len(cache[name]), f"{path}: {name}:{number}"
       for table in re.findall(r"(?m)(?:^\|[^\n]+\n)+", content):
           widths = {line.count("|") for line in table.splitlines()}
           assert len(widths) == 1, f"{path}: inconsistent table widths {widths}"
       total += len(refs)
       print(f"{path}: {len(refs)} base references and table widths checked")
   print(f"{total} references across {len(cache)} tracked base files")
   '@ | python -
   docs\rebuild\audit\organization.md: 130 base references and table widths checked
   docs\rebuild\audit\lists.md: 133 base references and table widths checked
   485 references across 50 tracked base files
   ````

91. رمز الخروج 0

   ````text
   @'
   import re
   import subprocess
   from pathlib import Path

   audit = Path("docs/rebuild/audit/audit.md").read_text(encoding="utf-8")
   output = subprocess.run(["git", "grep", "-n", "-F", ".AuditAsync(", "aaa7a1a", "--", "src"], check=True, capture_output=True, text=True).stdout
   for row in output.splitlines():
       _, path, number, _ = row.split(":", 3)
       assert f"{path}:{number}" in audit, f"Missing caller {path}:{number}"
   print(f"Audit caller coverage: {len(output.splitlines())} direct call sites match the base commit")
   expected = {
       "audit": "D67 D134 D169 D190 D242 D288 R16 R45",
       "lists": "D62 D102 D103 D105 D114 D142 D164 D169",
       "organization": "D162",
   }
   for name, checks in expected.items():
       doc = Path(f"docs/rebuild/audit/{name}.md").read_text(encoding="utf-8")
       rules = set(re.findall(r"(?m)^\| (BR-[A-Z0-9/\-]+)", Path(f"docs/business-rules/{name}.md").read_text(encoding="utf-8")))
       missing = {rule for rule in rules if not re.search(r"(?m)^\| " + re.escape(rule) + r"(?: |\u060c)", doc)}
       assert not missing, f"{name}: missing rules {missing}"
       assert all(re.search(r"(?m)^\| " + check + r" \|", doc) for check in checks.split()), name
       print(f"{name}: {len(rules)} distinct BR IDs and {len(checks.split())} checklist rows located")
   '@ | python -
   audit: 12 distinct BR IDs and 8 checklist rows located
   lists: 10 distinct BR IDs and 8 checklist rows located
   organization: 9 distinct BR IDs and 1 checklist rows located
   ````

92. رمز الخروج 0

   ````text
   git diff --name-only aaa7a1a
   (لا مخرجات)
   ````

93. رمز الخروج 0

   ````text
   git status --short --branch
   ?? docs/rebuild/audit/lists.md
   ?? docs/rebuild/audit/organization.md
   ?? tests/Estr.UnitTests/AuditListsFindings.cs
   ````

94. رمز الخروج 0

   ````text
   git add -- docs/rebuild/audit/audit.md docs/rebuild/audit/organization.md docs/rebuild/audit/lists.md tests/Estr.UnitTests/AuditListsFindings.cs
   (لا مخرجات)
   ````

95. رمز الخروج 0

   ````text
   git diff --cached --check
   (لا مخرجات)
   ````

96. رمز الخروج 0

   ````text
   git diff --cached --stat
    docs/rebuild/audit/organization.md         | 54 +++++++++++++++++++
    tests/Estr.UnitTests/AuditListsFindings.cs | 20 +++++++
    4 files changed, 235 insertions(+)
   ````

97. رمز الخروج 0

   ````text
   git diff --cached --name-status
   A	docs/rebuild/audit/lists.md
   A	docs/rebuild/audit/organization.md
   A	tests/Estr.UnitTests/AuditListsFindings.cs
   ````

98. رمز الخروج 0

   ````text
   git --no-pager diff --cached -- docs/rebuild/audit/audit.md docs/rebuild/audit/organization.md docs/rebuild/audit/lists.md tests/Estr.UnitTests/AuditListsFindings.cs
   +        Assert.Equal("lists.name_taken", refusal.Code);
   +    }
   +}
   ````

99. رمز الخروج 0

   ````text
   git commit -m "Audit Audit, Organization, and Lists state changes"
    create mode 100644 docs/rebuild/audit/lists.md
    create mode 100644 docs/rebuild/audit/organization.md
    create mode 100644 tests/Estr.UnitTests/AuditListsFindings.cs
   ````

فحص تجهيز التقرير وجد فراغات في نهايات بعض أسطر سجل المخرجات. أُزيلت الفراغات الطرفية مع حفظ نص المخرجات.

```text
apply_patch — .work/audit-b/REPORT.md
نتيجة الأداة
{}
```

```text
git add -f -- .work/audit-b/REPORT.md
رمز الخروج 0
لا مخرجات
```

```text
git diff --cached --check
رمز الخروج 1
+
.work/audit-b/REPORT.md:905: trailing whitespace.
+
```

```text
git diff --cached --stat
رمز الخروج 0
 .work/audit-b/REPORT.md | 1002 +++++++++++++++++++++++++++++++++++++++++++++++
 1 file changed, 1002 insertions(+)
```

```text
Get-Content -LiteralPath .work/audit-b/REPORT.md -Encoding utf8 -Tail 10
رمز الخروج 0
٣. بنى الوسيط الحل بالأمر `dotnet build Estr.sln -warnaserror --no-restore` وأعاد `Build succeeded. 0 Warning(s) 0 Error(s)`. شغّل `dotnet test --no-restore --project tests/Estr.UnitTests --filter-class Estr.UnitTests.AuditListsFindings` وأعاد فشل اختبار واحد في تأكيد الاستثناء المتوقع.

٤. بقي تحقق PostgreSQL وحدود HTTP والفرضيات التشغيلية والتزامن والتثبيت لتدقيق المراجع. المواصفة تطلب التشغيل المصفّى للاختبار الجديد والبناء فقط، ومراجعة Opus مستقلة عن هذا التنفيذ. ملف `STATE.md` خارج قائمة التعديل المسموح بها.
```

```text
git status --short --branch
رمز الخروج 0
## ext/codex-gpt-6.2-sol/audit-b
A  .work/audit-b/REPORT.md
```

١. أضيفت تقارير الوحدات الثلاثة إلى `docs/rebuild/audit/` واختبار LST-1 إلى `tests/Estr.UnitTests/AuditListsFindings.cs`، وسجّلت الأدلة هنا.

٢. حدّد اختبار LST-1 خللًا في BR-LST07 عند حد السريان المرتبط بـD169. بقي الإصلاح قرارًا لـOpus؛ العمل تدقيق قراءة وفق المواصفة.

٣. بنى الوسيط الحل بالأمر `dotnet build Estr.sln -warnaserror --no-restore` وأعاد `Build succeeded. 0 Warning(s) 0 Error(s)`. شغّل `dotnet test --no-restore --project tests/Estr.UnitTests --filter-class Estr.UnitTests.AuditListsFindings` وأعاد فشل اختبار واحد في تأكيد الاستثناء المتوقع.

٤. بقي تحقق PostgreSQL وحدود HTTP والفرضيات التشغيلية والتزامن والتثبيت لتدقيق المراجع. المواصفة تطلب التشغيل المصفّى للاختبار الجديد والبناء فقط، ومراجعة Opus مستقلة عن هذا التنفيذ. ملف `STATE.md` خارج قائمة التعديل المسموح بها.
