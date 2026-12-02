# سجل الليل

- 2026-12-02 08:21:40 المشغّل الليلي بدأ (pid 30324)

## وردية Claude (Opus 5.5) — 2026-12-02 من 08:24

### CI-WIN1
- السبب الجذري من سجل CI `46814029464`: `Assert.Throws() Failure: Exception type was not an exact match · Expected: PostgresException · Actual: NpgsqlException : Exception while reading from stream ---- IOException: Unable to read data from the transport connection: An existing connection was forcibly closed by the remote host.` على خادم PostgreSQL ويندوز يُغلق المقبس عند رفض كلمة المرور فيصل العميلَ «إعادة تعيين» قبل أن يقرأ خطأ `28P01` الذي أرسله الخادم. سباق في النقل على ويندوز، لا في كودنا. الاختباران الوحيدان اللذان يعتمدان على نوع الخطأ عند كلمة مرور خاطئة: `DeploymentRolesTests.cs:59` و`:251` (`grep 28P01|wrong-password|PostgresException)` في `tests/`).
- الإصلاح في الاختبار فقط، دون إضعاف: كل محاولة يجب أن تفشل، ولا تنجح أي محاولة دخول، ويجب أن يُرى رفض الخادم (`28P01` / `PostgresException`) مرة واحدة على الأقل؛ المحاولة التي يقطعها النقل (IOException/SocketException) تُعاد حتى 5 مرات. وفي دورة الصادر: كل دورة تفشل لكل المشتركين، ويُرى رفض الخادم لـ«shabeel» في دورة واحدة على الأقل.
- `dotnet build Estr.sln -warnaserror --artifacts-path artifacts/night` ← `0 Warning(s) 0 Error(s)`
- عبر `heavy-lock.ps1`: `dotnet test --no-build --artifacts-path artifacts/night --project tests/Estr.IntegrationTests --filter-class '*DeploymentRolesTests*'` ← `total: 5 failed: 0 succeeded: 5` (وضع الحاوية)
- `dotnet test --no-build … --project tests/Estr.UnitTests` ← `total: 266 failed: 0` · `… tests/Estr.ArchitectureTests` ← `total: 489 failed: 0`
- لم يُشغَّل محليًا بوضع الخادم الخارجي (يحتاج كلمة مرور الخادم المحلي، والأسرار ممنوعة ليلًا)؛ التحقق على ويندوز من CI بعد الرفع.
