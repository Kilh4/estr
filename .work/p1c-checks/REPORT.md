# تقرير P1C-CHECKS

فرع التنفيذ `ext/codex-gpt-6.2-sol/p1c-checks`، بدءًا من `3ee9e57`. حُفظ التنفيذ في `7176396`.

- **FF-28** يفحص Roslyn رمز خاصية الوقت في C# ويبلّغ عن الملف والسطر. شملت العينات الحظر المباشر، و`System` و`global::`، والاسم المستعار، و`using static`، والنصوص والتعليقات والأعضاء المماثلة في أنواع أخرى. يقرأ الفحص ملفات المصدر في مجموعات المشاريع ويفحص فرعي التوافق الموجودين في العميل المولّد.
- **FF-29** استدعى 29 مسار GET مع مستخدم تحقّق الاختبار من امتلاكه كل الصلاحيات، منها مسار OpenAPI في بيئة التطوير. استعمل الاختبار معرّفات صالحة من سجلات أنشأها، وحسب بصمة مرتبة لكل جدول في `platform` ومخطط المشترك قبل الطلب وبعده في لقطتين للقراءة فقط. استُثنيت **في صف الجلسة التي ترسل الطلب وحده** أعمدة `last_seen_at` لتحديث النشاط، و`revoked_at` و`revoked_reason` اللذان يضبطهما `SessionAuthenticator` عند انتهاء الجلسة. استعمل الاختبار جلسة حيّة وأبقى سطر تدقيق الانتهاء داخل المقارنة. **مسارات GET التي تعذّر استدعاؤها في التشغيل النهائي** — لا يوجد.
- **FF-30** غطّى 24 زوجًا من الطريقة والمسار من `EndpointDataSource` بجلسة متصفح لمستخدم بلا دور. أرسل الاختبار رمز CSRF صالحًا وجسم `{}` مع طلبات الكتابة. **نتائج C3 التي سبقت فيها القراءة أو التحقق فحص الصلاحية في التشغيل النهائي** — لا يوجد. لم تُستثنَ أي حالة.
- **FF-31** طابق 26 صفًا في `docs/engineering/rule-paths.md` مع طرق ومسارات الكتابة الفعلية. جرى التحقق من 27 رابطًا إلى أسطر المعالجات وعقد فحص التدقيق. يشير صف التدقيق إلى التنفيذ الذي ينفّذ العملية، ويبيّن النص عقد التطبيق الذي يستدعيه المسار. تتحقق التغطية الآلية من أزواج الطريقة والمسار. تنتظر مطابقة أعمدة القواعد والأدلة بكل صف مراجعة Opus.
- أُضيفت أربعة صفوف فقط إلى `docs/engineering/fitness-functions.md`. بقيت التعديلات في الاختبارات الجديدة والوثيقتين المحددتين في المواصفة.

## تشغيل التحقق النهائي

**بناء الحل**

````powershell
dotnet build Estr.sln -warnaserror --no-restore
````
رمز الخروج `0`.
````text
Build succeeded.
    0 Warning(s)
    0 Error(s)
Time Elapsed 00:00:06.94
````

**اختبارات الوحدة**

````powershell
dotnet test --no-build --project tests/Estr.UnitTests
````
رمز الخروج `0`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.UnitTests\bin\Debug\net10.0\Estr.UnitTests.dll (net10.0|x64) passed (924ms)
Test run summary: Passed!
  total: 266
  failed: 0
  succeeded: 266
  skipped: 0
  duration: 1s 302ms
````

**اختبارات المعمارية**

````powershell
dotnet test --no-build --project tests/Estr.ArchitectureTests
````
رمز الخروج `0`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\bin\Debug\net10.0\Estr.ArchitectureTests.dll (net10.0|x64) passed (21s 022ms)
Test run summary: Passed!
  total: 550
  failed: 0
  succeeded: 550
  skipped: 0
  duration: 21s 282ms
````

**الفئات الأربع من اختبارات التكامل عبر قفل الوسيط**

````powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .work/p1c-checks/run/request.ps1 "dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *GetIsReadOnlyTests --filter-class *PermissionRefusalTests --filter-class *RulePathsTests --filter-class *EndpointAccessTests"
````
رمز الخروج `0`.
````text
Test run summary: Passed!
  total: 28
  failed: 0
  succeeded: 28
  skipped: 0
  duration: 12s 069ms
[heavy-lock] released by codex-gpt-6.2-sol
````

**إعادة اختبار FF-31 بعد استكمال مراجع ملفات الاختبار في الجدول**

````powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .work/p1c-checks/run/request.ps1 "dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *RulePathsTests"
````
رمز الخروج `0`.
````text
Test run summary: Passed!
  total: 1
  failed: 0
  succeeded: 1
  skipped: 0
  duration: 11s 379ms
[heavy-lock] released by codex-gpt-6.2-sol
````

## اختبار الحساسية

**C1.** أُلحقت بمسح المصدر شجرة Roslyn مؤقتة اسمها `Planted.cs` تحتوي على `global::System.DateTime.UtcNow`. أُنشئت في الذاكرة من ملف الاختبار الجديد.

````powershell
dotnet test --no-restore --project tests/Estr.ArchitectureTests -- --filter-class *ClockRulesTests
````
رمز الخروج `1`.
````text
  Planted.cs:1: DateTime.UtcNow; use TimeProvider.
Test run summary: Failed!
  total: 14
  failed: 1
  succeeded: 13
  skipped: 0
  duration: 6s 463ms
Test run completed with non-success exit code: 2 (see: https://aka.ms/testingplatform/exitcodes)
````

بعد إزالة الشجرة المؤقتة عاد اختبار الساعة إلى هذه النتيجة.

````powershell
dotnet test --no-restore --project tests/Estr.ArchitectureTests -- --filter-class *ClockRulesTests
````
رمز الخروج `0`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\bin\Debug\net10.0\Estr.ArchitectureTests.dll (net10.0|x64) passed (9s 214ms)
Test run summary: Passed!
  total: 14
  failed: 0
  succeeded: 14
  skipped: 0
  duration: 9s 881ms
````

**C2 وC3 وC4.** جُمعت المخالفات المؤقتة في تشغيل واحد فوق PostgreSQL 18 عبر Testcontainers. في C2 وقع تعديل في `platform.tenants` داخل نافذة قياس GET على مشترك الاختبار. في C3 أُبدل فحص الصلاحية على مضيف اختبار مسار شاشة القرار فقط، فسمح للمستخدم نفسه بلا دور. في C4 حُلّ صف مؤقت لمسار غير موجود محل صف تجديد CSRF الصحيح. زالت التغييرات الثلاثة قبل البناء والتشغيل النهائيين.

````powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .work/p1c-checks/run/request.ps1 "dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *GetIsReadOnlyTests --filter-class *PermissionRefusalTests --filter-class *RulePathsTests --filter-class *EndpointAccessTests"
````
رمز الخروج `1`.
````text
  Missing rule-paths row: POST /v1/identity/sessions/current/csrf
  Stale rule-paths row: POST /v1/identity/sessions/current/csrf-scratch
  GET /v1/screens/workflow.decision (workflow.tasks.decide): expected 403 access.denied before binding or lookup, got 200. {"id":"workflow.decision","version":1,"module":"workflow","kind":"document","entity":"Decide","title":{"ar":"قرار الاعتماد"},"permissions":{"screen":"workflow.tasks.decide"},"header":[{"section":"decision","title":{"ar":"تفاصيل القرار"},"fields":[{"name":"decision","type":"select","label":{"ar":"القرار"},"state":"required","options":[{"value":"approve","label":{"ar":"اعتماد"}},{"value":"approve_partial","label":{"ar":"اعتماد جزئي"}},{"value":"return","label":{"ar":"إرجاع للاستيضاح"}},{"value":"reject","label":{"ar":"رفض"}}]},{"name":"comment","type":"textarea","label":{"ar":"ملاحظة القرار"},"state":"input"},{"name":"approvedAmount","type":"money","moneyClass":"billing","label":{"ar":"المبلغ المعتمد"},"state":"hidden"}]}],"fieldRules":[{"when":{"field":"decision","oneOf":["approve_partial","return","reject"]},"target":"comment","state":"required"},{"when":{"field":"decision","oneOf":["approve_partial"]},"target":"approvedAmount","state":"required"}],"actions":["submit"]}
  GET /health/live: changed platform.tenants.
  [estr-tests] PostgreSQL mode: CONTAINER postgres:18 at 127.0.0.1:65301 (random port, random password, removed at the end of the run).
  total: 28
  failed: 3
  succeeded: 25
  skipped: 0
  duration: 12s 847ms
Test run completed with non-success exit code: 2 (see: https://aka.ms/testingplatform/exitcodes)
[heavy-lock] released by codex-gpt-6.2-sol
````

بعد إزالة المخالفات، أعاد أمر الوسيط المبيّن أعلاه تشغيل C2 وC3 وC4 و`EndpointAccessTests` بالنتيجة الآتية.

````text
  total: 28
  failed: 0
  succeeded: 28
  skipped: 0
  duration: 12s 069ms
[heavy-lock] released by codex-gpt-6.2-sol
````

## سجل الأوامر

يعرض السجل الأوامر الفعلية وآخر السطور ذات الصلة ورمز الخروج. تشمل المحاولات الأولية أخطاء المحللات والبناء وقراءة معرّف المسار من موضعه الخاطئ في استجابة إعداد FF-29، وأُصلحت في الملفات الجديدة. ردّ بحث Ruflo بعبارة `MCP tool call requires approval, but approval policy is never`. استُخدمت أداة تحرير الملفات لإضافة التعديلات وإزالة التغييرات المؤقتة وكتابة هذا التقرير.

<details>
<summary>1. Get-Content</summary>

````powershell
Get-Content AGENTS.md; Get-Content docs/constitution.md; Get-Content .work/p1c-checks/SPEC.md
````
رمز الخروج `0`.
````text
Also list every C3 finding (route answering before the permission check) and every FF-29 route that could not be called.
````

</details>

<details>
<summary>2. Get-Content</summary>

````powershell
Get-Content -Encoding UTF8 docs/rebuild/STATE.md -Tail 120
````
رمز الخروج `0`.
````text
| الدورة | المخطط | المقبول | ملاحظة |
| --- | --- | --- | --- |
| 1 | — | — | لم تُقدَّر الشرائح بالنقاط بعد؛ لا موعد قبل ثلاث دورات مقيسة (خطة التسليم §5) |
````

</details>

<details>
<summary>3. git</summary>

````powershell
git status --short --branch; git log -3 --oneline; Get-ChildItem -Force .work/p1c-checks; Get-ChildItem .work/p1c-checks/run
````
رمز الخروج `0`.
````text
----                 -------------         ------ ----
-a----         12/8/2026   8:51 PM             77 broker.log
-a----         12/8/2026   8:50 PM           1058 request.ps1
````

</details>

<details>
<summary>4. Get-Content</summary>

````powershell
Get-Content tests/Estr.IntegrationTests/EndpointAccessTests.cs, tests/Estr.IntegrationTests/DatabaseFixture.cs, tests/Estr.IntegrationTests/Estr.IntegrationTests.csproj
````
رمز الخروج `0`.
````text
    <ProjectReference Include="..\..\src\Clients\Estr.ApiClient\Estr.ApiClient.csproj" />
  </ItemGroup>
</Project>
````

</details>

<details>
<summary>5. Get-Content</summary>

````powershell
Get-Content tests/Estr.ArchitectureTests/TestClientRulesTests.cs, tests/Estr.ArchitectureTests/SqlAndTextHazards.cs, src/Platform/Identity/Estr.Platform.Identity/Application/Sessions.cs
````
رمز الخروج `0`.
````text
    {
    }
}
````

</details>

<details>
<summary>6. Get-Content</summary>

````powershell
Get-Content C:/Users/bdalm/.agents/skills/verification-before-completion/SKILL.md; Get-Content C:/Users/bdalm/.agents/skills/test-driven-development/SKILL.md
````
رمز الخروج `0`.
````text
Otherwise â†’ not TDD
```
No exceptions without your human partner's permission.
````

</details>

<details>
<summary>7. rg</summary>

````powershell
rg -n '\.Map(Get|Post|Put|Patch|Delete|Methods)\(' src --glob '*.cs'; Get-Content .work/p1c-checks/run/request.ps1
````
رمز الخروج `0`.
````text
Start-Sleep -Milliseconds 300
Get-Content -LiteralPath (Join-Path $run "$id.out") -Encoding UTF8
exit [int](Get-Content -LiteralPath $rc -TotalCount 1)
````

</details>

<details>
<summary>8. rg</summary>

````powershell
rg -n 'class PostgresFixture|CreateTenantAsync|DisableParallelization|X-CSRF-Token|SessionAuthenticator|last_seen' src/BuildingBlocks/Estr.Testing tests/Estr.IntegrationTests src/Platform/Identity database; Get-Content -Encoding UTF8 docs/engineering/fitness-functions.md -Tail 18
````
رمز الخروج `0`.
````text
- **ما يحظره ESTR0002 فوق ما سبق:** `dynamic` كليًا (يخفي `double`)، وأنواع `System.Numerics` العائمة (`Vector2` وVector3 وVector4 وQuaternion وComplex وPlane وMatrix3x2 وMatrix4x4)، و`TypeCode.Double` وTypeCode.Single، ومجموعات الطرق التي تُرجع عائمًا أو تأخذه، و`out _` من نوع عائم. وتحويل عدد صحيح إلى `double` ضمنيًا في وسيط دقيق فلا يُبلَّغ عنه (نتيجة الاستدعاء العائمة هي التي تُبلَّغ)، وهذا القرار مكتوب في نص القاعدة.
- **فترة فحص السلامة:** `AuditModule.IntegrityInterval` يرفض عند بدء التشغيل (برسالة عربية تسمّي الإعداد `Estr:Audit:IntegrityEveryHours` وما يُفعل) القيمة غير الرقمية وما لا يزيد عن صفر وما دون دقيقة وما فوق 168 ساعة (أسبوع).
- **`System.IO` كلها محظورة في Domain** (ملفات ومسارات و`Stream` و`StreamReader` و`StringReader`): القاعدة تستلم مدخلاتها بيانات. قائمة كلمات المرور الشائعة صارت `CommonPasswords` يحمّلها `CommonPasswordsFile` في Infrastructure مرة واحدة ويمررها المعالج إلى `PasswordRules.Validate`. ويبقى `CollectionsMarshal` و`MemoryMarshal` مسموحين (مساعدات مُدارة).
````

</details>

<details>
<summary>9. Get-Content</summary>

````powershell
Get-Content tests/Estr.ArchitectureTests/Estr.ArchitectureTests.csproj, tests/Estr.ArchitectureTests/TestClientRulesTests.cs; rg -n 'Compile|RepositoryRoot|class Repo' tests/Estr.ArchitectureTests; Get-Content -Encoding UTF8 docs/constitution.md -Tail 18
````
رمز الخروج `0`.
````text
الخادم هو الحكم (1) · لا أرقام عائمة (2) · معرّفات BR وحالات ذهبية (3) · لا تخمين (4) · ترحيل مرة واحدة ولا حذف (5) · فصل المهام (6) · ترحيل مخطط مرقم ومجرَّب (7) · نتائج مسجلة بصدق (8) · سياق مشترك في كل استعلام (9) · لا عبور لحدود الوحدات (10) · الواجهتان معًا (11) · الموقع بلا شبكة لأيام، والاعتماد المالي في المركز (12) · قيد صارم قبل الأثر غير المسترد (13) · outbox ومفتاح منع تكرار (14) · سلسلة تجزئة وفحوص تكامل وRLS (15) · بيانات مؤرخة ولا تفرّع كود (16). · لا فشل صامت ولا قاعدة في الكود (17) · كل خوارزمية مكشوفة بمدخلاتها ومعادلتها (18)
## الحوكمة
يعدَّل هذا الدستور بقرار مالك المنتج، في ADR، مع رفع رقم الإصدار. كل خطة تذكر نتيجة فحص الدستور، وأي استثناء يُكتب بسببه.
````

</details>

<details>
<summary>10. Get-Content</summary>

````powershell
Get-Content tests/Estr.IntegrationTests/ApiCalls.cs, src/BuildingBlocks/Estr.Testing/PostgresFixture.cs, src/BuildingBlocks/Estr.Web/Access.cs; Get-Content src/Platform/Identity/Estr.Platform.Identity/Application/Sessions.cs -TotalCount 117
````
رمز الخروج `0`.
````text
    /// on its own has the shared cookie but no token; it asks for one here instead of being stuck at sign-in. The old token stops
    /// working (other tabs renew the same way on their next 403 identity.csrf). Device sessions have no CSRF token: refused.
    /// </summary>
````

</details>

<details>
<summary>11. Get-Content</summary>

````powershell
Get-Content src/Hosts/Estr.Api/Program.cs; rg -n 'MapGroup|RequirePermission|RequireSignedIn|\.HandleAsync|await .*Async' src/Platform --glob '*Endpoints.cs'
````
رمز الخروج `0`.
````text
src/Platform\Organization\Estr.Platform.Organization\Api\OrganizationEndpoints.cs:71:                ? http.Answer(await commands.MoveUnitAsync(http.CommandContext(), id, body, key, cancellationToken))
src/Platform\Organization\Estr.Platform.Organization\Api\OrganizationEndpoints.cs:83:                ? http.Answer(await commands.CloseUnitAsync(http.CommandContext(), id, key, cancellationToken))
src/Platform\Organization\Estr.Platform.Organization\Api\OrganizationEndpoints.cs:95:                ? http.Answer(await commands.SetLegalEntityAsync(http.CommandContext(), id, body, key, cancellationToken))
````

</details>

<details>
<summary>12. rg</summary>

````powershell
rg -n 'BootstrapRoleAsync|NewGeneralRequest|DefineRoute|CreatePing|CreateRole|unitId|CreateChoiceList' tests/Estr.IntegrationTests --glob '*.cs'; rg -n 'FF-2[567]|FF-28' docs/engineering/fitness-functions.md; Get-Content .work/p1c-checks/run/broker.log; git check-ignore .work/p1c-checks/REPORT.md
````
رمز الخروج `0`.
````text
31:| FF-26 | (T14) ملفات تعليمات الوكلاء والتسليم واللوحة لا تتجاوز 20 KB (`AGENTS.md` و`CLAUDE.md` و`GEMINI.md` و`HANDOFF.md` و`BOARD.md` و`model-routing.md` و`engineering-rules.md` و`spec-template.md` وكل `SKILL.md`)، ولا وثيقتان في `docs/` بالعنوان الأول نفسه | ذرية، بناء | صفر | 0 | `tests/Estr.ArchitectureTests/InstructionFilesTests.cs` |
2026-12-08T20:51:04+03:00 broker start for codex-gpt-6.2-sol (tool pid 1911)
.work/p1c-checks/REPORT.md
````

</details>

<details>
<summary>13. Get-Content</summary>

````powershell
Get-Content src/Hosts/Estr.Api/Program.cs; Get-Content src/Platform/Identity/Estr.Platform.Identity/Api/IdentityEndpoints.cs -TotalCount 53; Get-Content tests/Estr.IntegrationTests/IdentityTests.cs -TotalCount 103
````
رمز الخروج `0`.
````text
    [Fact]
    public async Task What_the_browser_keeps_in_session_storage_cannot_open_the_session_without_the_httponly_cookie()
    {
````

</details>

<details>
<summary>14. Get-Content</summary>

````powershell
Get-Content tests/Estr.IntegrationTests/WorkflowUpgradeTests.cs; Get-Content src/Platform/Access/Estr.Platform.Access/Api/AccessEndpoints.cs; rg -n 'system_administrator|\.admin|INSERT INTO permissions|CREATE TABLE' database/migrations/{platform,tenant}
````
رمز الخروج `1`.
````text
Missing argument in parameter list.
    + CategoryInfo          : ParserError: (:) [], ParentContainsErrorRecordException
    + FullyQualifiedErrorId : MissingArgument
````

</details>

<details>
<summary>15. rg</summary>

````powershell
rg -n 'GetFixture|DisableDiscoveryEnumeration' C:/Users/bdalm/.nuget/packages/xunit.v3*/ -g '*.xml'; rg -n 'class Identifiers|class AuditIntegrity|record TenantInfo|ImplicitUsings' src Directory.Build.props; rg -n 'DateTime(Offset)?\s*\.\s*(Now|UtcNow|Today)|using (static |.*=).*DateTime' src -g '*.cs'
````
رمز الخروج `1`.
````text
src\BuildingBlocks\Estr.Persistence\Identifiers.cs:6:public static partial class Identifiers
src\Clients\Estr.ApiClient\Generated\Models\AuditIntegrityRunsResponse.cs:11:    public partial class AuditIntegrityRunsResponse : IAdditionalDataHolder, IParsable
src\BuildingBlocks\Estr.Persistence\TenantDirectory.cs:7:public sealed record TenantInfo(TenantId Id, string Code, string Host, string Schema, string DisplayName);
````

</details>

<details>
<summary>16. Get-Content</summary>

````powershell
Get-Content tests/Estr.IntegrationTests/WorkflowUpgradeTests.cs; Get-Content src/Platform/Access/Estr.Platform.Access/Api/AccessEndpoints.cs; rg -n 'system_administrator|INSERT INTO permissions|CREATE TABLE.*platform' database/migrations
````
رمز الخروج `0`.
````text
database/migrations\tenant\0007_lists.sql:159:WHERE r.code IN ('system_administrator', 'reference_data_manager') AND p.code IN ('lists.items.manage', 'lists.definitions.manage');
database/migrations\tenant\0008_workflow.sql:192:INSERT INTO permissions (tenant_id, code, module, name, scope)
database/migrations\tenant\0008_workflow.sql:216:WHERE (r.code = 'system_administrator' AND p.code LIKE 'workflow.%')
````

</details>

<details>
<summary>17. rg</summary>

````powershell
rg -n 'GetFixture|DisableDiscoveryEnumeration' C:/Users/bdalm/.nuget/packages -g 'xunit.v3.core.xml' -g 'xunit.v3.common.xml'; Get-Content src/BuildingBlocks/Estr.Persistence/Identifiers.cs; rg -n 'AddEstrPersistence|FindRepoRoot' src/BuildingBlocks tests/Estr.ArchitectureTests/EstrAssemblies.cs; Get-Content -Encoding UTF8 docs/engineering/fitness-functions.md -TotalCount 35 | Select-Object -Last 10
````
رمز الخروج `0`.
````text
| FF-26 | (T14) ملفات تعليمات الوكلاء والتسليم واللوحة لا تتجاوز 20 KB (`AGENTS.md` و`CLAUDE.md` و`GEMINI.md` و`HANDOFF.md` و`BOARD.md` و`model-routing.md` و`engineering-rules.md` و`spec-template.md` وكل `SKILL.md`)، ولا وثيقتان في `docs/` بالعنوان الأول نفسه | ذرية، بناء | صفر | 0 | `tests/Estr.ArchitectureTests/InstructionFilesTests.cs` |
تعديل حد في هذا الجدول يحتاج ADR.
## ملاحظات
````

</details>

<details>
<summary>18. rg</summary>

````powershell
rg -n 'FindByCode|INSERT INTO.*(choice_|workflow_)|GRANT.*platform' database/migrations; rg -n 'RequireEstrPermission|RequireEstrUser|AllowAnonymousEstr' src/Platform --glob '*Endpoints.cs'; rg -n 'class.*Collection|CollectionDefinition' tests/Estr.IntegrationTests
````
رمز الخروج `0`.
````text
src/Platform\Workflow\Estr.Platform.Workflow\Api\WorkflowEndpoints.cs:179:            .RequireEstrPermission(WorkflowPermissions.RequestsCreate)
tests/Estr.IntegrationTests\SyncSpikeCluster.cs:7:[CollectionDefinition(Name)]
tests/Estr.IntegrationTests\SyncSpikeCluster.cs:8:public sealed class SyncSpikeSharedCluster : ICollectionFixture<SyncSpikeCluster>
````

</details>

<details>
<summary>19. Get-Content</summary>

````powershell
Get-Content database/migrations/tenant/0004_access.sql | Select-Object -Skip 60 -First 29; Get-Content database/migrations/tenant/0008_workflow.sql | Select-Object -Skip 191 -First 35; rg -n 'record CreateRole|CreateRoleAsync|BootstrapAsync|record MyAccessView|RepoRoot' src/Platform/Access src/BuildingBlocks/Estr.Testing tests/Estr.ArchitectureTests/EstrAssemblies.cs; Get-Content src/Platform/Diagnostics/Estr.Platform.Diagnostics/Api/DiagnosticsEndpoints.cs
````
رمز الخروج `0`.
````text
        return routes;
    }
}
````

</details>

<details>
<summary>20. Select-String</summary>

````powershell
Select-String -Path C:/Users/bdalm/.nuget/packages/xunit.v3.extensibility.core/4.0.3/lib/netstandard2.0/xunit.v3.core.xml -Pattern 'name="M:Xunit.ITestContext.GetFixture' -Context 0,12; rg -n 'ListAsync|GetAsync|public (sealed )?(class|interface)|CheckAsync' src/Platform/Audit/Estr.Platform.Audit/{Application,Infrastructure}; rg -n 'class Repo|FindRepository|FindRoot' src/BuildingBlocks tests/Estr.IntegrationTests
````
رمز الخروج `1`.
````text
Missing argument in parameter list.
    + CategoryInfo          : ParserError: (:) [], ParentContainsErrorRecordException
    + FullyQualifiedErrorId : MissingArgument
````

</details>

<details>
<summary>21. rg</summary>

````powershell
rg -n 'v1/(access|audit|diagnostics|identity|lists|organization|workflow)' tests -g '*.cs' -g '*.ts' -l; rg -n '^(###|#).*BR-(SEC|ORG|ACC|AUD|LST|WF)|BR-KSA-(09|40|64)' docs/business-rules --glob '*.md' -l; git ls-files .work/p1c-checks
````
رمز الخروج `0`.
````text
tests\Estr.ArchitectureTests\OpenApiContractTests.cs
docs/business-rules\organization.md
docs/business-rules\workflow.md
````

</details>

<details>
<summary>22. Select-String</summary>

````powershell
Select-String -Path C:/Users/bdalm/.nuget/packages/xunit.v3.extensibility.core/4.0.3/lib/netstandard2.0/xunit.v3.core.xml -Pattern 'name="M:Xunit.ITestContext.GetFixture' -Context 0,10; rg -n 'class RepoPaths|ExpiryReason|RevokedReason|permissions =|record PermissionView' src tests/Estr.IntegrationTests/AccessTests.cs
````
رمز الخروج `0`.
````text
src\Platform\Identity\Estr.Platform.Identity\Domain\SessionRules.cs:6:    public static string? ExpiryReason(DateTime createdAt, DateTime lastSeenAt, DateTime now, SecurityPolicy policy)
src\Platform\Access\Estr.Platform.Access\Application\Queries.cs:9:public sealed record PermissionView(string Code, string Module, string Name, string Scope);
src\Platform\Access\Estr.Platform.Access\Application\Queries.cs:39:        var permissions = live.SelectMany(r => roles[r.Assignment.RoleCode].Permissions).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
````

</details>

<details>
<summary>23. rg</summary>

````powershell
rg -n 'public.*Async\(' src/Platform -g '*.cs' | Select-String 'CreatePing|HandleAsync|LogoutAsync|SignOutAsync|SignOutOthersAsync|RenewCsrfAsync|CreateLegalEntityAsync|CreateUnitAsync|MoveUnitAsync|CloseUnitAsync|SetLegalEntityAsync|GrantAsync|RevokeAsync|CreateRoleAsync|RunNowAsync|CreateListAsync|AddItemAsync|UpdateItemAsync|DefineAsync|ReviseAsync|DecideAsync|ResolveAsync|RespondAsync|WithdrawAsync'; Get-Content src/Platform/Lists/Estr.Platform.Lists/Api/ListEndpoints.cs; Get-Content src/Platform/Audit/Estr.Platform.Audit/Api/AuditEndpoints.cs
````
رمز الخروج `0`.
````text
        return routes;
    }
}
````

</details>

<details>
<summary>24. rg</summary>

````powershell
rg -n 'v1/(access|audit|diagnostics|identity|lists|organization|workflow)' tests/Estr.IntegrationTests -g '*.cs' | Select-String 'HttpMethod.(Post|Put|Patch|Delete)|PostAsJsonAsync|DeleteAsync' | ForEach-Object { $_.Line }; rg -n '^#' docs/business-rules/{organization,workflow}.md
````
رمز الخروج `1`.
````text
Missing argument in parameter list.
    + CategoryInfo          : ParserError: (:) [], ParentContainsErrorRecordException
    + FullyQualifiedErrorId : MissingArgument
````

</details>

<details>
<summary>25. rg</summary>

````powershell
rg -n '^\s*#(?:if|elif)\b' src -g '*.cs'; Get-Content src/BuildingBlocks/Estr.Testing/RepoPaths.cs; rg -n 'interface IAuditIntegrityChecks|CheckAsync\(ICommandContext|BR-AUD' src/Platform/Audit; rg -n 'BR-' src/Platform/Identity/Estr.Platform.Identity/Application
````
رمز الخروج `0`.
````text
src/Platform/Identity/Estr.Platform.Identity/Application\Login.cs:22:/// Sign-in (BR-SEC02, BR-SEC03). The throttle row of the name is locked first, so attempts on one name are serialised. A locked
src/Platform/Identity/Estr.Platform.Identity/Application\Sessions.cs:66:/// <summary>BR-SEC06: list own sessions, sign out one or all others, sign out the current one.</summary>
src/Platform/Identity/Estr.Platform.Identity/Application\Passwords.cs:11:/// BR-SEC05 and BR-SEC10: a wrong current password counts toward the lockout like a failed sign-in; the new one passes the policy
````

</details>

<details>
<summary>26. rg</summary>

````powershell
rg -n 'v1/(access|audit|diagnostics|identity|lists|organization|workflow)' tests/Estr.IntegrationTests -g '*.cs' | Select-String 'HttpMethod.(Post|Put|Patch|Delete)|PostAsJsonAsync|DeleteAsync' | ForEach-Object { $_.Line }; rg -n '^#' docs/business-rules/organization.md docs/business-rules/workflow.md
````
رمز الخروج `0`.
````text
docs/business-rules/workflow.md:56:## ما لم يُبنَ بعد (مسجل)
docs/business-rules/workflow.md:61:## قرار المالك 2026-11-26: BR-WF04 على كل اعتماد
docs/business-rules/workflow.md:68:## المكافئات من إستر 5.0 (BR-P01 .. BR-P08)
````

</details>

<details>
<summary>27. Get-Content</summary>

````powershell
Get-Content src/Platform/Identity/Estr.Platform.Identity/Domain/SessionRules.cs, src/BuildingBlocks/Estr.Testing/MutableTimeProvider.cs, src/BuildingBlocks/Estr.Testing/RepoPaths.cs; Get-Content src/Platform/Workflow/Estr.Platform.Workflow/Application/Commands.cs | Select-Object -Skip 343 -First 45; rg -n 'record GeneralRequest|Run.*Async|CheckAsync\(ICommandContext|interface IAuditIntegrityChecks|SessionCookie' src/Platform/Audit src/Platform/Workflow src/Platform/Identity -g '*.cs'
````
رمز الخروج `0`.
````text
src/Platform/Workflow\Estr.Platform.Workflow\Application\Commands.cs:428:        return IdempotentCommand.RunAsync(units, context, idempotencyKey, operation, RequestFingerprint.Of(new { id, command }), async unit =>
src/Platform/Workflow\Estr.Platform.Workflow\Application\Ports.cs:91:public sealed record GeneralRequestRow(Guid Id, Guid UnitId, string Subject, string Details, Money Amount, Guid CreatedBy, DateTimeOffset CreatedAt);
src/Platform/Workflow\Estr.Platform.Workflow\Application\Views.cs:28:public sealed record GeneralRequestView(Guid Id, Guid UnitId, string Subject, string Details, string Amount, DateTimeOffset CreatedAt, RequestDetailView Approval, string Currency, string CurrencyName);
````

</details>

<details>
<summary>28. Get-Content</summary>

````powershell
Get-Content -Encoding UTF8 tests/Estr.IntegrationTests/ListsTests.cs -TotalCount 108; rg -n 'BR-' docs/business-rules/identity.md docs/business-rules/security.md docs/business-rules/organization.md docs/business-rules/workflow.md
````
رمز الخروج `1`.
````text
docs/business-rules/workflow.md:82:| BR-P06 | عند تفعيل السياسة لا يعتمد المستخدم مستندًا أنشأه (المنشئ من سجل التدقيق، لا من الاسم). | `legacy/test/approvals5.test.cjs` (باسمها في الاختبار) | `golden/workflow/BR-P06-creator-never-approves-own-document.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
docs/business-rules/workflow.md:83:| BR-P07 | أزواج الأدوار المتعارضة لا تُسند لمستخدم واحد؛ وتقرير يكشف من يجمع بينها من قبل. | `legacy/test/approvals5.test.cjs` (باسمها في الاختبار) | `golden/workflow/BR-P07-conflicting-jobs-not-assigned-together.case.yaml` | مسجَّلة؛ بانتظار المرحلة |
docs/business-rules/workflow.md:84:| BR-P08 | خطة المسار تُنسخ إلى المستند عند الإرسال؛ تعديل المسار لاحقًا لا يغيّر مستندًا بدأ مساره. قائمة المسارات تنبّه إلى خطوة لا يحمل دورها أحد الآن. | `legacy/test/approvals5.test.cjs` (باسمها في الاختبار) | `golden/workflow/BR-P08-route-edit-does-not-change-chain-in-progress.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
````

</details>

<details>
<summary>29. git</summary>

````powershell
git status --short; rg -n '^\s*#(?:if|elif)\b' src -g '*.cs' --no-filename | Sort-Object -Unique; Get-Content C:/Users/bdalm/.agents/skills/test-driven-development/writing-good-tests.md -TotalCount 100
````
رمز الخروج `0`.
````text
mock?"
**Mock at the right level.** Learn every side effect of the real method
before replacing it; mock the slow or external operation and keep what
````

</details>

<details>
<summary>30. rg</summary>

````powershell
rg -n 'v1/lists"|BR-LST' tests/Estr.IntegrationTests/ListsTests.cs src/Platform/Lists/Estr.Platform.Lists/Application/Commands.cs; rg -n 'const string' src/Platform/{Access,Audit,Workflow,Organization,Lists} -g '*Permissions.cs'
````
رمز الخروج `1`.
````text
Missing argument in parameter list.
    + CategoryInfo          : ParserError: (:) [], ParentContainsErrorRecordException
    + FullyQualifiedErrorId : MissingArgument
````

</details>

<details>
<summary>31. rg</summary>

````powershell
rg -n 'v1/lists|BR-LST' tests/Estr.IntegrationTests/ListsTests.cs src/Platform/Lists/Estr.Platform.Lists/Application/Commands.cs | Select-Object -Last 25; rg -n 'const string' src/Platform -g '*Permissions.cs'
````
رمز الخروج `0`.
````text
src/Platform/Lists/Estr.Platform.Lists/Application/Commands.cs:101:    /// BR-LST03, BR-LST04: a tenant item's name, description, order and end change; its code, start and behaviour never do.
src/Platform\Audit\Estr.Platform.Audit.Contracts\AuditPermissions.cs:7:    public const string LogView = "audit.log.view";
src/Platform\Audit\Estr.Platform.Audit.Contracts\AuditPermissions.cs:10:    public const string IntegrityVerify = "audit.integrity.verify";
````

</details>

<details>
<summary>32. dotnet</summary>

````powershell
dotnet build Estr.sln -warnaserror --no-restore
````
رمز الخروج `1`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\PermissionRefusalTests.cs(17,23): error CS0019: Operator '??' cannot be applied to operands of type 'ValueTask<DatabaseFixture?>' and '<throw expression>' [C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\Estr.IntegrationTests.csproj]
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\ClockRulesTests.cs(57,20): error xUnit1051: Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken to allow test cancellation to be more responsive. (https://xunit.net/xunit.analyzers/rules/xUnit1051) [C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\Estr.ArchitectureTests.csproj]
    0 Warning(s)
    8 Error(s)
Time Elapsed 00:01:10.01
````

</details>

<details>
<summary>33. rg</summary>

````powershell
rg -n 'BR-' src/Platform/Access/Estr.Platform.Access/Application/Commands.cs src/Platform/Organization/Estr.Platform.Organization/Application/Commands.cs src/Platform/Workflow/Estr.Platform.Workflow/Application/Commands.cs src/Platform/Identity/Estr.Platform.Identity/Application/Login.cs src/Platform/Identity/Estr.Platform.Identity/Application/Passwords.cs src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrity.cs; rg --files docs/business-rules
````
رمز الخروج `0`.
````text
docs/business-rules\audit.md
docs/business-rules\accounting.md
docs/business-rules\access.md
````

</details>

<details>
<summary>34. rg</summary>

````powershell
rg -n 'v1/identity/(sessions|password)|v1/audit/integrity/checks|v1/access/assignments/.*/revoke|v1/diagnostics/pings' tests/Estr.IntegrationTests -g '*.cs' | Where-Object {$_ -match 'HttpMethod\.(Post|Delete)|PostAsJsonAsync|DeleteAsync|"/v1/identity/sessions"|"v1/identity/password"'}
````
رمز الخروج `0`.
````text
tests/Estr.IntegrationTests\AuditTests.cs:145:        var check = await SendAsync(admin, HttpMethod.Post, "v1/audit/integrity/checks");
tests/Estr.IntegrationTests\AuditTests.cs:161:        var broken = await SendAsync(admin, HttpMethod.Post, "v1/audit/integrity/checks");
tests/Estr.IntegrationTests\AuditTests.cs:269:                using var _ = await attacker.PostAsJsonAsync("v1/identity/sessions", new { username = "victimx", password = "not-the-password-" + i, client = "device" }, Ct);
````

</details>

<details>
<summary>35. Get-Content</summary>

````powershell
Get-Content -Encoding UTF8 docs/business-rules/organization.md; Get-Content -Encoding UTF8 docs/business-rules/access.md -TotalCount 23; Get-Content -Encoding UTF8 docs/business-rules/lists.md -TotalCount 25; Get-Content -Encoding UTF8 docs/business-rules/audit.md -TotalCount 24
````
رمز الخروج `0`.
````text
يرى الناس الفعل باسمه العربي («دخول»، «منح دور»…) من `ActionNames`. الفعل الذي لا اسم له يظهر برمزه، ويُضاف اسمه مع وحدته.
## ما لم يُبنَ بعد
- تحويل فشل الفحص إلى استثناء عاجل في طابور الاستثناءات (الشريحة 14، TD-033).
````

</details>

<details>
<summary>36. Get-Content</summary>

````powershell
Get-Content -Encoding UTF8 docs/business-rules/identity.md -TotalCount 30; Get-Content -Encoding UTF8 docs/business-rules/workflow.md -TotalCount 26
````
رمز الخروج `0`.
````text
| BR-WF15 | **الإرجاع للاستيضاح:** من يقرر الخطوة يرجع الطلب لصاحبه بسبب إلزامي، فيصير «مُرجَعًا» ولا يُقرَّر حتى يرد صاحبه نصًّا، ثم يعود إلى **الخطوة نفسها** ومن يقررها. لصاحبه أن يسحبه بدل الرد. كل إرجاع ورد يُحفظ بالترتيب ولا يُعدَّل، والقاعدة تمنع القفز من «مُرجَع» إلى نهاية بلا رد | `DecideAsync` (return)، `ApprovalEngine.RespondAsync`، `approval_request_notes`، `approval_request_guard` | `A_returned_request_comes_back…`، `A_returned_request_can_be_withdrawn…` | منفّذ (لا حد لعدد مرات الإرجاع، TD-051) |
| BR-WF16 | **الاعتماد الجزئي:** يعتمد من يقرر الخطوة مبلغًا أقل مما ثبت حتى الآن وأكبر من صفر، بسبب إلزامي. الخطوات التالية تعتمد ما ثبت أو أقل، ولا ترفعه. ينتهي الطلب «معتمدًا جزئيًا» بالمبلغ الذي اعتمدته آخر خطوة، ويحمله الحدث `workflow.request.decided` (النسخة 2)، والوحدة المالكة تقسم المستند وتعكس الجزء المرفوض وحده | `ApprovalRules.PartialAmount`، `ApprovedSoFar`، `ApprovalDecidedV2`، `workflow.sql` | `A_partial_approval_only_lowers…` | منفّذ |
| BR-WF17 | **الطلب بلا مبلغ يمر بكل خطوات المسار (قرار المالك W2، 2026-11-25، مُلزِم):** الطلب بلا مبلغ، أي مبلغه صفر أو غير مذكور (مذكرة مثلًا)، تُطبَّق عليه **كل** خطوات النسخة السارية فلا تُتخطى خطوة حدها الأدنى فوق الصفر، وتنتظر القرارَ أولُ خطوة ثم التالية بالترتيب. الطلب ذو المبلغ يبقى على BR-WF03 (النطاقات ورفض الفجوة). **الاعتماد الكامل لطلب كهذا** ينتهي «معتمدًا» والمبلغ المعتمد صفر عند كل خطوة وعند الطلب (`approved_amount = 0`)، ولا يُقبل صفر معتمد إلا لطلب مبلغه صفر (ترحيل 0011: قيد `approved_amount >= 0` ومحفّز `approval_step_zero_amount`)، والاعتماد الجزئي يبقى أكبر من صفر وأقل مما ثبت فلا يصح لطلب صفري. المدقق قبل الإرسال (BR-WF13) يعرض كل الخطوات منطبقة لهذا الطلب. لا ترحيل جديد: الخطوات المتخطاة والمنطبقة لا يقيّدها نطاق المبلغ في القاعدة | `ApprovalRules.StepApplies`، `ApprovalRules.Plan`، `WorkflowViews.PreviewAsync`، `0011_workflow_zero_amount.sql` | `An_amountless_request_passes_every_step…`، `A_zero_request_is_fully_approved_at_zero…`، `A_request_with_no_amount_passes_every_step…`، `A_zero_amount_request_is_approved_in_full…`، الحالة الذهبية `BR-WF17` | منفّذ (الحالة الذهبية بانتظار توقيع المحاسب) |
````

</details>

<details>
<summary>37. rg</summary>

````powershell
rg -n 'const string (StructureManage|LegalEntityManage|GrantsView|GrantsManage|RolesManage|DefinitionsManage|ItemsManage|RoutesManage|RequestsCreate|TasksDecide)' src; rg -n 'v1/identity/sessions[:/]|RenewCsrfAsync|SignOutOthersAsync|SignOutAsync|SignOutCurrentAsync' tests -g '*.cs' -g '*.ts'; rg -n 'Build|runner' global.json
````
رمز الخروج `0`.
````text
tests\Estr.IntegrationTests\SessionTransportTests.cs:44:    [InlineData("POST", "/v1/identity/sessions/current/csrf")]
tests\Estr.IntegrationTests\SessionTransportTests.cs:45:    [InlineData("DELETE", "/v1/identity/sessions/current")] // unsafe and CSRF-enforced: 401 unknown, not 403 identity.csrf
8:    "runner": "Microsoft.Testing.Platform"
````

</details>

<details>
<summary>38. Get-Content</summary>

````powershell
Get-Content src/Platform/Workflow/Estr.Platform.Workflow/Application/Commands.cs -TotalCount 122; Get-Content src/Platform/Identity/Estr.Platform.Identity/Application/Sessions.cs | Select-Object -Skip 115 -First 27
````
رمز الخروج `0`.
````text
    }
    public SessionNotFoundException(string message)
        : base(message)
````

</details>

<details>
<summary>39. rg</summary>

````powershell
rg -n 'filter-class|filter-query' .work docs/rebuild/STATE.md eng -g '*.md' -g '*.ps1' -g '*.log'; rg -n 'interface IAccessGuard|class WorkerSettings|EnabledInProcess\(' src -g '*.cs' | Select-Object -First 18; git status --short
````
رمز الخروج `0`.
````text
?? tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs
?? tests/Estr.IntegrationTests/PermissionRefusalTests.cs
?? tests/Estr.IntegrationTests/RulePathsTests.cs
````

</details>

<details>
<summary>40. rg</summary>

````powershell
rg -n 'public Task<CommandResult> CreateAsync|public .*CheckAsync\(ICommandContext' src/Platform/Workflow/Estr.Platform.Workflow/Application/Commands.cs src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrity.cs; rg -n 'FF-3[01]|FF-29|FF-28' docs/engineering/fitness-functions.md
````
رمز الخروج `0`.
````text
33:| FF-29 | كل مسار GET ينجح لمستخدم مسجَّل يملك جميع الصلاحيات، وتبقى بصمات جداول المنصة والمشترك كما هي، مع استثناء أعمدة تتبّع الجلسة المحددة في الاختبار | تكامل | صفر | 0 | `tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs` |
34:| FF-30 | كل مسار يعلن صلاحية يرد على مستخدم مسجَّل بلا دور بـ403 ورمز `access.denied` قبل ربط المدخلات أو البحث عن السجل | تكامل | صفر | 0 | `tests/Estr.IntegrationTests/PermissionRefusalTests.cs` |
35:| FF-31 | لكل طريقة ومسار كتابة صف واحد في `rule-paths.md`، وكل صف يقابل مسار كتابة مسجَّلًا في الواجهة البرمجية | تكامل | صفر | 0 | `tests/Estr.IntegrationTests/RulePathsTests.cs` |
````

</details>

<details>
<summary>41. dotnet</summary>

````powershell
dotnet build Estr.sln -warnaserror --no-restore
````
رمز الخروج `0`.
````text
  Estr.Api -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\src\Hosts\Estr.Api\bin\Debug\net10.0\Estr.Api.dll
  Estr.ArchitectureTests -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\bin\Debug\net10.0\Estr.ArchitectureTests.dll
  Estr.IntegrationTests -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\bin\Debug\net10.0\Estr.IntegrationTests.dll
Build succeeded.
    0 Warning(s)
    0 Error(s)
Time Elapsed 00:00:14.94
````

</details>

<details>
<summary>42. dotnet</summary>

````powershell
dotnet test --no-build --project tests/Estr.UnitTests
````
رمز الخروج `0`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.UnitTests\bin\Debug\net10.0\Estr.UnitTests.dll (net10.0|x64) passed (3s 255ms)
Test run summary: Passed!
  total: 266
  failed: 0
  succeeded: 266
  skipped: 0
  duration: 5s 547ms
````

</details>

<details>
<summary>43. Get-Content</summary>

````powershell
Get-Content src/BuildingBlocks/Estr.Persistence/WorkerPulse.cs | Select-Object -Skip 45 -First 25; Get-Content src/Platform/Audit/Estr.Platform.Audit/AuditModule.cs | Select-Object -Skip 30 -First 12; Get-Content src/BuildingBlocks/Estr.Application/Access.cs | Select-Object -Skip 38 -First 34
````
رمز الخروج `0`.
````text
    /// <summary>Whether the actor holds the permission over at least one unit (the endpoint's first, coarse gate).</summary>
    Task<bool> HoldsAnywhereAsync(ICommandContext context, string permission, CancellationToken cancellationToken);
}
````

</details>

<details>
<summary>44. powershell</summary>

````powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .work/p1c-checks/run/request.ps1 "dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *GetIsReadOnlyTests --filter-class *PermissionRefusalTests --filter-class *RulePathsTests --filter-class *EndpointAccessTests"
````
رمز الخروج `1`.
````text
  Xunit.MicrosoftTestingPlatform.XunitException: System.Collections.Generic.KeyNotFoundException : The given key was not present in the dictionary.
  total: 28
  failed: 1
  succeeded: 27
  skipped: 0
  duration: 29s 462ms
Test run completed with non-success exit code: 2 (see: https://aka.ms/testingplatform/exitcodes)
[heavy-lock] released by codex-gpt-6.2-sol
````

</details>

<details>
<summary>45. dotnet</summary>

````powershell
dotnet test --no-build --project tests/Estr.ArchitectureTests
````
رمز الخروج `0`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\bin\Debug\net10.0\Estr.ArchitectureTests.dll (net10.0|x64) passed (30s 471ms)
Test run summary: Passed!
  total: 550
  failed: 0
  succeeded: 550
  skipped: 0
  duration: 31s 927ms
````

</details>

<details>
<summary>46. Get-Content</summary>

````powershell
Get-Content src/BuildingBlocks/Estr.Web/Tenancy.cs -TotalCount 135; Get-Content src/Platform/Identity/Estr.Platform.Identity/Api/SessionMiddleware.cs -TotalCount 118; Get-Content .work/p1c-checks/run/broker.log -Tail 12
````
رمز الخروج `0`.
````text
}
2026-12-08T20:51:04+03:00 broker start for codex-gpt-6.2-sol (tool pid 1911)
2026-12-08T20:58:47+03:00 RUN 20261208205846-68292: dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *GetIsReadOnlyTests --filter-class *PermissionRefusalTests --filter-class *RulePathsTests --filter-class *EndpointAccessTests
````

</details>

<details>
<summary>47. git</summary>

````powershell
git diff --check; git status --short --branch; rg -n 'model-routing|Opus' .work/p1c-checks/SPEC.md docs/engineering/model-routing.md | Select-Object -First 10
````
رمز الخروج `0`.
````text
docs/engineering/model-routing.md:54:`perm-probe-1` الجولة 3: كل المسموح نجح وكل الممنوع رُفض للأداتين؛ الجدول في `model-routing-evidence.md`.
docs/engineering/model-routing.md:63:- اختبار الوسيط الذاتي ونتائجه في `model-routing-evidence.md` §الوسيط.
docs/engineering/model-routing.md:65:**خطر متبقٍّ، مقبول ومكتوب:** ما يشغّله الوسيط (بناء، اختبارات تكامل، Docker) ينفّذ كود الأداة باسم المستخدم خارج العزل؛ فملف مشروع أو اختبار كتبته الأداة يستطيع نظريًا الكتابة خارج الـworktree أثناء ذلك الأمر. يحدّ منه: رفض التشغيل إن مُسّ ملف محمي، وإزالة الأسرار وبيانات الدفع من البيئة، وقفل NTFS على `legacy/`، ومراجعة Opus للفرق كاملًا قبل أي دمج. وتجاوز العزل عمدًا (مثل إعادة ضبط `credential.helper`) لا يمنعه إلا ما سبق والمراجعة.
````

</details>

<details>
<summary>48. dotnet</summary>

````powershell
dotnet test --no-restore --project tests/Estr.ArchitectureTests -- --filter-class *ClockRulesTests
````
رمز الخروج `1`.
````text
Test run summary: Failed!
  total: 14
  failed: 1
  succeeded: 13
  skipped: 0
  duration: 6s 463ms
Test run completed with non-success exit code: 2 (see: https://aka.ms/testingplatform/exitcodes)
````

</details>

<details>
<summary>49. rg</summary>

````powershell
rg -n 'class .*: IAccessGuard|class .*AccessGuard|/legal-entity|/move' src/Platform/Access tests/Estr.IntegrationTests/AccessTests.cs; Get-Content .work/p1c-checks/run/broker.log -Tail 10
````
رمز الخروج `0`.
````text
2026-12-08T20:51:04+03:00 broker start for codex-gpt-6.2-sol (tool pid 1911)
2026-12-08T20:58:47+03:00 RUN 20261208205846-68292: dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *GetIsReadOnlyTests --filter-class *PermissionRefusalTests --filter-class *RulePathsTests --filter-class *EndpointAccessTests
2026-12-08T20:59:18+03:00 DONE 20261208205846-68292 rc=2
````

</details>

<details>
<summary>50. rg</summary>

````powershell
rg -n 'record .*Ping|record Route.*View|route.Body.GetProperty|RouteId\(' src/Platform/Diagnostics src/Platform/Workflow tests/Estr.IntegrationTests/WorkflowTests.cs tests/Estr.IntegrationTests/WorkflowInboxPagingTests.cs; rg -n 'BR-' src/Platform/Diagnostics/Estr.Platform.Diagnostics/Application/CreatePing.cs; Get-Content -Encoding UTF8 tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs | Select-Object -Skip 115 -First 19
````
رمز الخروج `0`.
````text
            ["/v1/workflow/preview"] = $"/v1/workflow/preview?documentType={DocumentType}&unitId={root}",
        };
    }
````

</details>

<details>
<summary>51. $path</summary>

````powershell
$path = 'docs/engineering/rule-paths.md'; $resolved = Resolve-Path -LiteralPath $path; $document = [IO.File]::ReadAllText($resolved); $updated = [regex]::Replace($document, '(?m)^\| `POST` \| `/v1/identity/sessions/current/csrf`[^\r\n]+', '| `POST` | `/v1/identity/sessions/current/csrf-scratch` | `signed-in` | Scratch handler | — | Scratch test |'); if ($updated -eq $document) { throw 'Scratch row source not found' }; [IO.File]::WriteAllText($resolved, $updated); rg -n 'csrf-scratch' $path
````
رمز الخروج `0`.
````text
15:| `POST` | `/v1/identity/sessions/current/csrf-scratch` | `signed-in` | Scratch handler | — | Scratch test |
````

</details>

<details>
<summary>52. dotnet</summary>

````powershell
dotnet test --no-restore --project tests/Estr.ArchitectureTests -- --filter-class *ClockRulesTests
````
رمز الخروج `0`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\bin\Debug\net10.0\Estr.ArchitectureTests.dll (net10.0|x64) passed (9s 214ms)
Test run summary: Passed!
  total: 14
  failed: 0
  succeeded: 14
  skipped: 0
  duration: 9s 881ms
````

</details>

<details>
<summary>53. dotnet</summary>

````powershell
dotnet build tests/Estr.IntegrationTests -warnaserror --no-restore
````
رمز الخروج `1`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\PermissionRefusalTests.cs(86,46): error CS0246: The type or namespace name 'ICommandContext' could not be found (are you missing a using directive or an assembly reference?) [C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\Estr.IntegrationTests.csproj]
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\PermissionRefusalTests.cs(84,57): error CS0535: 'PermissionRefusalTests.OpenGate' does not implement interface member 'IAccessGuard.HoldsAnywhereAsync(ICommandContext, string, CancellationToken)' [C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\Estr.IntegrationTests.csproj]
    0 Warning(s)
    6 Error(s)
Time Elapsed 00:00:07.20
````

</details>

<details>
<summary>54. dotnet</summary>

````powershell
dotnet build tests/Estr.IntegrationTests -warnaserror --no-restore
````
رمز الخروج `0`.
````text
  Estr.Platform.Access -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\src\Platform\Access\Estr.Platform.Access\bin\Debug\net10.0\Estr.Platform.Access.dll
  Estr.Api -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\src\Hosts\Estr.Api\bin\Debug\net10.0\Estr.Api.dll
  Estr.IntegrationTests -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\bin\Debug\net10.0\Estr.IntegrationTests.dll
Build succeeded.
    0 Warning(s)
    0 Error(s)
Time Elapsed 00:00:06.49
````

</details>

<details>
<summary>55. powershell</summary>

````powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .work/p1c-checks/run/request.ps1 "dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *GetIsReadOnlyTests --filter-class *PermissionRefusalTests --filter-class *RulePathsTests --filter-class *EndpointAccessTests"
````
رمز الخروج `1`.
````text
  total: 28
  failed: 3
  succeeded: 25
  skipped: 0
  duration: 12s 847ms
Test run completed with non-success exit code: 2 (see: https://aka.ms/testingplatform/exitcodes)
[heavy-lock] released by codex-gpt-6.2-sol
````

</details>

<details>
<summary>56. dotnet</summary>

````powershell
dotnet build Estr.sln -warnaserror --no-restore
````
رمز الخروج `0`.
````text
  Estr.UnitTests -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.UnitTests\bin\Debug\net10.0\Estr.UnitTests.dll
  Estr.IntegrationTests -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.IntegrationTests\bin\Debug\net10.0\Estr.IntegrationTests.dll
  Estr.ArchitectureTests -> C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\bin\Debug\net10.0\Estr.ArchitectureTests.dll
Build succeeded.
    0 Warning(s)
    0 Error(s)
Time Elapsed 00:00:06.94
````

</details>

<details>
<summary>57. powershell</summary>

````powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .work/p1c-checks/run/request.ps1 "dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *GetIsReadOnlyTests --filter-class *PermissionRefusalTests --filter-class *RulePathsTests --filter-class *EndpointAccessTests"
````
رمز الخروج `0`.
````text
Test run summary: Passed!
  total: 28
  failed: 0
  succeeded: 28
  skipped: 0
  duration: 12s 069ms
[heavy-lock] released by codex-gpt-6.2-sol
````

</details>

<details>
<summary>58. dotnet</summary>

````powershell
dotnet test --no-build --project tests/Estr.UnitTests
````
رمز الخروج `0`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.UnitTests\bin\Debug\net10.0\Estr.UnitTests.dll (net10.0|x64) passed (924ms)
Test run summary: Passed!
  total: 266
  failed: 0
  succeeded: 266
  skipped: 0
  duration: 1s 302ms
````

</details>

<details>
<summary>59. rg</summary>

````powershell
rg -n 'Planted\.cs|csrf-scratch|\(scratch\)|OpenGate' tests/Estr.ArchitectureTests/ClockRulesTests.cs tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs tests/Estr.IntegrationTests/PermissionRefusalTests.cs docs/engineering/rule-paths.md; (rg '\.MapGet\(' src/Hosts/Estr.Api/Program.cs src/Platform -g '*Endpoints.cs' -g 'Program.cs' | Measure-Object).Count; (rg '^\| `(POST|PUT|PATCH|DELETE)`' docs/engineering/rule-paths.md | Measure-Object).Count
````
رمز الخروج `0`.
````text
28
26
````

</details>

<details>
<summary>60. git</summary>

````powershell
git add -- docs/engineering/fitness-functions.md docs/engineering/rule-paths.md tests/Estr.ArchitectureTests/ClockRules.cs tests/Estr.ArchitectureTests/ClockRulesTests.cs tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs tests/Estr.IntegrationTests/PermissionRefusalTests.cs tests/Estr.IntegrationTests/RulePathsTests.cs
````
رمز الخروج `0`.
````text
(no output)
````

</details>

<details>
<summary>61. git</summary>

````powershell
git diff --cached --check; git diff --cached --stat; git status --short --branch
````
رمز الخروج `0`.
````text
A  tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs
A  tests/Estr.IntegrationTests/PermissionRefusalTests.cs
A  tests/Estr.IntegrationTests/RulePathsTests.cs
````

</details>

<details>
<summary>62. git</summary>

````powershell
git diff --cached -- tests/Estr.ArchitectureTests/ClockRules.cs tests/Estr.ArchitectureTests/ClockRulesTests.cs tests/Estr.IntegrationTests/PermissionRefusalTests.cs tests/Estr.IntegrationTests/RulePathsTests.cs
````
رمز الخروج `0`.
````text
+
+    public static bool IsWrite(string method) => method is "POST" or "PUT" or "PATCH" or "DELETE";
+}
````

</details>

<details>
<summary>63. git</summary>

````powershell
git diff --cached -- tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs docs/engineering/rule-paths.md docs/engineering/fitness-functions.md
````
رمز الخروج `0`.
````text
+        return fingerprints;
+    }
+}
````

</details>

<details>
<summary>64. dotnet</summary>

````powershell
dotnet test --no-build --project tests/Estr.ArchitectureTests
````
رمز الخروج `0`.
````text
C:\Users\bdalm\estr-workspace\wt\p1c-checks--codex-gpt-6.2-sol\tests\Estr.ArchitectureTests\bin\Debug\net10.0\Estr.ArchitectureTests.dll (net10.0|x64) passed (21s 022ms)
Test run summary: Passed!
  total: 550
  failed: 0
  succeeded: 550
  skipped: 0
  duration: 21s 282ms
````

</details>

<details>
<summary>65. $document</summary>

````powershell
$document = Get-Content -Encoding UTF8 docs/engineering/rule-paths.md; $links = [regex]::Matches(($document -join [Environment]::NewLine), '\[\x60([^\x60]+)\x60\]\(\.\./\.\./(src/[^#]+)#L([0-9]+)\)'); foreach ($link in $links) { $name = $link.Groups[1].Value.Split('.')[-1]; $path = $link.Groups[2].Value; $line = [int]$link.Groups[3].Value; if ((Get-Content -LiteralPath $path -TotalCount $line | Select-Object -Last 1) -notmatch ([regex]::Escape($name) + '\s*\(')) { throw "Handler reference mismatch: $path line $line ($name)" } }; Write-Output "Handler and contract links checked: $($links.Count)"
````
رمز الخروج `0`.
````text
Handler and contract links checked: 27
````

</details>

<details>
<summary>66. git</summary>

````powershell
git diff --cached --name-only; git diff --cached --check
````
رمز الخروج `0`.
````text
tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs
tests/Estr.IntegrationTests/PermissionRefusalTests.cs
tests/Estr.IntegrationTests/RulePathsTests.cs
````

</details>

<details>
<summary>67. rg</summary>

````powershell
rg -n 'v1/organization/legal-entities|v1/diagnostics/pings|v1/lists/.*items|v1/workflow/routes.*versions' tests/Estr.IntegrationTests -g '*.cs' | Where-Object {$_ -match 'Post|Put|CreateAsync|new HttpRequestMessage'}
````
رمز الخروج `0`.
````text
tests/Estr.IntegrationTests\WorkflowTests.cs:255:        Assert.Equal("workflow.revision_reason_required", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions", new { changed.steps, note = "   " })).Code);
tests/Estr.IntegrationTests\WorkflowTests.cs:257:        Assert.Equal("workflow.revision_reason_required", (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions", new { steps = new[] { Step("مدير", "0") } })).Code);
tests/Estr.IntegrationTests\WorkflowTests.cs:259:        Assert.Equal(HttpStatusCode.Created, (await SendAsync(w.Admin, HttpMethod.Post, $"v1/workflow/routes/{route}/versions", new { changed.steps, note = "طلب المالية" })).Status);
````

</details>

<details>
<summary>68. rg</summary>

````powershell
rg -l 'CreatePingAsync\(' tests/Estr.IntegrationTests -g '*.cs'; git diff --check
````
رمز الخروج `0`.
````text
tests/Estr.IntegrationTests\WalkingSkeletonTests.cs
tests/Estr.IntegrationTests\VerifyDetectsTests.cs
tests/Estr.IntegrationTests\TenantIsolationTests.cs
````

</details>

<details>
<summary>69. powershell</summary>

````powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .work/p1c-checks/run/request.ps1 "dotnet test --no-build --project tests/Estr.IntegrationTests -- --filter-class *RulePathsTests"
````
رمز الخروج `0`.
````text
Test run summary: Passed!
  total: 1
  failed: 0
  succeeded: 1
  skipped: 0
  duration: 11s 379ms
[heavy-lock] released by codex-gpt-6.2-sol
````

</details>

<details>
<summary>70. git</summary>

````powershell
git add -- docs/engineering/rule-paths.md
````
رمز الخروج `0`.
````text
(no output)
````

</details>

<details>
<summary>71. git</summary>

````powershell
git diff --cached --check; git diff --cached --numstat; git status --short --branch
````
رمز الخروج `0`.
````text
A  tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs
A  tests/Estr.IntegrationTests/PermissionRefusalTests.cs
A  tests/Estr.IntegrationTests/RulePathsTests.cs
````

</details>

<details>
<summary>72. git</summary>

````powershell
git commit -m "Add phase 1c architecture and API fitness checks"
````
رمز الخروج `0`.
````text
 create mode 100644 tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs
 create mode 100644 tests/Estr.IntegrationTests/PermissionRefusalTests.cs
 create mode 100644 tests/Estr.IntegrationTests/RulePathsTests.cs
````

</details>

<details>
<summary>73. git</summary>

````powershell
git status --short --branch; git show --format=oneline --stat HEAD
````
رمز الخروج `0`.
````text
 .../PermissionRefusalTests.cs                      |  75 ++++++++
 tests/Estr.IntegrationTests/RulePathsTests.cs      |  49 ++++++
 7 files changed, 486 insertions(+)
````

</details>

<details>
<summary>74. التحقق من محتوى التقرير</summary>

````powershell
rg -n 'Planted.cs:1:|changed platform.tenants|Missing rule-paths row|Stale rule-paths row|^  total: (28|266|550)$|^## خلاصة التسليم' .work/p1c-checks/REPORT.md; Get-Content -Encoding UTF8 .work/p1c-checks/REPORT.md -Tail 6
````
رمز الخروج `0`.
````text
٣. أعطى `dotnet build Estr.sln -warnaserror --no-restore` صفر تحذير وصفر خطأ. أعطى أمرا الوحدة والمعمارية `266/266` و`550/550`. أعطى أمر التكامل عبر الوسيط للفئات الأربع `28/28` بعد إزالة ثلاث مخالفات، وأعطت إعادة FF-31 `1/1`.
٤. تبقى مراجعة Opus المستقلة لكل صف ونتيجة. اقتصر تشغيل التكامل على الفئات المحددة في المواصفة بسبب حد الذاكرة.
````

</details>

## خلاصة التسليم

١. أُضيفت FF-28 إلى المعمارية، وFF-29 إلى FF-31 إلى التكامل، ووُثّقت 26 عملية كتابة في `docs/engineering/rule-paths.md`.

٢. أثبتت الاختبارات كشف قراءة الساعة المحظورة، وتغيير جدول أثناء GET، وقبول مستخدم بلا دور، وصفّي المسار المفقود والمتقادم.

٣. أعطى `dotnet build Estr.sln -warnaserror --no-restore` صفر تحذير وصفر خطأ. أعطى أمرا الوحدة والمعمارية `266/266` و`550/550`. أعطى أمر التكامل عبر الوسيط للفئات الأربع `28/28` بعد إزالة ثلاث مخالفات، وأعطت إعادة FF-31 `1/1`.

٤. تبقى مراجعة Opus المستقلة لكل صف ونتيجة. اقتصر تشغيل التكامل على الفئات المحددة في المواصفة بسبب حد الذاكرة.
