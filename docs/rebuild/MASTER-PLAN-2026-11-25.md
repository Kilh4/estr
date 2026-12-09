# ESTR master plan: finish Phase 0, harden Phase 1, build the data system

Author: master-architect (Ruflo swarm swarm-1795542508505-4c9bq7, task task-1795562703346-3ejkwt)
Date: 2026-11-25. Branch merge/local-into-github, PR #2 open to main.
Status: PLAN ONLY. No repo file was edited, no tool installed, estr_dev / the API / %LOCALAPPDATA%\Estr / ../legacy untouched (legacy read for reference only).
Everything below was derived from reading the files named in the request; where I could not verify a fact (a tool version, a legal period, a PostgreSQL feature) it is marked `[VERIFY]` with the exact way to verify it.

---

## الملخص للمالك (Arabic summary, 10 lines)

1. الخطة ثلاثة أجزاء: (أ) إغلاق بوابة المرحلة 0 كاملة، (ب) إكمال نواة المنصة (المرحلة 1) وتقويتها حتى بوابتها، (ج) تصميم نظام بيانات لإستر بمستوى عالمي.
2. بوابة المرحلة 0 بقي فيها 8 بنود: الهيكل الماشي (Angular والجوال لأندرويد فعليًا وخادم الفرع وCompose كامل)، وحالات ذهبية لـ55 قاعدة (33 مسجلة + 22 تُسجَّل)، وحالات `BR-REQ` لـ24 فصلًا، وتجربة المزامنة، وسؤال وسوم QR، وملفات أونكس، ومراجعة المسرد، ومراجعة Angular والجوال.
3. أنت مطلوب في: ملفات أونكس، وحزمة ZATCA الحالية، وتوقيع محاسب ومدير مشروع، ومراجعة حالات المتطلبات، وموافقتك على الأدوات (JDK 21 وAndroid SDK؛ وJAVA_HOME عندك يشير الآن إلى Java 8).
4. المرحلة 1 تنقصها: محرك الشاشات الكامل، السرية، التفويض الموقّع، الوظائف، التحقق بخطوتين، قائمة الاستثناءات المستقلة، وتقوية: حد الطلبات، OpenTelemetry، النسخ والاستعادة المجرَّبة، سلسلة التوريد، اختبارات الحمل، وختم التدقيق في تخزين WORM.
5. نظام البيانات: نموذج موحَّد للأطراف والأصناف والمراجع، ومعايير PostgreSQL 18 (ثنائي الزمن، تقسيم، قيود تداخل، RLS بثلاث طبقات، سلسلة تجزئة)، ومحرك سلامة وجودة بيانات يومي له مالك وقائمة استثناءات، وتطابقات (الأستاذ المساعد = العام، المخزون = التقييم).
6. «تقرير صحة البيانات» بالعربية يُري أي شركة محتملة مشاكل بياناتها الحالية وكيف يعالجها إستر، فوق مسار تهجير مرحلي (Excel وأونكس وغيرها) بأرصدة افتتاحية مُثبتة ومشغَّل متوازٍ.
7. لا نسحب أعمال المرحلتين 2 و3 للأمام: يدخل الآن أساسات منصة فقط، وكل بند بـADR تعتمده أنت (أول واحد: ADR-022، ثم 15 ADR مسودة حتى ADR-037).
8. الحجم: ~87 نقطة للبوابة 0 (15 شريحة) و~222 نقطة للمرحلة 1 (26 شريحة)؛ لا موعد قبل قياس السرعة ثلاث دورات (خطة التسليم §5).
9. لا نقول «نجح» دون أمر ونتيجته، ولا نلمس estr_dev أو ../legacy، ولا نثبّت شيئًا قبل موافقتك، وكل شريحة يراجعها وكيل لم يكتبها.
10. القرارات المطلوبة منك (10 أسئلة بتوصياتها) في آخر الوثيقة.

---

## 0. Ground truth used by the plan (verified by reading, not assumed)

### 0.1 What exists

| Area | State on 2026-11-25 (source) |
| --- | --- |
| Backend | .NET SDK 10.0.404; 7 platform modules (Access, Audit, Diagnostics, Identity, Lists, Organization, Workflow), 5 building blocks, hosts `Estr.Api` and `Estr.Migrator` only. **There is no Worker host**: `OutboxWorker` (Estr.Persistence/Outbox.cs:98) and `AuditIntegrityWorker` run inside `Estr.Api` (Program.cs:33, AuditModule.cs:26). Compose needs "API, Worker, Migrator, PostgreSQL", so a Worker host must be created (P0-2). |
| Schema | 34 tenant tables in `database/migrations/tenant/0001..0012`, 1 platform migration, 4 invariant files (access, lists, organization, workflow), grants in one shared file `database/grants/tenant.sql` (merge-conflict magnet for parallel slices). **No** `valid_during`, `EXCLUDE`, partitioning, extensions (`btree_gist`, `pg_trgm`), generated columns, `inbox` table, reference-data tables, or custom-attribute registry exist yet. Table names carry no module prefix (the estr-data-postgres skill says `gl_`, `wf_`; reality is `approval_requests`, `choice_items`). Every table has `tenant_id` + RLS `app.tenant_id` (second wall) inside schema-per-tenant. |
| Tests (STATE, run 2026-11-25, CI run 45504733660) | build 0 warnings; unit 155, fitness 60, integration 123 (Testcontainers PG 18.7), golden 11 cases = 1 pass / 10 "not built". CI: linux, windows, web, contracts all green. |
| Golden | `golden/` has 10 case files (kernel BR-MNY01-04, workflow BR-WF17, contracting, equipment, project-control x2, zatca) plus EXAMPLE.case.yaml (11 loaded by GoldenTests) + `_recorded/` evidence for 33 BR ids (index.json: 173 BR ids total, 33 recorded). **No `*.case.yaml` exists for any of the 33 recorded rules.** |
| Web | Angular 22.3.0, `web/src` = 444 lines in total: api-client.ts, main.ts, `screen-engine/{field-rules,screen-renderer}.ts`, 3 node tests, 1 Playwright test that has **never been run**. One screen contract `contracts/screens/workflow.decision.screen.json` (with `fieldRules`). |
| Desktop | WPF with a `ScreenEngine` folder (Codex dd3b128, "approved with notes", F8). Smoke for slices 11-15 never run. Dead ctor at `MainViewModel.cs:214` still to remove. |
| Mobile / deploy / ops / device-agent | `mobile/`, `deploy/`, `ops/`, `device-agent/` are **empty directories**. |
| Machine (checked with version commands, read-only) | node v26.13.0, npm 11.20.0, dotnet 10.0.404, Docker 29.9.3 + Compose v5.7.1 (works), Python 3.14.0, git 2.52, **java 27.0.1** on PATH but `JAVA_HOME` = Eclipse Adoptium **JRE 8** (Gradle/AGP will fail), **no** Android SDK/adb/ANDROID_HOME, **no** cargo/rustc, **no** psql on PATH, `gh` not on PATH of this shell (STATE says 2.105.0 installed; needs a new shell or PATH fix). |

### 0.2 Open / proposed ADRs and what they block

| ADR | Status | Blocks in this plan |
| --- | --- | --- |
| ADR-branch-server-os | **Open** (owner) | P0-6 final form, Phase 7. Recommendation already in the ADR: Linux LTS + Docker Engine. |
| ADR-approval-auto-and-postpone | **Open** (3 owner questions) | P1-28b (auto-approval, postpone, leave auto-delegation). Everything else in workflow/delegation proceeds. |
| ADR-017 numbered SQL migrations, ADR-020 audit anchors, ADR-021 migration-repairs | Proposed (tech lead) | Accepting them is a precondition for P1-18/P1-29 changes. Owner can accept or name the tech lead. |
| ADR-019 Onyx import from files | Proposed until the first file | P0-12; Phase 8 adapter shape. |
| ADR-zatca-egs-units | Proposed (owner), QR 7-9 question open | P0-11; Phase 7 invoicing. |
| ADR-parallel-run-bounds | Proposed | Phase 8; referenced by C4. |
| ADR-016, 018, password-hashing, ui-stack-review | Accepted | no block |

### 0.3 Working rules this plan imposes on the swarm (so parallel agents do not collide)

1. **Single-writer files (lead only):** `Estr.sln`, `Directory.Packages.props`, `Directory.Build.props`, `src/Hosts/Estr.Api/Program.cs`, `.github/workflows/ci.yml`, `docs/rebuild/STATE.md`, `docs/rebuild/tech-debt-register.md`, `docs/glossary.md`, `docs/engineering/{fitness-functions,dependencies}.md`. An agent that needs a line there puts the exact patch in its report; the lead applies it in an integration commit. (P1-18 first splits `database/grants/tenant.sql` into `database/grants/tenant/<module>.sql` so grants stop colliding.)
2. **Migration numbers are reserved up front** (table in section 4.3) so two agents never create the same `00NN_`.
3. **Every slice has a writer and a different reviewer.** The reviewer re-runs the commands and quotes output; "read the code" is not a review (constitution 10).
4. **Glossary first:** a new term enters `docs/glossary.md` (lead-applied) before it enters code.
5. **Owner-machine actions** (apply 0011/0012 to `estr_dev`, delete the duplicate private key in the MSIX folder, set `Estr__Audit__*` env vars) are listed for the owner; no agent touches them.
6. **No `npx @claude-flow/cli ... memory store` was run** (it would download packages; "no installs"). The lead can store the decisions after this plan is accepted.

---

# PART A. Complete the Phase 0 gate

Gate (MASTER-PROMPT row 0): a golden case for every BR in phase 2-3 scope; one case at least for every chapter of requirements-v2.md; sync spike result in an ADR (accept/reject/compensate); plus delivery-plan §3 addition: the walking skeleton succeeds on the four clients and the four spikes are in ADRs. STATE "ما بقي" has 8 items; item 5 (ZATCA SDK spike) is done except the QR tag question.

Phase 0 is closed only when STATE.md carries a gate row with each command below and its real output, an owner/accountant signature column filled, and an independent reviewer's verdict.

## A1. Walking skeleton on Angular, Capacitor Android, branch server and Compose (STATE item 1)

The skeleton command is `diagnostics.ping.create` (exists in API, WPF already uses it). "Succeeds" = sign in, send ping with `Idempotency-Key`, see the audit sequence number, replay returns the same result, and the outbox event is dispatched.

### P0-2 Worker host, images, Compose stack (API, Worker, Migrator, PostgreSQL) — 8 pts
Deliverables
- `src/Hosts/Estr.Worker` (new host): runs `OutboxWorker`, `AuditIntegrityWorker` and the future DailyWatchRunner; `Estr.Api` gets a config switch `Estr:Workers:InProcess=false` (default true in dev so the owner's current workflow does not change; false in Compose). One-line `Program.cs` edit by the lead.
- `deploy/docker/{Api,Worker,Migrator}.Dockerfile`: multi-stage, `mcr.microsoft.com/dotnet/aspnet:10.0` runtime, non-root user, read-only root filesystem, `HEALTHCHECK`, no secrets in layers, `.dockerignore`.
- `deploy/compose/compose.yaml`: services `postgres` (postgres:18, named volume, data checksums on, healthcheck `pg_isready`), `migrator` (one-shot: `apply` then `verify`; `restart: "no"`), `api` and `worker` (`depends_on: migrator: condition: service_completed_successfully`), an internal network, only `api` published. Secrets by Compose `secrets:` files generated by `deploy/compose/make-secrets.ps1` into a git-ignored folder (never env vars, never committed; closes TD-010 for the container path by using a SCRAM verifier created at role creation).
- `deploy/smoke.ps1` (Windows) and `deploy/smoke.sh` (Linux CI): sign in, ping twice with the same key, assert one audit line, assert outbox `dispatched_at` set by the **worker container**, run `verify` inside the migrator image.
Slices: (a) Worker host + tests (`HostCompositionTests`: FF-15-style check that Worker references no Api assembly); (b) Dockerfiles; (c) Compose + smoke + CI job `compose` (linux, `docker compose up --wait`).
Verify (exact):
```
dotnet build Estr.sln -warnaserror
dotnet test --project tests/Estr.ArchitectureTests
docker compose -f deploy/compose/compose.yaml config -q
docker compose -f deploy/compose/compose.yaml up -d --build --wait
docker compose -f deploy/compose/compose.yaml ps --format json
pwsh deploy/smoke.ps1
docker compose -f deploy/compose/compose.yaml run --rm migrator verify
docker compose -f deploy/compose/compose.yaml down        # volume kept
docker compose -f deploy/compose/compose.yaml up -d --wait  # data survives restart
docker compose -f deploy/compose/compose.yaml down -v
```
Exit evidence: `ps` shows api/worker/postgres `healthy`, migrator `exited (0)`; smoke prints `http ping: 201`, `replay: same id`, `audit lines: 1`, `outbox dispatched by worker: 1`, `verify: ok (migrations, RLS, audit chains, invariants)`; after restart the audit line is still there; CI job green.
Tools: none new (Docker 29.9.3 and Compose v5.7.1 present). Optional later: Trivy image scan (see P1-37).
Human: none.

### P0-3 OpenAPI and generated clients (TD-002) — 5 pts
Deliverables: API emits an OpenAPI 3.1 document at build (`Microsoft.AspNetCore.OpenApi`, in the framework, no extra package; `Microsoft.Extensions.ApiDescription.Server` for build-time emit is one package: owner approval). `tools/openapi-codegen/` generates (1) a TypeScript client into `web/src/api/` (`openapi-typescript` + `openapi-fetch`, both MIT) and (2) the C# `Estr.ApiClient` (Microsoft Kiota, MIT). CI step fails if the generated files are stale (same pattern as design tokens `--check`).
Verify: `dotnet build Estr.sln -warnaserror`, `node tools/openapi-codegen/build.mjs --check`, `npm --prefix web run lint`, `dotnet test --project tests/Estr.UnitTests`.
Exit: stale-client check red when an endpoint changes and green after regeneration (demonstrate both).
Human: approve the 3 dependencies (one yes/no, owner question 3).

### P0-4 Angular walking skeleton + Playwright run — 5 pts
Deliverables: sign-in page (cookie + CSRF token as the API requires; no token in `localStorage`), "Ping" screen rendered from `contracts/screens/diagnostics.ping.screen.json` by the Angular screen engine, shows audit seq; error states in Arabic; RTL; tokens only (FF-18). Playwright e2e against the real API + Testcontainers/Compose PG (not mocks): sign-in, ping, replay, wrong password -> Arabic message, 401 -> redirect.
Verify:
```
npm --prefix web ci
npm --prefix web run lint
npm --prefix web test
npm --prefix web run build
npx --prefix web playwright install chromium     # tool install, needs approval
npm --prefix web run test:browser
node tools/design-tokens/build.mjs --check
```
Exit: Playwright prints `N passed` (N >= 5) with the browser version; build size recorded; a Playwright trace/screenshot attached; CI `web` job runs `test:browser` on ubuntu with cached browsers.
Tools: Playwright browser build matching `@playwright/test` 1.65.1 (`chromium`, ~170 MB, installed to `%LOCALAPPDATA%\ms-playwright`). No other tool.
Human: none.

### P0-5 Capacitor Android, built for real — 8 pts
Deliverables: `mobile/` Capacitor project that wraps the same `web/` build (`webDir: ../web/dist/...`), `capacitor.config.ts` (HTTPS only in release; cleartext only in a debug network-security-config for `10.0.2.2`/LAN), Android project generated by `npx cap add android`, release hardening (`android:allowBackup="false"`, `usesCleartextTraffic=false` in release, WebView debugging off in release, `exported=false` except the launcher activity, no `allowNavigation` wildcard), device-token storage in Android Keystore via a secure-storage plugin (dependency line + licence required; resolves TD-020 for mobile), `applicationId` fixed once (owner question 8: it cannot change after publishing).
Slices: (a) project + debug APK; (b) run on emulator/device against the Compose stack (`10.0.2.2:<port>` for emulator, LAN IP for a real phone); (c) release-config review; (d) CI job `android` (ubuntu, `actions/setup-java` Temurin 21, Android SDK via the official command-line tools, Gradle wrapper) uploading `app-debug.apk` as artifact.
Verify:
```
npm --prefix mobile ci
npm --prefix web run build
npx --prefix mobile cap sync android
cd mobile\android; .\gradlew.bat --version        # must print JVM 21 (not 8, not 27)
.\gradlew.bat assembleDebug
& "$env:ANDROID_HOME\build-tools\<ver>\aapt2.exe" dump badging app\build\outputs\apk\debug\app-debug.apk
adb devices
adb install -r app\build\outputs\apk\debug\app-debug.apk
adb shell am start -n <applicationId>/.MainActivity
adb exec-out screencap -p > artifacts\mobile-ping.png
adb logcat -d -s Capacitor:*
docker compose -f deploy/compose/compose.yaml exec postgres psql ... -c "select seq, action from t_*.audit_log order by seq desc limit 3"   # ping from the phone is in the audit log
```
Exit evidence: `BUILD SUCCESSFUL`, the APK badging output (package, versionName, minSdk/targetSdk), a screenshot of the ping result, and the audit line whose `session_id` is the phone session. Statement in STATE: "Android: built and run on <emulator/device model + API level>; iOS: NOT tested (no macOS)". Never claim iOS.
Tools (exact; versions to read from the registries at install time because the Capacitor major decides the Android API level):
- Temurin JDK 21 LTS (winget `EclipseAdoptium.Temurin.21.JDK`) and set user `JAVA_HOME` to it (today it points to JRE 8, which breaks Android Gradle Plugin; Java 27 on PATH is too new for AGP).
- Android command-line tools (`cmdline-tools;latest`, zip from developer.android.com) installed under `%LOCALAPPDATA%\Android\Sdk`, then `sdkmanager "platform-tools" "platforms;android-36" "build-tools;36.0.0" "emulator" "system-images;android-36;google_apis;x86_64"` [VERIFY: the compileSdk of the chosen `@capacitor/android` major, read from `node_modules/@capacitor/android/capacitor/build.gradle` after `npm ci`; install exactly that platform]. `ANDROID_HOME` and PATH (`platform-tools`, `cmdline-tools\latest\bin`).
- Gradle: the wrapper in the generated project downloads its own Gradle (network).
- Emulator needs Windows Hypervisor Platform / virtualization (the machine just enabled virtualization for Docker/WSL; confirm after the reboot). A **real Android phone with USB debugging** removes the emulator need entirely; owner question 2 asks which.
- Android Studio is NOT needed (recommend command-line only: ~6-8 GB less).
Human: owner approves the tool list; chooses emulator or phone; gives `applicationId` (reverse domain).

### P0-6 Branch-server skeleton (site compose) — 5 pts (final form blocked by ADR-branch-server-os)
Deliverables: `deploy/branch/compose.yaml` = the same `api` image with `Estr:Role=Site`, its own PostgreSQL, a `site-sync` placeholder worker that only reports `lastSyncAt`; FF-15 test `BranchServerCompositionTests` (the Site composition root references no ZATCA module and holds no signing keys); `ReadinessIndicator` stub returning "days of offline capacity" from the authority expiry table (real values arrive with P1-23).
Verify: `dotnet test --project tests/Estr.ArchitectureTests`; bring up center stack and site stack on different ports/projects (`docker compose -p center ...`, `-p site-a ...`); run the ping against the site with the center stack stopped (offline), then bring the center up and check the site's outbox drains (this is the data feed for the spike P0-7).
Exit evidence: output of the two `ps`, the offline ping `201` while center is down, outbox pending count before/after reconnect.
Tools: none required. Optional realism: WSL2 Ubuntu 24.04 LTS distro (`wsl --install -d Ubuntu-24.04`) to run the same compose under real Linux + Docker Engine, the ADR's recommended target. STATE shows `wsl --install --no-distribution` done; adding a distro is a tool install -> ask.
Human: owner decides ADR-branch-server-os (recommend Linux LTS + Docker Engine). The researcher agent must read Docker's current subscription terms from docker.com and quote them in the ADR (no memory-based claim about licensing).

## A2. Golden case for every BR in phase 2-3 scope (STATE item 2)

Fix the scope first (P0-8a), from `golden/_recorded/index.json` and `legacy/docs/business-rules.md`:

| Phase | BR ids | count | Evidence recorded today |
| --- | --- | --- | --- |
| 1 equivalence (legacy approvals; mapped onto BR-WF*) | BR-P01..P08 | 8 | yes (approvals5) |
| 2 accounting | BR-AC01..05, BR-GL01..10, BR-CL01..04, BR-BK05 | 20 | yes (accounts5, gl9, close5, bankops8) |
| 2 accounting, not yet recorded | BR-R01-02 (ageing5), BR-FI01..07 (fi6), BR-AU01-02 (audit14) | 11 | **no** |
| 3 tender/cost/procurement | BR-M01..03 (matching5), BR-F06, BR-F07 (costs4, meaning-based) | 5 | yes |
| 3, not yet recorded | BR-F01..F05 (costs4/control5), BR-PC01..03 and BR-PT01..03 (control6) | 11 | **no** |
| **Total** | | **55 = 33 recorded + 22 to record** | |

Out of scope for the gate (listed so nobody adds them silently): BR-C01-05 (phase 4), BR-RT, BR-CU, BR-BK01-04/06, BR-CF, BR-DP, BR-FL, BR-HR/TS (phases 4-6). If the owner wants them in, that is a scope change (MASTER-PROMPT line 106).

### P0-8 Cases for the 33 recorded rules — 8 pts
Deliverables: `tools/golden-extractor/emit-cases.cjs` (new) generates `golden/<domain>/BR-xxx.case.yaml` **from the recorded traces** (never hand-typed expected values: AGENTS "never"), names from the glossary, `status: recorded`, `source.test` = legacy test file, `difference:` filled where requirements-v2 overrides legacy; `docs/business-rules/{accounting,ledger-controls,close,matching,project-cost}.md` entries (BR id, rule, legacy source, golden path, status "pending phase"); `docs/rebuild/phase23-scope.json` (the table above as data); `tests/Estr.GoldenTests/GoldenCoverageTests.cs`: fails when an id in scope has no case file or a file fails `golden/schema/case.schema.json`. BR-F06/F07 are extracted by meaning from costs4/flow3 (no test names them: index.json `testsNamingTheRule: []`), so each carries `evidence: by-meaning` and goes to the accountant first.
Rule: if a legacy result looks accounting-wrong, the case is written with BOTH results in `difference` and flagged; do not copy and do not fix (MASTER-PROMPT "متى تتوقف").
Verify:
```
node tools/golden-extractor/emit-cases.cjs --recorded golden/_recorded --scope docs/rebuild/phase23-scope.json --out golden
python tools/reference-calcs/verify_cases.py
dotnet test --project tests/Estr.GoldenTests
```
Exit: `verify_cases.py` -> `schema_invalid: 0`; GoldenTests prints `loaded 55+ cases ... coverage: 33/55 present` at this step, never "pass" for unbuilt behaviour; each case lists the exact legacy trace line numbers it came from.
Human: accountant reviews and fills `approved_by` for the accounting cases (owner question 9); project manager reviews BR-F*.

### P0-9 Record and write the 22 missing cases — 8 pts
Deliverables: run the extractor on the unrecorded tests: `--files ageing5,fi6,audit14,control5,control6,costs4` (read-only against `../legacy`, hermetic), then `emit-cases.cjs`. BR-ZTC01 stays `needs_example` until P0-11.
Verify: same three commands + `node tools/golden-extractor/extract.cjs --legacy ../legacy --out golden/_recorded --files ageing5,fi6,audit14,control5,control6,costs4` (record the printed `pass N fail M`).
Exit: `GoldenCoverageTests` -> `coverage: 55/55`; `_recorded/index.json` shows 55 recorded.
Human: accountant signs the 22 (batch review pack `docs/rebuild/owner-review/golden-accounting-pack.md`, Arabic, one page per family).

## A3. A BR-REQ case per chapter of requirements-v2.md (STATE item 3)

requirements-v2.md has 24 sections: 1-13, 12-ب, 14-23. Chapters 14 and 15 are decisions/open questions (no numbers) and chapter 23 is a UI decision; they get a **decision-register case** (`kind: decision`) so the "one case per chapter" gate is literal and honest.

### P0-10 BR-REQ pack — 13 pts (4 sub-slices)
Deliverables
- `docs/business-rules/requirements.md`: `BR-REQ-01..BR-REQ-23 (+12B)` rule text per chapter.
- `golden/requirements/BR-REQ-NN-*.case.yaml` with numbers computed by an extended `tools/reference-calcs/estr_ref.py` (independent reference, then reviewed by hand by the domain person). Planned computable cases (at least one each): 1 org (permission coverage by tree); 2 cost plan threshold ratios (alert under first, block over second, per department; the SAR 100,000 "السفتي" example); 3 equipment cost by ownership (rent, owned-paid depreciation + operating, financed interest + depreciation); 4 downtime reasons and partial days decision; 5 payment-order score with exposed weights; 6 drawings as partner current account and "unclassified spend" report; 7 end-of-service settlement; 8 spare-part tree path; 9 scenario as choice list with mandatory fields per option; 10 AI never approves (policy case); 11 rent-out responsibility matrix and equipment P&L; 12 vehicle custody/fuel policies/violation resolver (holder at violation time); 12B PO/variation/cancellation/suspension/subcontract (profit per PO); 13 four-layer engine (BR + route + daily watch + score); 16 (size, cost-plan overrun by ratio, billing/retention/advance, approval ladder per department, procurement policy per category, project lifecycle tender->award); 17 (tender price build-up, subcontract 4 payment ways, emergency purchase by authority, 5 rent patterns incl. breakdown deduction, overtime rule); 18 (document types and confidentiality, correspondence deadlines, period close roles, fixed-asset approval path); 19 (payroll cycles/WPS, end-of-service by policy vs labour law vs waiver, supplier blocking, delegation without escalation); 20 (inventory behaviours, diesel policy, surplus disposal, claims file, insurance); 21 (indirect cost allocation by duration or headcount, revenue recognised at invoice vs IFRS 15 note, monthly accrual with reversal, SAR only); 22 (guard log minimal, head-office tasks, data sources); 14/15/23 decision register cases.
- **No guessing:** where a number needs a parameter the documents do not contain (labour-law end-of-service tiers and caps, WPS file format, VAT treatment of a rent-out, payment-order weights, overtime caps), the case is written `status: needs_example` with the exact question in `difference`, and the owner/accountant/HR answers it. Nothing is invented.
- Owner review pack `docs/rebuild/owner-review/br-req-pack-<batch>.md` in Arabic: per chapter one page: the scenario in the owner's words, the numbers, expected result, and "اعتمد / عدّل / ارفض". Four batches of ~6 chapters so the owner is not asked to read 24 pages at once.
Slices: (a) schema extension for `kind: decision|fitness` + chapters 1-6; (b) 7-13/12B; (c) 16-19; (d) 20-23 + 14/15 + pack assembly.
Verify: `python tools/reference-calcs/verify_cases.py` (no `mismatch`), `dotnet test --project tests/Estr.GoldenTests` (coverage line `requirements: 24/24 chapters have a case`), `GoldenCoverageTests` extended with `RequirementsCoverageTests` (parses the `## N.` headings of `../estr-rebuild-kit/docs/requirements-v2.md` copied to `docs/requirements-v2.md`; fails on a chapter without a case).
Exit: 24/24 chapters with a case file; list of `needs_example` items with their question; **owner decision per chapter recorded in the pack** (this is the human gate: "اعرضها على المالك قبل البناء عليها").
Human: the owner (all chapters), accountant (money chapters 2,3,5,6,7,11,17,19,20,21), project manager (2,4,8,12B,13,16), HR/legal counsel for end-of-service and labour-law items.

## A4. Sync spike: two sites, `dependency_check`, `merge_policy`, plus its ADR (STATE item 4)

### P0-7 Spike — 13 pts (8 + 5)
Design (from estr-sync-integrity §2-3, constitution 12-14): three real PostgreSQL instances (center, site A, site B) via Testcontainers (no fakes), operation envelope `operation_id (uuid v7), site_id, seq, depends_on[], dependency_check (name from a registry, never raw SQL), merge_policy (accept|park|reject|compensate), schema_version, created_at (display only)`. Resequencer at the center per site by `seq`; `inbox` table keyed by `operation_id`.
Scenarios, each a test in `tests/Estr.IntegrationTests/Spikes/SyncSpikeTests.cs`:
1. duplicate delivery x3 -> one effect; 2. out-of-order -> parked then released; 3. missing dependency -> parked -> timeout -> exception item with owner; 4. closed period at center -> `reject` with Arabic reason and compensating note, no ledger write; 5. site issues stock the center finds negative -> `compensate` (adjustment entry, exception raised), never last-writer-wins; 6. approval inside a signed authority applied locally then ratified; authority expired while offline -> `park`; above limit -> `reject`; 7. two sites writing the same record -> second is rejected as an ownership violation (design rule: one owner per record); 8. site offline 3 days with 5,000 operations -> catches up, zero duplicates, zero loss (counts and a batch hash total compared on both sides); 9. clock skew +/- 6 h between sites -> ordering unchanged (seq decides, timestamp is display); 10. uncertain outcome (connection cut after send) -> query-before-resend.
Measured and recorded in the ADR: apply throughput ops/s, p95 latency per operation, max resequencer queue, memory, and the cost of `FOR UPDATE` on the commitment row under 30 simulated sites (the Phase 7 load figure's first estimate).
Deliverables: `tools/spikes/sync/` (harness), `docs/adr/ADR-sync-protocol.md` (accept / reject / compensate matrix per operation kind, registry of `dependency_check` names, decision that v1 has **no multi-writer records** so no version vectors until a real need, retention of `inbox` keys >= license grace days), updated `docs/engineering/fitness-functions.md` FF-12 inputs (lead).
Verify: `dotnet test --project tests/Estr.IntegrationTests --filter "FullyQualifiedName~SyncSpike"` with output `total: N failed: 0`; the harness prints a metrics table that is pasted into the ADR.
Exit: ADR status `proposed` with measured numbers + owner acceptance (gate says "نتيجة مسجلة في ADR (قبول، رفض، تعويض)").
Tools: none. Human: owner reads the 1-page ADR summary and accepts or rejects.

## A5. ZATCA QR tags 7-9 (STATE item 5 remainder)

### P0-11 — 3 pts, blocked on a human file
Problem (ADR-zatca-egs-units): SDK 3.0.8 puts public key at tag 7, R at 8, S at 9 and its validator enforces that order; the published guidance the ADR cites differs. We must not guess.
Plan: (1) researcher agent reads ZATCA's current Security Features / XML Implementation Standards from zatca.gov.sa and records the exact tag table with page and version; (2) owner downloads the current SDK (3.4.8 per STATE; 4.0.0 is pre-release) from the ZATCA developer portal, or authorises the agent to download it from the official portal; (3) extend `Spikes/ZatcaSdkSpikeTests` with a test that builds the QR with both orderings and runs the SDK validator for the pinned version; (4) update ADR "نتائج التجربة" and `golden/zatca/qr-tags-7-9.case.yaml` produced from the SDK output (not typed).
Verify: `pwsh _transfer\zatca-validate.ps1` equivalent now under `tools/spikes/zatca/validate.ps1` printing `[QR] PASSED` for the right order and `FAILED` for the other; `dotnet test --project tests/Estr.UnitTests --filter Zatca`.
Exit: ADR states the tag order with the SDK version and standard page; BR-ZTC01 moves from `needs_example` to `recorded`.
Tools: a JDK the SDK validator accepts (the earlier run used Java 11): Temurin JDK 11 installed side by side, **not** set as default (`JAVA_HOME` stays 21 for Gradle). Ask.
Human: SDK zip or permission; none else. Does not block the build (ADR says so).

## A6. Onyx read (STATE item 6)

### P0-12 — 3 pts, blocked on files (ADR-019)
What to request from the owner (exact):
1. Preferred, easiest: CSV/Excel exports from Onyx of (a) trial balance for the last closed year and the current year, (b) general-ledger lines for one full month with document numbers, (c) supplier and customer master with balances, (d) item master and stock balances, (e) project/cost-centre list, (f) fixed-asset register, (g) open purchase orders. Include the Onyx screen/report names and the export date.
2. If only the database can be given: Oracle Data Pump `.dmp` (not raw `.dbf`), with: Oracle version, source schema name, character set (`select value from nls_database_parameters where parameter='NLS_CHARACTERSET'`), the `expdp` command used, and `select table_name, num_rows from user_tables order by 2 desc` output.
3. A statement of who may see the files (they contain employee identity and salary data: classify as restricted) and that they stay on the owner machine.
Deliverables on arrival: SHA-256 and row counts per file (batch totals), `docs/rebuild/onyx-inventory.md` (table list, counts, key columns, date range, encodings, Arabic-digit and Hijri-date findings, duplicate parties by identifier), and a first data-health profile (feeds C4). Nothing about Onyx's schema is written before seeing it (ADR-019).
Verify: `Get-FileHash -Algorithm SHA256 <files>`, `node tools/data-migration/inventory.mjs <folder>` (new, read-only), output pasted in the inventory.
Tools: only if `.dmp`: Oracle Database Free container image (`container-registry.oracle.com/database/free`) restored in an isolated container, read-only afterwards. Licence must be checked from Oracle's page first (ADR-019). Ask when the file arrives.
Human: the owner supplies files.

## A7. Glossary review (STATE item 7)

### P0-13 — 2 pts, blocked on two people
Deliverables: `docs/rebuild/owner-review/glossary-review.md` — every glossary row (96 lines today) grouped by reviewer: accountant (Money, Quantity, UnitPrice, Currency, RoundingPolicy, JournalEntry, ReversalEntry, FiscalPeriod, ControlAccount, tax, retention, advance, LD, EOT, certificate), project manager (Project, WBS, CostCode, DistributionCode, CostPlan, CPM terms, VariationOrder, SourceOfSupply, ThreeWayMatch), procurement, plus the new data-system terms from Part C (Party, PartyRole, Item, UoM, MeasureDefinition, Finding, Reconciliation, DatedPolicy...), columns "agree / change / reason". The lead applies agreed changes; header gets `reviewed by <role> on <date>`.
Verify: `git diff docs/glossary.md` is the review result; `rg -c "^\|" docs/glossary.md` before/after; `dotnet test --project tests/Estr.ArchitectureTests` (naming tests, if added, stay green).
Exit: sign-off lines for accountant and project manager. Human: names of the two reviewers and a date (owner question 9).

## A8. Angular and mobile independent review (STATE item 8)

### P0-14 — 3 pts (reviewer who did not write P0-3..P0-5)
Checklist: constitution 1 (no rule in the UI; every validation repeated on server), FF-17/18, a11y (RTL, keyboard order, focus ring, `prefers-reduced-motion`, contrast 4.5:1 light/dark, an automated axe-core run through Playwright: dev dependency `@axe-core/playwright`, MIT, ask), security (CSP header, no token in storage, CSRF handling, `npm audit` result, Capacitor config items listed in P0-5(c), Android manifest dump), supply chain (`npm ls --all` licences vs `docs/engineering/dependencies.md`), performance (bundle budget: initial < 250 kB gzipped to be confirmed against the 131.93 kB main measured in CI), parity (same screen contract -> same field states in WPF and Angular).
Verify: reviewer re-runs every P0-3/4/5 command and quotes output; adds `npm --prefix web audit --omit=dev`, `npm --prefix web audit signatures`, `npm --prefix web ls --all`, `& $aapt dump xmltree app-debug.apk AndroidManifest.xml`.
Exit: written verdict with findings F1..Fn fixed or registered in TD.

## A9. Phase 0 gate closure

### P0-15 — 2 pts (lead)
STATE.md: gate row 0 -> "ناجحة" only if every item above has its evidence: skeleton on 4 clients (Angular, Android, WPF [existing], branch), golden coverage 55/55 + 24/24, sync ADR with numbers, QR ADR, Onyx inventory, glossary sign-off, review verdict, owner signature. Anything not provable stays "لم يُختبر" with the reason. PR #2 updated; CI green on linux, windows, web, contracts, compose, android.
Verify: the full command block in section 4.4.

---

# PART B. Phase 1 platform core: finish it and make it stronger

Phase 1 (MASTER-PROMPT row 1) builds: identity, org tree + departments + jobs, hierarchical permissions, confidentiality levels, signed delegation, the return and partial-decision cycle, choice lists, audit, screen engine. Gate: tenant isolation and RLS architecture test; no privilege escalation; return -> respond -> decide works; hash-chained audit works. Delivery plan §3 adds: a route with no approver is found before sending; the creator cannot approve; FF-05 RLS coverage, FF-06 outbox in the same transaction, FF-07 no approval rule in code; staged import (slice 9), batch totals (10), `ExplainedResult` (11).

## B1. Inventory: required vs built

| Required | Built (slice, evidence) | Missing / weak | Slice that closes it |
| --- | --- | --- | --- |
| Identity | 8: sessions, PBKDF2-600k, lockout doubling, CSRF, device tokens, password history; BR-SEC02/03/05/06/10 matched to legacy values | MFA/TOTP + recovery codes + sealed secret (BR-SEC04), allowed addresses, mandatory steps, rate limit, discovery alert (BR-SEC01/07/08/09: TD-022); device token only in memory (TD-020); `AllowedHosts:*` and unbounded tenant cache (TD-008, TD-013); DB role password sent as DDL text (TD-010); session not bound to the DB (TD-035) | P1-25, P1-26 |
| Org tree | 9: three axes, closure table `org_unit_paths`, moves history, legal entities, BR-ORG01-07 | rename/reopen/disable (TD-027); 404-vs-422 on a bad unit in the path (TD-025); **departments and jobs**: only `org_functions` + roles exist; no `JobPosition` although the glossary defines it ("permission belongs to the job, not the person") | P1-24 |
| Hierarchical permissions | 10: role x unit assignment, no escalation (BR-ACC02), RLS `unit_scope`, 404 outside place | approval limit by amount on assignment (TD-028), six money classes (TD-029), custom role edit/disable (TD-032), grant removal (TD-018), bitemporal "who could do what as of D" (assignments are start/end + revoke stamp, not `valid_during`), `unit_visible` cost per row (TD-039), module boundary on tables (TD-014/036) | P1-18, 19, 21 |
| Confidentiality levels | **nothing** (`app.confidentiality` never set; TD-030) | clearance, policy, secret-read log | P1-22 |
| Signed delegation | **nothing**; OnBehalfOf has no UI and no "done in your name" screen (TD-031; BR-AUD07 API exists) | signed authority, limits per money class, expiry <= 180 days, no re-delegation, offline verification | P1-23 |
| Return -> respond -> decide | 15: BR-WF15/16/17, event v2 | TD-045 (class and person ceiling), TD-046 (parallel, for-info, claim), TD-047/051 (SLA, escalation, business-day calendar), TD-052 (event version registry), BR-WF18 zero-priced document | P1-21, P1-28 |
| Choice lists | 12: 3 levels, behaves-like, product guard, BR-LST01-10 | TD-041 (per-project reference sets), TD-042 (dated import), TD-043 (WPF write), TD-044 (English names) | P1-31, 33, 16d |
| Audit | 11: hash v2, anchors, integrity runs, BR-AUD01-12 | TD-033 failure -> urgent exception, TD-034 incremental check, WORM store, TD-016 index on `max(seq)` | P1-20, 27, 29 |
| Screen engine | `fieldRules` + 1 screen + Angular renderer (69 lines) + WPF `ScreenEngine` from Codex dd3b128 (approved with notes); catalog converted to 978 `converted-unreviewed` | slice 16 proper: grid editor, picker, tabs, dirty-guard, conflict diff, parity vectors, admin screens; TD-003, TD-004 | P1-16 |
| Staged import / batch totals / ExplainedResult | `ExplainedResult.cs` exists in Kernel; nothing else | import framework, batch + hash totals, FF-09 | P1-33, P1-34 |
| Fitness functions | FF-01..04, FF-07, FF-17, FF-18 (tokens), FF-19 (ESTR0001) exist; FF-06 exists as an integration test; RLS coverage is checked by `verify` and an integration test | FF-05 as a build-time test in the architecture suite, FF-09, FF-10; **two rows are numbered FF-18** (tokens and screen parity) -> renumber parity to FF-20 | P1-17, 18, 34, 40 |

## B2. Open tech debt in Phase 1 scope, with disposition

Do inside Phase 1 (closed, or consciously re-dated, by the gate): TD-002 (P0-3), TD-003 (P1-16), TD-004 (tier A screens only, P1-16d), TD-005/015/023 (P1-35), TD-008/013 (P1-25b), TD-009/033/050 (P1-27), TD-010/035 (P1-25b), TD-011 (re-verify the key is bound to path + actor: P1-17), TD-012 (FF-02 over method bodies, load Desktop/Migrator: P1-18), TD-014/036 (P1-18; **must precede the first Phase 2 module**), TD-016 (P1-20), TD-018/019 (P1-19), TD-020 (P1-25a), TD-022 (P1-25/26), TD-025 (P1-17), TD-027 (P1-24), TD-028/029/045 (P1-21), TD-030 (P1-22), TD-031 (P1-23), TD-032 (P1-21), TD-034 (P1-29), TD-037 (P1-24), TD-039/049 (P1-39), TD-040 (migrations run as schema owner, not superuser; proven in CI: P1-18), TD-046/047/051/052 (P1-28).
Defer with an explicit trigger: TD-006 (xUnit entry point), TD-021 (Phase 8 user migration), TD-038 (owner decision; recommendation: cap temporary roles at 90 days and warn 7 days before expiry), TD-041 (first project-specific list: Phase 3), TD-042 (P1-33 delivers the path; first real need Phase 8), TD-043 (delivered by P1-16d; verify), TD-044 (before the first English-UI customer), TD-053 (decide at Phase 3 start: a `UnitPrice` type only if the error recurs).

## B3. Follow-up warnings recorded in STATE, each with a slice

| Warning (STATE steps 5-6) | Fix | Slice | Acceptance |
| --- | --- | --- | --- |
| ESTR0001 flags the omitted argument in `Money? x = null` (false positive); substitute functions exist only to dodge it | flag `default`, `default!`, `new Money[n]` only; a `null` literal for `Money?` is legal; delete the dodging helpers | P1-17 | `DefaultMoneyAnalyzerTests`: the 4 positive cases still fail the build; new negative case `Money? x = null;` compiles; helpers deleted; `dotnet build Estr.sln -warnaserror` 0 warnings |
| Step currency taken from the minimum bound only | `approval_route_steps.currency char(3) NOT NULL`; min and max validated against it; invariant `step_currency_matches_bounds` | P1-21 | integration: min SAR / max USD route refused `workflow.step_currency`; invariant finds a planted bad row |
| A row with more than two decimals written outside the API drops the lists | per-currency precision invariant + `CHECK (scale(amount) <= 4)` + `ref_currencies.minor_units` (platform table from P1-31); lists tolerate it and the invariant names the row | P1-21 / P1-30 | planted 0.001 SAR row: lists still render; `verify` reports id and fix text |
| `currency_mismatch` also shown when the row does not exist | split `workflow.currency_mismatch` vs `workflow.not_found` with different Arabic next steps | P1-17 | two integration tests |
| Dead ctor `MainViewModel.cs:214` | delete | P1-17 | build clean |
| Zero-priced-document rule (BR-WF17 covers every document type) | BR-WF18: a document type flagged `requires_amount` cannot be submitted at total 0 (PO, invoice, certificate); general requests may; the flag lives in `workflow_document_types` | P1-21 | golden case BR-WF18 + integration test; the refusal case carries `expect_error` |
| GoldenTests should run kernel + workflow cases | `KernelGoldenDriver` (in-process) and `WorkflowGoldenDriver` (HTTP over `WebApplicationFactory` + Testcontainers); typed comparison (TD-005); refusal needs `expect_error`, `null` != absent (TD-015); BR-SEC cases as yaml (TD-023) | P1-35 | `dotnet test --project tests/Estr.GoldenTests` shows BR-MNY01-04 and BR-WF17/18 **passing against the real system**, the rest "not built" by name; mutation proof: change one expected value in a copy and see it fail |
| Playwright never run | P0-4 runs it; CI job | P0-4 / P1-40 | job output `N passed` |
| Desktop never launched after slices 11-15 and after the font/colour change | automated UIA smoke project `tests/Estr.Desktop.UiTests` (FlaUI.UIA3, MIT; approval) on its own port + Testcontainers DB (never the owner's port 5080 / estr_dev) | P1-40 | smoke prints window title, sign-in, tree, my-access, decision inbox; screenshot saved |
| Apply 0011/0012 to `estr_dev` | **Owner action**: stop the server, `pg_dump`, then `.\eng\dev.ps1 db-setup` from a normal PowerShell (not from Claude Desktop: the MSIX redirect found in step 3) | owner | `verify: ok` pasted by the owner |
| NuGet packages missing from `dependencies.md`; duplicate private key copy in the MSIX folder (owner decides) | lead adds the lines; owner decides deletion | P1-17 / owner | FF-21 `DependenciesDocTests` (new) compares `Directory.Packages.props` and `web/package.json` to `dependencies.md` |

## B4. Concrete hardening (designs, not wishes)

1. **MFA and sessions (P1-25a).** TOTP RFC 6238 (SHA-1, 6 digits, 30 s for authenticator compatibility, +-1 step window, replay guard = last accepted time-step per user), 10 recovery codes shown once and stored as PBKDF2 hashes, TOTP secret envelope-encrypted (C7 primitive, AAD = user id). Enrolment mandatory for every role holding money-moving or access-management permissions (a dated policy, not code). **Step-up**: approving above a configurable amount, granting roles, reading confidential data and changing MFA need a code younger than N minutes (`security_policy`). Sessions: `__Host-` cookie prefix, session id rotated on sign-in and on privilege change, concurrent-session cap, "sign out everywhere", new-device event -> audit + notification; idle/absolute timeouts already exist. Passkeys/WebAuthn are a later ADR, explicitly out of scope.
2. **RLS context proof (P1-25b, TD-035).** Today RLS trusts `app.user_id` set by the application, so anyone holding the app connection (SQL injection, a compromised component) can impersonate. Add `app.ctx_proof = HMAC-SHA256(key, user_id|session_id|tenant|scope_hash|clearance|expires_at)` minted by the API per transaction; the key sits in a table readable only by a `SECURITY DEFINER` function owned by the migrator role; `unit_visible()` and every policy call `app.verify_ctx()`, which fails closed. The threat model (ADR-034) says plainly: this defends against raw-SQL injection and cross-component abuse; it does **not** defend against full compromise of the API process. Test: connect as `estr_app`, set a forged `app.user_id`, expect zero rows + an audit event; with a valid proof expect rows. Overhead measured by P1-39 (target < 0.2 ms per transaction).
3. **Signed delegation (P1-23).** `ApprovalAuthority{id, tenant, delegator, delegate, scope_unit, money_class, limit(Money), valid_during (max 180 d), no_redelegate=true, key_id, signature}`; canonical bytes `estr-sig/1` (sorted keys, UTF-8, no whitespace, decimals as strings), signed with **ECDSA P-256 / SHA-256**, the same suite as audit anchors (ADR-020) and native in `System.Security.Cryptography`. The skill text says Ed25519, which .NET does not provide natively [VERIFY on .NET 10]: a deliberate deviation recorded in ADR-033 for owner acceptance. Verification needs only the public key, so a branch server verifies offline. Signing keys: per-tenant `authority_signing_keys` (key id, public key, `valid_during`, status); the private key lives in the secret provider, never in the database; rotation keeps old public keys. Rules: the delegate must not hold a SoD-conflicting role; limit <= the delegator's own limit at signing and re-checked at use; revocation is recorded but offline sites honour it only after sync, hence short life (default 30 d, hard cap 180). Every use writes `on_behalf_of`. UI: "what was done in your name". Tests: forged signature, altered limit, expired, over limit, re-delegation, self-delegation, offline verification with only the public key, replay on another tenant (rejected: tenant is signed).
4. **Confidentiality with RLS (P1-22).** `confidentiality smallint NOT NULL DEFAULT 0 CHECK (0..2)` (عادي، سري، سري جدًا) on every document-bearing table; `user_clearances` as dated rows (granted by someone with clearance >= the level; no self-grant; audited); policy `confidentiality <= app.clearance` ANDed with `unit_scope`; `app.clearance` set per transaction and covered by the context proof; reading level >= 1 writes `confidential_access_log` in the same transaction (requirements ch.18: who viewed a secret document is logged); export, print, search and AI retrieval respect the level. Tests: matrix {level 0,1,2} x {no clearance, 1, 2} x {inside, outside unit}; direct SQL as `estr_app` without proof returns nothing; no count leakage (counts computed under the same policy).
5. **Bitemporal role assignments (P1-19).** `role_assignments` gains `valid_during daterange`, `recorded_at`, `superseded_at` (set once), plus a partial `EXCLUDE USING gist (user_id WITH =, role_code WITH =, unit_id WITH =, valid_during WITH &&) WHERE (superseded_at IS NULL)`; expand/contract migration (add, backfill from `starts_at/ends_at/revoked_at`, switch reads, drop old columns after Phase 2). `AccessAsOf(user, unit, validAt, knownAt)` answers "who could do what on D, as we knew on K" (auditors, SoD review). Test: a retroactive correction yields a new row; the old stays queryable at its `known_at`.
6. **Audit anchor to external WORM storage (P1-29).** `IAnchorStore` with `FileAnchorStore` (dev) and `ObjectLockAnchorStore` (S3-compatible Object Lock in COMPLIANCE mode, or Azure Blob immutable storage with a time-based retention policy; owner question 6). A dedicated **write-once credential** held by the Worker identity only (PUT without DELETE/overwrite); the verifier holds the public key and a read credential on a different identity; database administrators hold neither. Frequency: every 15 min when there are new lines, at every period close, before every backup, at every `verify`. `verify --from-anchor` re-hashes only lines after the last good anchor (TD-034). Optional second witness: RFC 3161 timestamp when the centre is online (ADR-020 listed it). Tests with an S3-compatible container in Testcontainers (MinIO is AGPL: test-only, licence line in dependencies.md) and fault tests: delete the newest anchor -> `anchor missing`; rewrite the chain consistently as superuser -> `anchor mismatch`.
7. **Rate limiting (P1-26).** `Microsoft.AspNetCore.RateLimiting` (in the SDK, no package): sign-in (per IP + per username, sliding window, on top of `login_throttle`), writes (token bucket per user and per tenant), reads (fixed window per user), expensive reports (concurrency limiter). 429 with Arabic body and `Retry-After`; limits are a dated `security_policy` row, not constants (FF-07). Discovery alert (BR-SEC09): N distinct 403/404 on `/{id}` paths in a window -> audit event + exception item for the access manager. Tests: parallel burst honours the limit; tenant A's burst does not throttle tenant B.
8. **SBOM and supply chain (P1-37).** `RestorePackagesWithLockFile=true` and `dotnet restore --locked-mode` in CI; `NuGetAudit` on, `NuGetAuditMode=all`, NU1901-NU1904 as errors; `dotnet list package --vulnerable --include-transitive`; `npm ci`, `npm audit signatures`, `npm audit --omit=dev`; `.github/dependabot.yml` (nuget, npm, github-actions, docker); GitHub Actions pinned by commit SHA; `actions/dependency-review-action` on PRs; CycloneDX SBOMs (`CycloneDX` .NET tool, `@cyclonedx/cyclonedx-npm`) uploaded as artifacts [ask]; images scanned (Trivy via its container image [ask]) and signed with cosign keyless (GitHub OIDC) + `actions/attest-build-provenance`; GitHub secret scanning + push protection (repo setting). FF-21 enforces "a line per dependency".
9. **Observability (P1-36).** OpenTelemetry for .NET (`OpenTelemetry.Extensions.Hosting`, `...Instrumentation.AspNetCore`, `...Instrumentation.Http`, `Npgsql.OpenTelemetry`, OTLP exporter): one trace from request -> command -> SQL -> outbox event using the existing correlation id (stored in audit rows and events, so UI -> command -> audit line -> event is one trace); metrics: request duration, outbox lag and parked/dead, integrity runs ok/failed, sessions, context-proof failures, rate-limit rejections, pool saturation; structured logs with `tenant`, `correlation_id`, `actor` (id only) and a **redaction filter** proved by `NoSecretsInLogsTests` (seeds a password, token, IBAN, national id and an amount under a hidden money class; asserts none appears in captured logs). Compose dev profile: an OpenTelemetry Collector + one all-in-one dev backend image (`grafana/otel-lgtm`, dev only). Packages: ask (Apache-2.0).
10. **Backup and restore drills (P1-38).** Per-tenant-schema `pg_dump -Fc` nightly + WAL archiving for point-in-time recovery (proposal: centre RPO 15 min, RTO 4 h; branch RPO 24 h; owner question 7), encrypted with a key the database host cannot read (`age` or the storage provider's SSE-KMS [ask]). The drill is scripted: restore the latest backup into an isolated container, run `Estr.Migrator verify` (migrations, RLS, chains, invariants, anchors), compare row counts and a per-table hash manifest with the source, run the integrity runner, measure restore time against RTO, write `docs/runbooks/restore-drill-<yyyy-mm>.md`. Monthly in CI on a seeded dataset and before every release. "Backups work" is never claimed without the drill output (constitution 13).
11. **Load tests (P1-39).** k6 (`grafana/k6` container image, AGPL-3.0 tool used unmodified [ask]) in `tests/load/`: sign-in, ping, approval submit/decide, decision inbox over 10k/100k seeded requests, audit list, unit tree with 5k units; target FF-14 (read p95 < 500 ms) and a stored `baseline.json` so a regression fails CI; also measures `unit_visible` per-row cost (TD-039), inbox N+1 (TD-049) and the context-proof overhead. Phase 7's "30 sites + month close" load test reuses the harness.
12. **Architecture tests that keep it enforced (P1-17/18/34/40).** FF-05 `RlsCoverageTests` (catalog scan on a migrated container: every table with `tenant_id`, `unit_id`, `project_id` or `confidentiality` has ENABLE + FORCE + policy; allowlist with reasons); `DatabaseStandardsTests` (no real/double/money; numeric precisions only from the allowed set; timestamptz only; every FK has a covering index; append-only tables have the guard trigger and no UPDATE/DELETE grant; tables with `valid_during` have the partial EXCLUDE; every table is listed in `database/ownership.json`); FF-03b `TableBoundaryTests` (module SQL may reference only its own tables and other modules' `pub_*` views); `MigrationImmutabilityTests` (`database/migrations/CHECKSUMS`; an edited applied file fails CI; ADR-021 repairs are the only exception); FF-09 `ExplainedResultTests`; FF-10 `FeatureToggleExpiryTests`; `EveryUserMessageIsArabicTests`; `EventSchemaVersionTests`; `NoSecretsInLogsTests`; `DependenciesDocTests` (FF-21). Every new test ships with a **mutation proof** (plant the violation, watch it fail, remove it) recorded in STATE.

## B5. Phase 1 slices with acceptance tests

Numbering continues the repository's own (16 onward). Points use the delivery-plan scale. Roles, dependencies and parallel groups are in section 4.

**P1-16 Screen engine and fieldRules (26 pts, four sub-slices).**
(a) 5: `fieldRules` semantics (effective field -> state; precedence; `moneyClass` masking; `extraFields`), JSON test vectors `contracts/screens/tests/*.vectors.json` shared by both engines, schema update, FF-20 `ScreenParityTests` (renumbered from the duplicate FF-18).
(b) 8: Angular engine: grid editor with virtual scrolling, picker with server search, tabs/sections/collapse, keyboard map, dirty-guard, 409 diff view, field-level errors, masked-money display with reason, a11y.
(c) 8: WPF engine with the same capabilities (`DataTemplateSelector`, virtualised `DataGrid`, `PickerControl`); TD-003 closed (no Segoe UI, tokens only).
(d) 5: admin screens as pure definitions: org tree, role assignment, lists (write forms: TD-043), audit viewer, my-access, decision inbox; tier-A catalog names only (TD-004: no screen built from `u_xxxx` names).
Acceptance: both engines pass the **same** vectors (a field's state/visibility/mask over 30+ situations) and emit identical "render summaries" per screen (JSON of visible fields, states, tab order) compared byte for byte; Playwright run on the admin screens; WPF UIA run; no colour outside tokens (FF-18); a screen with zero fields cannot be published (legacy defect: 366 empty screens); server-side re-validation test for every field rule (the UI never decides).

**P1-17 Hygiene bundle (3).** ESTR0001 fix; dead ctor; split currency codes; TD-011 re-check; TD-025; FF numbering cleanup; dependency lines. Acceptance: B3 rows; all suites green; no duplicate FF id.

**P1-18 Database standards, ownership manifest, grants split (8).** `database/ownership.json`, `database/grants/tenant/<module>.sql`, `DatabaseStandardsTests`, FF-05, FF-03b, FF-02 over method bodies (TD-012), `MigrationImmutabilityTests` + CHECKSUMS, TD-040 test (migrations as a non-superuser schema owner in a container). Acceptance: each test has a mutation proof in STATE (a table without policy, a `double precision` column, a cross-module table read, an edited migration).

**P1-19 Temporal kit, bitemporal assignments, dated security policy (8).** `TemporalPolicy<T>` + SQL helpers (`as_of`, `known_at`); `btree_gist` installed by the migrator into `public` (a trusted extension in PostgreSQL 13+; [VERIFY on the PG 18.7 container]); migration 0014; `security_policy` as dated rows (TD-019); grant-removal path `database/grants/revoked/*.sql` (TD-018). Acceptance: overlapping insert refused by EXCLUDE (same key) and allowed (different key); retro-correction visible as-of; the old `AccessRules` suite unchanged and green; `verify` finds a planted overlapping pair.

**P1-20 Partition and retention foundation (8).** Convert `audit_log` (RANGE on `seq`, ~5M per partition: the PK `(tenant_id, seq)` already contains the key), `outbox` and `idempotency_keys` (RANGE on `created_at`, monthly; retention = drop partition); add `inbox`; index `audit_log(tenant_id, seq DESC)` (TD-016); partition-maintenance job in the Worker (create the next 3, detach beyond retention, never while a legal hold exists); `verify` fails when the next partition is missing. Done now because these tables hold almost no production data: the cheapest moment. Acceptance: chain verification result identical before/after conversion on a 1M-line synthetic set; pruning proven by `EXPLAIN` in a test; backup/restore drill passes with partitions; hash-chain continuity across a partition boundary.

**P1-21 Money classes, limits, step currency, BR-WF18 (8).** `money_classes` catalog (prices, billing, costs, wages, cash, ledger), per-assignment class set and approval ceiling as dated rows (TD-028/029/045), `MoneyShieldFilter` on responses, exports, notifications and events, step `currency`, precision invariant, BR-WF18. Acceptance: a user without `wages` gets no wage figure in API, export, audit view or event payload (4 tests); over the ceiling -> the step waits for the next approver (golden case recorded); partial approval never exceeds the ceiling; invariants find planted rows.

**P1-22 Confidentiality and clearance (8).** B4.4. Acceptance: the matrix, count-leak, access-log and direct-SQL tests; FF-05 still green.

**P1-23 Signed delegation and on-behalf-of (13; ADR-033 first).** B4.3 plus screens. **Not built until the owner answers ADR-approval-auto-and-postpone:** auto-delegation from approved leave, auto-approval below a threshold, postpone. Acceptance: the 8 listed tests plus the estr-operations-control §2 scenario at data level (approve under authority, ratify, return, respond, partial decide) with exact numbers from a golden case.

**P1-24 Job positions and holdings (5).** `job_positions` (unit, function, title, role template) and `position_holdings` (user, position, `valid_during`, EXCLUDE per position when single-seat); a holding grants the template's roles through the normal grant path (no-escalation rule applies); ending a holding revokes the derived assignments in the same transaction (TD-037); vacancy surfaced to exceptions; TD-027 (rename/reopen/disable unit). Acceptance: leaver test (all derived access gone, history kept); vacancy -> exception for the route owner; no escalation through templates.

**P1-25 Identity hardening (13: a=8 MFA/sessions/device store, b=5 context proof/SCRAM/tenant registry).** B4.1, B4.2, TD-008 (`AllowedHosts` from `platform.tenants`), TD-010 (SCRAM verifier), TD-013 (cache invalidation), TD-020 (WPF device token in DPAPI). Acceptance: B4.1/B4.2 tests + BR-SEC04/07/08/09 golden cases as yaml (TD-023).

**P1-26 Rate limiting and discovery alert (3).** B4.7.

**P1-27 Exceptions module and daily watch skeleton (8).** `exception_items` behind `IExceptionList` (TD-050) with owner (role on unit), due date, escalation; outbox `dead` -> exception (TD-009); integrity failure -> urgent exception (TD-033); `DailyWatchRunner` with an `IWatchRule` registry and Phase 1 rules: authority expiring within 7 days, vacant position, outbox dead/parked, integrity failure, session anomalies, step with no approver. Acceptance: each rule has a seeded-case test creating exactly one exception with the right owner, and a closing test; escalation after the due date; no threshold literal in code (FF-07).

**P1-28 Workflow depth (13; part b blocked).** (a) calendar and SLA with business days (calendar from P1-31), escalation, parallel steps, for-info, claim (TD-046/047/051), event version registry (TD-052). (b) auto-approval, postpone, leave delegation: **stop until the ADR is answered**. Acceptance: SLA across a Friday/Saturday weekend and a dated holiday; a parallel step needs all; claim auto-releases; a v1 consumer reads a v2 event through the registry.

**P1-29 Audit hardening (8).** B4.6. Acceptance: those tests + incremental verification equals full verification on the same data.

**P1-30 Integrity engine v1 (13: a=8, b=5).** Part C3. (a) metadata header on `database/invariants/**/*.sql`, `IntegrityRunner` (snapshot, timeouts), `data_findings`, exception routing, seeded-corruption suite; (b) `Reconciliation` object (two queries, tolerance, proof row) with the first Phase 1 reconciliations: outbox sent vs inbox received, audit head vs latest anchor. Acceptance: every existing invariant (access, lists, organization, workflow) migrated to the new format with a planted-bad-row test each; clean DB -> 0 findings; the runner under `REPEATABLE READ READ ONLY` proven by a concurrent-writer test.

**P1-31 Reference data, dated policy store, document-type registry (8).** Part C1/C6: `platform.ref_currencies` (ISO 4217 with minor units), `platform.ref_uom`, `ref_countries`, tenant `calendars` + `calendar_days`, `policy_types` + `policies` (typed, JSON-Schema validated, scope resolution with explanation), generalised `document_types`, `tenant_modules`. Acceptance: policy-resolution golden cases (most specific scope wins, as-of, the explanation names the row used); currency precision looked up by the invariant; calendar used by P1-28.

**P1-32 Custom attribute registry (8).** Part C6. Acceptance: strict validation (unknown key and wrong type rejected), registry change is dated, promotion-migration test, no rule reads `extra` (a build test scans domain projects).

**P1-33 Staged import framework (13).** Part C4 stages 2, 3, 5: batch + hash totals, staging store, mapping DSL v1 with whitelisted transforms, shared validators, Arabic error report (XLSX, RTL, severity, reason, what to do), idempotent reload, dated-history import (TD-042). Acceptance: 3 sample templates (lists, org units, users) load through the normal commands; a bad row is rejected with a reason without blocking the others; re-upload imports only the difference; batch totals and hash total reproduce; the import path cannot bypass an invariant (a test tries and fails).

**P1-34 ExplainedResult everywhere and semantic format v0 (3).** FF-09; a `Measure` block format in the glossary; no code beyond the test. Acceptance: FF-09 green and mutation-proven.

**P1-35 Golden driver (8).** B3 row. **P1-36 Observability (8).** B4.9. **P1-37 Supply chain (5).** B4.8. **P1-38 Backup and restore drill (8).** B4.10. **P1-39 Load/perf baseline (8).** B4.11 + FF-11 for the 20 hottest queries. **P1-40 Desktop smoke, Playwright in CI, parity (5).**

**P1-41 Phase 1 gate (3; lead + independent reviewer).**
```
dotnet build Estr.sln -warnaserror
dotnet test --project tests/Estr.UnitTests
dotnet test --project tests/Estr.ArchitectureTests
dotnet test --project tests/Estr.IntegrationTests
dotnet test --project tests/Estr.GoldenTests
dotnet run --project src/Hosts/Estr.Migrator -- verify --connection <container> --anchors <dir> --anchor-key <pub.pem>
npm --prefix web run lint; npm --prefix web test; npm --prefix web run build; npm --prefix web run test:browser
pwsh deploy/smoke.ps1
docker run --rm -i grafana/k6 run - < tests/load/baseline.js
```
Gate scenarios, each a named test: (1) tenant isolation: tenant A's session, device token, id, search, export, event, cache key and AI context never reach tenant B (existing `TenantIsolationTests` extended with confidentiality and exceptions); (2) RLS architecture test FF-05 + the forged-context test; (3) **no privilege escalation**: a seeded randomised model-based test (2,000 random grant/revoke/delegate sequences over random trees, no new dependency) checks "no user ever holds a permission on a unit that no chain of legal grants could have produced" against the `AccessRules` oracle; (4) return -> respond -> decide with exact amounts (golden); (5) audit: tamper with a row, delete the tail, rewrite the chain consistently, delete an anchor: each detected by name; (6) a route without an approver is found before sending, and the creator cannot approve. An independent reviewer re-runs everything.


---

# PART C. The data system: a world-class ERP data architecture for ESTR

Grounded in: constitution 2, 5, 9, 13-18; AGENTS "hard rules"; estr-data-postgres, estr-sync-integrity, estr-accounting-kernel, estr-access-security, estr-integration-ai; evolvability.md; target-architecture §7, §11, §12, §17.2, §18.10; the 10 legacy defects (target-architecture §1: JSON `records` table, Arabic-label logic, REAL stock, delete-on-cancel, one currency, schema created at start-up). Nothing here is generic: each decision names the enforcing test.

**What "world-class" means here (testable):** (1) every figure traces to movements and re-derives to the same number; (2) every change over time is queryable as-of and as-known-at; (3) bad data is found by the system, named, owned and closed with a reason, not found by a person at close; (4) a new company can be onboarded from its own files with proof that opening balances equal its books; (5) the same codebase serves different companies by data, never by forks; (6) an AI assistant answers only from governed measures with lineage.

## C0. Principles

1. **Ledger first.** Movements (journal lines, stock moves, cost lines, hours) are the truth, append-only, corrected by reversal. Balances, positions, KPIs and the CEO dashboard are *derived* and must be rebuildable from movements with an identical result (a test, FF-13 extended).
2. **One owner per table, published views as the only door.** A module owns its tables. Other modules and reporting read **published views** `pub_<module>_<name>_v<N>` (versioned data contracts) or `Contracts` interfaces/events, never tables (constitution 10; closes TD-014/036).
3. **Time is data.** Anything that changes and affects money has `valid_during` and is bitemporal (constitution 16).
4. **Policies are rows, not code** (constitution 17); each policy type has a schema, an owner, a golden case.
5. **Isolation in three walls:** schema per tenant, `tenant_id` + RLS, and (for place and confidentiality) RLS with a signed context proof.
6. **Money is exact:** `numeric(19,4)` + currency, rounding half-up away from zero per line (matches PostgreSQL `round(numeric)`; one policy, `RoundingPolicy`).
7. **No guessing:** unmatched references are rejected with a reason; fuzzy matching may only *propose* candidates for a human, never link (constitution 4).

## C1. Canonical enterprise data model

### C1.1 Three classes of data, and who owns each

| Class | Meaning | Examples | Owner / storage | Change rule |
| --- | --- | --- | --- | --- |
| **Reference data (product)** | Defined by the world or the product; identical for all tenants | currencies (ISO 4217 + minor units), countries, UoM codes (UN/CEFACT subset), VAT exemption reason codes, SAMA bank codes, document-type catalogue | `platform` schema `ref_*`, read-only for tenants, versioned by platform migrations | Only by migration; tenant overlay table may enable/disable/rename |
| **Master data (tenant)** | Long-lived business entities referenced by many documents | parties, items, accounts, cost codes, WBS, projects, assets/equipment, locations, calendars, tax codes, FX rates | the owning module (below) | Dated rows; no delete; merge by alias; changes audited |
| **Transactional data** | Business events | documents (PO, GRN, invoice, certificate, timesheet), journal entries/lines, stock moves, cost lines, equipment hours, payments, audit, outbox/inbox | the owning module | Append-only for the ledger classes; documents move through state machines; corrections are reversals/new documents |

### C1.2 Master data model (what each entity is, who owns it, how it is shared)

| Entity | Shape (decisions) | Owner module | Shared through (Contracts) | Phase |
| --- | --- | --- | --- | --- |
| **Party** (customers, suppliers, subcontractors, employees, workers, lessors, lessees, banks, authorities, owners/partners) | **One `parties` table**: `kind` person/organization, Arabic and English legal names, `status`, `merged_into_id`, generated `search_text` (Arabic-folded, C1.5). **Roles are rows**: `party_roles(party_id, role_code, legal_entity_id NULL, valid_during, status, blocked_reason)` so one party can be supplier *and* subcontractor *and* lessor; blocking a supplier (requirements ch.19) is a role row with a reason, honoured by procurement. **Identifiers are rows**: `party_identifiers(kind: vat|cr|iqama|national_id|passport|iban, value_normalized, valid_during)` with a validator per kind (VAT 15 digits per ZATCA rule, CR 10 digits, IBAN mod-97, national id/iqama check digit) [VERIFY each rule against the official source before coding]; partial unique index per (kind, value) among current rows = **hard duplicate block**. Addresses (Saudi national address fields required for e-invoicing), contacts and bank accounts are dated rows. **PII sidecar** `party_pii` (encrypted, C7) holds identity-document numbers, birth dates, personal phones; ledgers reference only `party_id`. Module-specific data lives in the module (`supplier_terms` and evaluation in Procurement, `employee_records`/pay package in HR, client credit limit in Contracting), keyed by `party_id`. A system `users` row optionally links to a party. | new module `Parties` (platform tier) | `IPartyDirectory`, events `party.created/changed/blocked/merged v1`, `pub_parties_directory_v1` | design now (ADR-026), **tables in Phase 3 slice 1** (suppliers/customers needed by procurement) |
| **Item / material / service / asset class** | `items(id, code with check digit, name_ar, name_en, class, base_uom, tracking none/lot/serial, status, merged_into_id, search_text)`; `class` carries behaviour (consumable material issued to cost; fuel/oils; tools; safety wear; spare part; service) per requirements ch.20; categories as a tree; supplier part numbers and GTIN as identifier rows. **UoM conversions are exact rationals** `(factor_num bigint, factor_den bigint)` per item or global, dated, never floating or rounded factors. Maintenance parts tree (ch.8) is an equipment-model BOM in Maintenance, referencing `item_id`. | `Inventory` (items), `Maintenance` (parts tree) | `IItemCatalog`, `pub_inventory_items_v1` | ADR-027 now; tables Phase 3 |
| **Account / chart / segments / cross-validation rules** | per `legal_entity`/ledger: account, segments, type, normal side, control-account flag (AR, AP, GRNI, WIP, inventory, retention), posting allowed flag, valid_during; cross-validation rules as dated policy (target-arch §17.2.6) | `GeneralLedger` | `IAccountCatalog` | Phase 2 |
| **Tax codes** | dated rows: code, rate numeric(9,4), ZATCA category (S/Z/E/O) and exemption reason, valid_during; golden case before code (constitution 3) | GeneralLedger/Tax | `ITaxCodes` | Phase 2 |
| **Currency and FX** | `ref_currencies` (code, minor units, name) in platform; `fx_rates(pair, rate_type, rate numeric(19,8), valid_during, source, recorded_at)`; SAR only is *enabled* now (requirements ch.21) but every amount carries its currency | platform (currency), GL (FX) | `IReferenceData` | currency P1-31; FX Phase 2 |
| **Org, legal entities, units, functions, jobs** | exist (slices 9, 10) + job positions (P1-24). Org unit = authority/placement; **Project is a business entity** referencing its org unit, never the same row | Organization / ProjectControl | `IOrgDirectory` | Phase 1 / 3 |
| **Projects, WBS, cost codes, POs** | project = container of client POs (requirements ch.12-ب); WBS (deliverable -> subsystem -> work package -> activity); cost code project-zone-work type-distribution code (1,2,3,4,5,8,9); control account = WBS x responsible | ProjectControl, Contracting | `IProjectDirectory`, `pub_projectcontrol_*` | Phases 3-4 |
| **Assets and equipment** | one `assets` register (class: equipment, vehicle, building, other) with class-specific extension tables (equipment: type, model, serial; vehicle: plate, VIN, fuel policy). **Ownership kind is a dated row** (`rented`, `owned_paid`, `owned_financed`, `rented_out`) with EXCLUDE so a financed machine becomes owned_paid on a date without editing history (requirements ch.3, 11) | Equipment (register), Fleet (vehicle extension) | `IAssetDirectory` | Phase 4 |
| **Locations** | physical places (site, warehouse, yard, tank) with optional geo/address; stock locations; not the same as org units | Inventory | `ILocationDirectory` | Phase 3/5 |
| **Calendars** | weekend pattern + dated exceptions per calendar (org default Friday/Saturday; project calendars for CPM) | platform (`calendars`, P1-31) | `ICalendar` | Phase 1 |
| **Numbering** | `number_sequences(scope: doc_type + legal_entity + fiscal_year, last_value)` advanced with `FOR UPDATE` **inside the posting transaction** so a rollback returns the number (gapless); business number != idempotency key (constitution 14); sites use ranges leased from the centre | platform | `INumbering` | design now; build Phase 2 slice 3 |
| **Document flow** | `document_links(from_type, from_id, to_type, to_id, relation)` gives the two-way trail document -> journal -> ledger and back (target-arch §18.10) | platform `DocumentFlow` | `IDocumentFlow` | Phase 2 |

### C1.3 Transactional skeleton (columns every document-bearing table carries)

`id uuid` (UUIDv7), `tenant_id`, `legal_entity_id` (frozen from the unit at creation), `unit_id` (RLS), `document_type`, `document_no` (from numbering), `status`, `business_date date`, `currency char(3)`, `confidentiality smallint`, `version integer` (optimistic lock), `created_at/by`, `source_system`/`source_ref` (set by importers), `extra jsonb` (C6). Lines carry quantity numeric(19,6), unit_price numeric(19,6), amount numeric(19,4) with `line_total` as a **stored generated column** only when the formula is pure (quantity x price rounded half-up); anything policy-driven is computed in the domain, not generated.

### C1.4 Contracts boundary rules (enforced)

Module A reads module B only through (1) `B.Contracts` interfaces, (2) events with `schema_version` (N, N-1, N-2), or (3) `pub_B_*_vN` views. `TableBoundaryTests` (FF-03b) fails any SQL text in A's projects that names a B table. A published view is versioned like an API: a breaking change creates `_v2` and both live until consumers move (evolvability §3).

### C1.5 Arabic text standard (used by search, duplicate detection and keys)

One immutable SQL function `estr_fold(text)` and the same algorithm in C# `ArabicText`: remove tashkeel and tatweel, unify alef forms (أ إ آ -> ا), yeh/alef-maqsura, teh-marbuta/heh policy, Arabic-Indic and Persian digits -> ASCII, collapse spaces, lower-case Latin. A shared test file of 200 input/output pairs is executed by both implementations (parity test). `search_text` is a stored generated column; `pg_trgm` GIN index for search and duplicate candidates.

## C2. PostgreSQL design standards (and how each is enforced)

[VERIFY] items below are PostgreSQL 18 features I believe exist (`uuidv7()`, `PRIMARY KEY ... WITHOUT OVERLAPS`, data checksums on by default in `initdb`, virtual generated columns as the default kind). The researcher agent proves each on the real PG 18.7 container (P1-18/19) and writes `docs/engineering/pg18-verified.md` before ADR-023 is accepted.

| # | Standard | Rule | Enforced by |
| --- | --- | --- | --- |
| 1 | Money | `numeric(19,4)` + `currency char(3)`; `CHECK (scale(x) <= 4)`; per-currency minor-unit precision invariant; no `real/double/money` | `DatabaseStandardsTests` (catalog scan), FF-02, invariant `INV-MNY-scale`, analyzer ESTR0001 |
| 2 | Quantity, price, rate, FX | quantity `numeric(19,6)`; unit price `numeric(19,6)`; percentage `numeric(9,4)`; FX `numeric(19,8)`; UoM factor = two `bigint` | `DatabaseStandardsTests` allowed-set + name-pattern check |
| 3 | Identity | `uuid` UUIDv7 primary keys (server default `uuidv7()`; app-generated for anything a site can create); internal `bigint identity` only for sequences never shown; composite PK/FK `(tenant_id, id)` kept (cross-tenant reference impossible); **new secondary indexes do not lead with `tenant_id`** (one tenant per schema, no selectivity) | `DatabaseStandardsTests`; code review rule |
| 4 | Time | instants `timestamptz` (UTC); business dates `date` (`BusinessDate`, Asia/Riyadh); valid time `daterange`; no `timestamp without time zone` | catalog scan |
| 5 | **Bitemporal** | `valid_during daterange NOT NULL`, `recorded_at timestamptz NOT NULL`, `superseded_at timestamptz NULL (set once)`; partial `EXCLUDE USING gist (<natural key> WITH =, valid_during WITH &&) WHERE (superseded_at IS NULL)`; correction = new row, old row gets `superseded_at`; payload columns never updated (grant limited to `superseded_at`); as-of query `valid_during @> d AND recorded_at <= k AND (superseded_at IS NULL OR superseded_at > k)`. PG18 `WITHOUT OVERLAPS` is used for current-only tables where history is not needed | `DatabaseStandardsTests` (every `valid_during` table has the partial EXCLUDE and the restricted grant), `TemporalPolicyTests`, mutation proof |
| 6 | Append-only ledgers | journal lines, stock moves, cost lines, audit, integrity runs: `INSERT`-only grants, trigger on UPDATE/DELETE/TRUNCATE (`reject_change` pattern exists), `reverses_id UNIQUE` (a line is reversed once; further correction is a new document), no soft-delete column | catalog test + `VerifyDetectsTests` pattern (planted violation found) |
| 7 | Derived data rebuildable | balances, positions, summaries, KPIs have a documented derivation query; nightly job recomputes and compares | FF-13 extended: `DerivedEqualsRecomputedTests` |
| 8 | Hash chains | audit and journal **per row** under an advisory lock per chain (`prev_hash`, `row_hash`, `hash_version`); high-volume movement tables (stock moves from 30 sites, time entries) chain **per batch** (batch hash + Merkle root of the batch, anchored at period close) to avoid a single-writer bottleneck | `AuditChainTests` pattern; throughput measured in P1-39 |
| 9 | RLS (three walls) | every tenant table: `ENABLE` + `FORCE` + `tenant_isolation` policy; place tables add `unit_scope`; confidential tables add `clearance_scope`; money classes enforced by `MoneyShieldFilter` plus masked **views** for the reporting/AI roles (RLS is row-level, money class is column-level) | FF-05 `RlsCoverageTests`, context-proof test, `verify` at run time |
| 10 | Partitioning | **Not by tenant** (schema-per-tenant already isolates). By range on the monotonic key: `audit_log` by `seq` (5M), `journal_lines` and `stock_moves` by `business_date` per fiscal year with the PK `(business_date, id)` and referencing rows carrying the date, `outbox`/`inbox`/`idempotency_keys` by month (retention = drop partition), `time_entries` by month. **Declare partitioned from the first migration even with one partition** (converting later is a rewrite). Maintenance job creates 3 future partitions; `verify` fails if missing; legal hold blocks detach | `DatabaseStandardsTests` (tables above must be partitioned), `verify`, pruning `EXPLAIN` tests (FF-11) |
| 11 | Indexes | every FK has a covering index; partial indexes for open statuses; BRIN for append-only time columns on huge tables; GIN `pg_trgm` on `search_text`; keyset pagination (no `OFFSET` over 1k); top-20 queries have an `EXPLAIN` test (no Seq Scan over 10k rows) | catalog test + FF-11 |
| 12 | Generated columns | only pure, immutable formulas: `line_total`, `search_text` (immutable fold function), `fiscal_year`, `valid_from/valid_to` from the range; **stored** when indexed (virtual columns cannot be indexed) | catalog test lists generated columns, each with a golden formula case |
| 13 | Outbox / inbox | outbox in the same transaction (exists; FF-06), columns `idempotency_key`, `schema_version`, `seq`, `depends_on`, `status pending/sent/parked/dead` (replaces `dispatched_at` flags, TD-009); **`inbox(message_id pk, consumer, received_at, outcome)`** written before the effect; dead -> exception | `OutboxSameTransactionTests`, sync spike (P0-7), exceptions test |
| 14 | Idempotency | `Idempotency-Key` + body fingerprint bound to actor and path (exists; BR-ACC12); retention >= longest offline window (licence days); in-progress state with recovery for crashed requests | `RequestFingerprintTests`, replay tests |
| 15 | Naming and ownership | `database/ownership.json` lists every table with module, data class (public/internal/confidential/restricted/secret), PII flag, retention class, partition plan; module prefix is **not** retrofitted onto existing tables: the manifest, not the name, defines ownership (the skill text is updated to say so) | `DatabaseStandardsTests` fails an unlisted table |
| 16 | Extensions | `btree_gist`, `pg_trgm` (both trusted extensions: installed by the migrator into `public` [VERIFY]); `pgvector` only if the AI retrieval ADR accepts it (needs a non-stock image) | migrator `verify` lists extensions |
| 17 | Migrations | numbered SQL, immutable, expand/contract, `CHECKSUMS` file, run as a non-superuser schema owner, rehearsed on a restored copy with counts and totals before/after (`database/checks/verify_totals.sql`) | `MigrationImmutabilityTests`, TD-040 test, `WorkflowUpgradeTests` pattern |
| 18 | Roles | `estr_app` (no DDL, no DELETE on ledgers), `estr_migrator`, `estr_readonly` (reports; `default_transaction_read_only`, `statement_timeout`), `estr_ai` (read-only on masked `pub_*` views only), `estr_backup`; app role gets a SCRAM verifier, never a password in DDL (TD-010) | role test via `pg_roles` / grants catalog |

## C3. Data quality and integrity engine ("this is what fixes the company's problems")

### C3.1 Declarative invariants (extends `database/invariants/`)

Today each file returns rows `(subject, problem)` and `verify` prints them. Extend with a metadata header per query block:
```
-- inv: INV-WF-004
-- severity: critical            -- critical | high | medium | low
-- kind: integrity               -- integrity | reconciliation | quality | completeness | plausibility
-- br: BR-WF04
-- owner_role: workflow.route_owner      -- who gets the exception (role on the unit of the subject)
-- sla: P1D                      -- due after raise
-- scope: tenant                 -- tenant | legal_entity | unit
-- fix: "افتح الطلب ... وأرجِعه بسبب"   -- Arabic next step shown to the owner
SELECT ...
```
A parser in `Estr.Persistence` reads these headers (plain SQL comments: still runnable by hand and by `verify`). Rule: **no invariant without an id, owner and Arabic fix text; no BR that moves money without an invariant or a stated reason** (checked by `InvariantCoverageTests`). Each invariant ships with a **seeded-corruption test**: plant the violation (as superuser, guards off), expect exactly that finding; clean database expect none (the legacy BR-AU02 "every planted error is detected and named" pattern, now general).

### C3.2 Runner, findings and exception queue

- `IntegrityRunner` in the Worker, nightly per tenant, `BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY`, `statement_timeout`, `lock_timeout`, per-invariant time budget; heavy checks incremental by watermark (since last clean run).
- `data_findings(id, tenant_id, invariant_id, fingerprint = hash(invariant_id, subject), subject_type, subject_id, unit_id, severity, first_seen, last_seen, occurrences, status open|acknowledged|resolved|accepted_risk, resolution, resolved_by)` (append-only history in `data_finding_events`). Same fingerprint = same finding (no spam); a finding that disappears auto-resolves with a note.
- Each open critical/high finding becomes an **exception item** (`IExceptionList`, P1-27) with owner by role on the subject's unit, due date from `sla`, escalation to the manager above; digest per owner (in-app now, email/WhatsApp in Phase 7). Accepted-risk needs a reason and an approver, and expires (dated).
- `data_health_snapshots(day, scope, score, open_by_severity, mean_age, mttr)`: immutable daily rows -> trend and the CEO "data health" tile (formula and inputs shown: constitution 18).

### C3.3 Invariant catalogue by phase (the contract each phase must meet)

| Phase | Families (examples) |
| --- | --- |
| 1 | access (no orphan grants, last system admin), org (closure table = parent chain), lists, workflow (one pending step, no self-approval, no double approval), audit (chain, anchors), money precision, authority validity, vacant positions, outbox dead/parked, partitions present |
| 2 | debit = credit per entry/period; trial balance = 0; entry has source document; no movement in closed period; numbering gapless per scope; hash chain per ledger; control accounts = subledgers (C3.4) |
| 3 | PO within cost-plan line or approved overrun; GR <= PO open qty; invoice matches PO/GR within tolerance or exception; GRNI = unmatched receipts; supplier not blocked; duplicate supplier identifier; duplicate invoice (supplier + number + amount + date) |
| 4-6 | retention/advance balances; certificate cumulative netting; equipment ownership overlap; stock never negative unless policy; stock valuation = GL; payroll register = payroll expense; bank book = bank GL; fixed-asset register = GL |
| 7-8 | site lag, parked age, parallel-run differences, opening-balance proof |

### C3.4 Reconciliations (named objects, not ad-hoc queries)

`Reconciliation{id, side_a query, side_b query, tolerance, grain, owner_role}` run produces `reconciliation_runs(a_total, b_total, diff, status, items_unmatched)` plus the unmatched item list, and a signable **proof** (period close requires the proofs of its families). Initial set: AR subledger = GL AR control; AP = GL AP; inventory valuation = GL inventory; GRNI = receipts not invoiced; WIP = cost to date less recognised; retention held (receivable/payable); fixed-asset register = GL; payroll = payroll expense; bank book = bank GL; VAT ledger = return boxes; commitments = open PO lines; Phase 8: ESTR vs Onyx per account/day (parallel run).

### C3.5 Duplicate detection (propose, never merge silently)

- **Parties:** exact on normalised identifiers (hard block at write time for VAT/CR/IBAN/national id within the same role kind); candidate on folded name: trigram similarity >= configurable threshold (default 0.6, tuned on a labelled sample from the owner's data) + same phone/email/IBAN prefix + same address; ranked list for a human reviewer ("لا مطابقة بتشابه الاسم" governs *linking*, which stays identifier-only).
- **Items:** same GTIN or supplier part number; same folded name + class + base UoM; spec-token overlap; units that are conversions of each other (e.g. "كيس 50 كجم" vs "كجم").
- **Documents:** supplier invoice number + amount + date; same PO line received twice; same payment amount to the same IBAN within N days.
- **Merge** = `merged_into_id` alias with `party_merges(survivor, merged, reason, approver, reversible mapping)`; posted ledgers keep the original id; every read resolves aliases; reports roll up through the alias view; un-merge possible (mapping retained). Needs `parties.merge` permission and SoD (requester != approver).

### C3.6 Completeness scores (purpose-based, explained)

`completeness_profiles(entity_type, purpose, required_attributes[], weight, valid_during)` as dated policy: purpose examples: *can be paid* (verified IBAN + VAT + not blocked), *can be invoiced* (national address + VAT/CR for B2B), *can be assigned a PO*, *can be used in a tender* (valid documents). Per record: `ready: true/false per purpose` + missing list in Arabic; per scope: `score = sum(weight_i * records_ready_i) / sum(weight_i * records_i)`, returned as an `ExplainedResult` (inputs, formula, profile version). A record that is not ready for a purpose is blocked from that purpose by the command handler (server decides), not just flagged.

## C4. Migration and onboarding of a new company

Goal: a prospect uploads files (or we receive them under NDA), sees its **data health** within a session, and later migrates with proof. Pipeline (`src/Platform/Onboarding`, `tools/data-migration/`, `contracts/mapping/*.schema.json`):

| Stage | What happens | Output / gate |
| --- | --- | --- |
| 0 Intake | company profile (entities, size, modules used, source systems), consent and data-processing terms (human) | `onboarding_cases` row, retention clock |
| 1 Adapters | **Excel/CSV** (read-only reader library, e.g. `ExcelDataReader` MIT [ask]); **Onyx/Oracle** per ADR-019 (CSV exports, or `.dmp` restored in an isolated Oracle container and read read-only); **other ERPs** (SAP Business One, Odoo, Dynamics 365 Business Central, QuickBooks, Zoho: standard export files) as *mapping packs* built **only from real sample exports** supplied by an owner/prospect (nothing invented); SQL-dump `INSERT` files parsed as data, never executed (constitution 4) | adapter + sample export + mapping pack |
| 2 Landing | raw rows into `onboarding.staging_rows(batch_id, source_table, row_no, raw jsonb, row_hash)`, immutable; per file SHA-256, row counts, **batch control totals and hash total** (target-arch §18.10) | batch manifest |
| 3 Profiling | per column: nulls, distincts, pattern validity (VAT/IBAN/CR/national id), Arabic encoding (cp1256 vs UTF-8 mojibake), Arabic-Indic digits, date formats incl. Hijri, negative quantities, orphan references, outliers; per entity: duplicates (C3.5), completeness (C3.6); accounting: unbalanced entries, entries after close, trial balance not zero, negative stock, subledger vs control differences | **Data Health Report** (below) |
| 4 Mapping | versioned `mapping/<source>/<entity>.map.yaml`: source column -> target property, with transforms from a **closed whitelist** (`trim`, `fold_arabic`, `normalize_iban`, `parse_date(format, calendar)`, `decimal(scale, locale)`, `lookup(table)`, `constant`); **account mapping and party/item mapping tables are reviewed and signed by the accountant**; the tool may suggest candidates marked "اقتراح", never auto-link | signed mapping |
| 5 Validation | the **same domain validators the live API uses** (single source; test proves the import path cannot bypass an invariant); every rejected row has a code, an Arabic reason and what to do; blocking vs warning; **Arabic error report** (XLSX, RTL; also PDF) per batch; rejected rows never block the rest, except opening-balance batches which are all-or-nothing | error report, fix-and-reupload loop |
| 6 Load | through normal commands under a migration actor with `source_system`/`source_ref` = the legacy document number; idempotent by (batch, row) so a later file imports only the difference; history posted into periods flagged `migration_open` then closed (ADR needed) | loaded + traceable |
| 7 Opening balances with proof | one balanced entry per legal entity plus subledger detail (open AR/AP items per party and invoice, stock per item/location with valuation, fixed assets with cost and accumulated depreciation, bank balances, WIP, retention); **proof pack**: (a) debit = credit, (b) each control account = its subledger (C3.4), (c) line-by-line agreement with the legacy trial balance, (d) hash total of the source files; signed by the accountant | `opening_balance_proofs` |
| 8 Parallel run | ADR-parallel-run-bounds: finance at HQ + 2 projects, 2 closes; daily feed to Onyx stays the official record meanwhile; **daily automated reconciliation** ESTR vs Onyx by account/open item/stock; each difference is an exception with an owner; stop criterion: no unexplained difference for 2 consecutive closes, accountant + steering committee sign | `ParallelRunReport` |
| 9 Cut-over and rollback | restore point taken before load; load is replayable; rollback = restore + re-run | runbook |

**Data Health Report ("تقرير صحة البيانات").** Generated by running the profiling invariants on the staging copy inside a **read-only sandbox tenant** (`t_trial_<id>`, time-limited, per-prospect encryption key, deletion proven by key destruction; no human views raw data without an audit line). Content, Arabic and printable: (1) one-page summary: data health score with its formula, the top 10 problems, the money at risk (e.g. sum of invoices with no VAT number, duplicate-supplier balances), (2) findings per domain with counts and masked examples, (3) **"How ESTR fixes it"**: each finding maps through `problem_catalog(problem_id -> ESTR control -> BR/FF reference -> effect)` e.g. duplicate supplier -> hard block on VAT/IBAN + merge workflow; customer without national address -> blocked from e-invoice with an exception; unbalanced entry -> impossible (deferred constraint); closed-period edit -> impossible (guard + reversal); creator approves own document -> impossible (SoD); expired document -> daily watch alert; negative stock -> policy block or exception; uncategorised spend -> report + exception; (4) a migration plan and effort, (5) method appendix. **It reports what was measured; it never promises numbers it did not measure** (before/after KPIs come from the parallel run, Phase 8).
Human/legal items: a standard NDA and data-processing agreement for prospects; legal review of the PDPL position for processing a prospect's personal data (C7).

## C5. Analytics and reporting

1. **Snapshots.** Every report, trial balance and close runs `BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY` and takes `as_of` (valid time) and `known_at` (system time) parameters; parallel report workers share one snapshot via `pg_export_snapshot()`; `estr_readonly` role with `statement_timeout` and its own pool. Test: a concurrent writer during a month-close report does not change its totals.
2. **Schema layers.** Module tables -> `pub_*` published views (versioned) -> `rpt_*` summary tables/materialized views owned by the Reporting module (balances by account x period x dimension, project cost, stock position, AR/AP ageing) maintained **incrementally from outbox events through the inbox** (idempotent), showing `refreshed_at` and watermark seq in every UI ("آخر تحديث"); fully rebuildable from movements (C0.1). Big ones are partitioned like ledgers. A streaming read replica is added only when measured report p95 or close time requires it (Phase 6 trigger), with lag shown.
3. **KPIs from movements only.** `kpi_definitions(code, name_ar, formula spec over published views, unit, direction, grain, owner, br, version, valid_during)`. CEO dashboard measures (requirements ch.16 "لوحة المدير العام"): project/PO/equipment profitability, WIP, cost overrun by cost code, cash position and 13-week forecast, AR/AP ageing, retention held, open exceptions by age, approval cycle time, close duration, data health score, PPC (Phase 7). CI test `KpiReDerivationTests`: each KPI computed from raw movements equals the dashboard value (difference zero).
4. **Events to the warehouse.** Same outbox events (with `schema_version`) feed a `ReportingSink` (first sink = the internal `rpt` schema); an external sink (NDJSON to object storage, or a BI tool) is an adapter in `Integrations/`, not a second source of truth. BI access (e.g. Power BI, since the owner uses Microsoft 365): read-only role on `rpt_*`/`pub_*` **aggregate** views only; place-restricted data stays behind the application's report endpoints that apply RLS.
5. **Semantic definitions live in the glossary.** `docs/glossary.md` gains `Measure` and `Dimension` blocks (code, Arabic definition, formula, grain, source views, owner, version); `tools/semantic/build` generates `contracts/semantic/*.json`; `SemanticCoverageTests` fails a dashboard tile or report column that references a measure not defined there.

## C6. Multi-company and multi-industry evolvability (decisions with reasons)

| Question | Options | Decision | Reason (evolvability.md / constitution) |
| --- | --- | --- | --- |
| Many companies | database per tenant vs schema per tenant vs shared tables | **keep schema per tenant** (decided, ADR-001 legacy, constitution 9) with many legal entities inside a tenant; `legal_entity_id` frozen on every document; intercompany Phase 6+ | already decided; migrating all schemas is handled by `Estr.Migrator` |
| Different behaviour per company/project | code forks, feature flags, dated policies | **dated policies** with typed schema per policy type, resolution most-specific-scope-wins as-of, explanation returned (`ExplainedResult`) | constitution 16; flags only for release/ops/permission, never money (evolvability §4) |
| New document type | new table + code vs registry | **`document_types` registry row** (module, numbering scope, posting profile, approval-route key, screens, state machine ref, attribute set) + `*.screen.json` + posting profile + route as data; header/line tables remain module-owned typed tables | evolvability table row 2 |
| Custom fields | (A) EAV rows, (B) typed `jsonb` + registry, (C) per-variant typed side tables | **B for tenant-configurable descriptive fields; C for structural variants owned by modules; A forbidden.** | EAV loses types, constraints and indexes and is the legacy `records` defect (target-arch §1.1). B: `custom_attribute_definitions(entity_type, key, type text/number/money/date/bool/choice/ref, choice_list_code, validation fragment, pii_class, valid_during, searchable, promoted_to_column)`; server composes a JSON Schema and **rejects unknown keys and wrong types**; no business rule may read `extra` (a rule that needs it forces a **promotion migration** to a real column: expand/contract); searchable attributes get expression indexes created by a numbered config-pack migration (no runtime DDL by the app role); published views expose attributes as columns |
| Extension points | | add to evolvability.md: `PolicyType`, `CustomAttributeDefinition`, `DocumentType`, `PostingProfile`, `ReportCatalog`, `KpiDefinition`, `InvariantSet`, `Reconciliation`, `CompletenessProfile`, `ImportMapping`, `Connector`, `WatchRule`, `ScoreModel` | each = data + schema + golden/seeded test, none = core edit |
| New industry (retail/POS, service centre: ADR-018) | fork vs vertical pack | **modules enabled per tenant** (`tenant_modules` dated) on the same core; contracting is the first vertical; core tables stay industry-neutral (Party, Item, Account, Document flow) | ADR-018 ambition; template `templates/module/` |

## C7. Security and privacy of data

1. **Classification.** Every column in `database/ownership.json` has a class: public, internal, confidential (financial), restricted (PII and HR), secret (credentials, keys). `ClassificationCoverageTests` fails an unclassified column; logs redact restricted/secret by name pattern and by value shape (IBAN, national id, tokens).
2. **Encryption in transit:** TLS 1.2+ (1.3 preferred) for every external hop; HSTS; PostgreSQL `sslmode=verify-full` outside the dev machine; branch <-> centre and device-agent mutual TLS with pinning (skill). **At rest:** volume/disk encryption mandatory in every deployment (BitLocker/LUKS/cloud disk) + PostgreSQL data checksums on (initdb default in 18 [VERIFY]); backups encrypted with a key the database host cannot read.
3. **Column-level envelope encryption for restricted/secret fields** (identity numbers, IBAN where required, salary details, TOTP secrets, provider keys): AES-256-GCM in the application, AAD = tenant | table | column | row id; per-tenant data key wrapped by a key in a KMS/secret store (`ISecretProvider`: environment and Compose secrets in dev, Azure Key Vault / AWS KMS / HashiCorp Vault in production); ciphertext carries `key_id` for rotation with a background re-encrypt job. **Equality search** via an HMAC blind index (separate key); fuzzy search on encrypted fields is intentionally unavailable (names are not encrypted; IDs are matched exactly).
4. **Erasure vs append-only books.** Ledgers never delete; PII lives in the sidecar so a data-subject request is satisfied by **crypto-shredding / anonymising the sidecar** while the books keep `party_id`. Where the law requires retention, retention overrides erasure and the response says so.
5. **Retention and legal hold.** `retention_policies(entity/data class, period, basis, action archive|anonymise|delete)` as dated policy; `legal_holds(scope, reason, placed_by, valid_during)` blocks the retention job, partition detach and any delete in scope. **The periods themselves (tax-record, commercial-books, labour-record, e-invoice archive) must be confirmed by Saudi legal counsel; I do not state them.** Defaults are placeholders flagged `unconfirmed`.
6. **Right to access / portability / correction (KSA Personal Data Protection Law [VERIFY current text and executive regulations with counsel]).** Each module registers a PII locator (query returning that module's rows for a `party_id`); `data_subject_requests` workflow (intake, identity check, collect, review, deliver, log) with SLA exceptions; export builder; every step audited. Employees already see "what was done in your name".
7. **Secrets.** None in files, logs or commits; `ISecretProvider`; DB role passwords via SCRAM verifier (TD-010); provider keys sealed in the DB with the install key (skill); licence signing key offline (constitution); rotation procedures in runbooks; GitHub secret scanning + push protection; `tools/secrets/scan_recorded.py` kept for golden traces. **Break-glass:** production data access by staff requires a named approval, a time-boxed role, and an audit line that is anchored (ADR-020 conditions).
8. **AI and cross-border.** The ModelGateway masks money classes and PII by default (`ai.allow_pii=false` per tenant); sending any personal data to an external model is a legal decision (PDPL cross-border rules) taken by the owner with counsel, recorded as a dated tenant policy, and shown in the audit line of every AI request.

## C8. AI-readiness: governed semantic layer and lineage

1. **Measure API, not text-to-SQL.** The assistant calls `query_measure(measure_id, dimensions, filters, as_of)`; the report engine executes the approved definition under the **caller's** permissions (place filter, money shield, clearance through the same RLS context proof). The model never sees tables and never writes SQL. The AI worker role (`estr_ai`) can read only masked `pub_*` views.
2. **Lineage on every number.** Responses carry `{measure_id, version, as_of, known_at, source_views, row_count, watermark_seq, query_fingerprint, record_links[]}`; record links point to document-flow entries down to the ledger line so the assistant can cite openable records (skill requirement). `LineageCoverageTests`: every published column has a description and an owner; every measure lists its source views (checked against `pg_depend`).
3. **Quality gating.** Before answering, the engine checks open critical/high findings in the answer's scope and appends a caveat in Arabic ("يعتمد هذا الرقم على 12 مستندًا بلا ربط حسابات") with a link to the exceptions.
4. **Retrieval over documents.** If accepted (ADR-032): `pgvector` (needs a non-stock PostgreSQL image: owner decision) with ACL and confidentiality **pre-filter** (never post-filter), embeddings made through the gateway under the PII policy; otherwise full-text (`tsvector` with the Arabic fold) first.
5. **Evaluation.** Golden Q&A set answered from a seeded dataset (numbers from measures), attack cases (instructions inside documents), isolation cases (question about another unit/tenant returns nothing); results recorded with numbers (skill: "يعمل جيدًا" is not a result).
6. Every AI request is an audit-chain line (inputs masked), budget per tenant, kill switch that does not affect approvals (constitution).

## C9. ADRs to write (drafts; numbers provisional, 022 onward)

| # | Title | Decision in one line | Status / who | Blocks |
| --- | --- | --- | --- | --- |
| 022 | Data foundations: scope, phasing and principles | Part C principles; what lands in Phase 1 vs later (C10); no Phase 2-3 business tables before their phase | **owner approval first** | everything in C |
| 023 | PostgreSQL data standards | rows 1-18 of C2, PG18 features proven on the container, ownership manifest, published views as module data contracts | tech lead/owner | P1-18/19/20 |
| 024 | Bitemporal data and dated policies | `valid_during` + `recorded_at/superseded_at`, partial EXCLUDE, `policy_types` registry, resolution and explanation | tech lead | P1-19/31 |
| 025 | Integrity engine and reconciliations | invariant metadata, findings store, exception routing, snapshots, proofs | tech lead | P1-30 |
| 026 | Party master and roles | one party, role rows, identifiers with validators, hard duplicate block, merge by alias, PII sidecar | owner (touches procurement, HR, contracting) | Phase 3 |
| 027 | Item master, UoM conversions, parts tree | exact rational conversions, item class behaviours, parts BOM | owner | Phase 3 |
| 028 | Custom attributes | typed JSONB + registry, no EAV, promotion path | tech lead | P1-32 |
| 029 | Onboarding and migration pipeline | stages 0-9, whitelisted mapping DSL, shared validators, migration periods, opening-balance proof, Data Health Report sandbox; extends ADR-019 and ADR-parallel-run-bounds | owner | P1-33, Phase 8 |
| 030 | Analytics and semantic layer | `pub_*` -> `rpt_*`, snapshots, KPI/measure definitions in the glossary, sinks, BI access | tech lead | Phase 2+ |
| 031 | Data protection | classification, envelope encryption + blind index, retention/legal hold, erasure by crypto-shredding, DSAR, cross-border AI | owner + counsel | P1-25, Phase 5 |
| 032 | AI data access | measure API, lineage contract, no text-to-SQL, pgvector decision, PII masking | owner | Phase 7 |
| 033 | Signed objects | ECDSA P-256/SHA-256 and canonical form `estr-sig/1` for authorities (deviation from "Ed25519" in the skill) | owner/tech lead | P1-23 |
| 034 | RLS context proof and session binding | HMAC proof verified in the database; honest threat model | tech lead | P1-25b |
| 035 | Confidentiality and clearance | levels, clearances, access log, AND-ed policies | tech lead | P1-22 |
| 036 | External anchor storage (WORM) | Object Lock/immutable storage, write-once credential, frequency, incremental verify | owner (which storage) | P1-29 |
| 037 | Operations baseline | OpenTelemetry stack and telemetry data policy, backup RPO/RTO, restore drill, load-test gates | owner (RPO/RTO) | P1-36/38/39 |
| sync | ADR-sync-protocol (P0-7) | accept/reject/compensate matrix with measured numbers | owner | Phase 7 |
| existing | accept ADR-017, 020, 021; answer ADR-branch-server-os and ADR-approval-auto-and-postpone | | owner/tech lead | see 0.2 |

## C10. Phase placement (what lands now, what waits)

Rule (MASTER-PROMPT line 106): new scope after a gate needs an owner-approved ADR. The owner's request is the trigger; **ADR-022 is the single approval that authorises the rows marked "Phase 1 now"**. Nothing in Phases 2-8 moves forward without its own decision.

| Item | Phase | Why there |
| --- | --- | --- |
| ADR set 022-037, glossary `Measure`/`Dimension` format, `database/ownership.json`, DB standards tests, table boundary test | **1 now** | cheapest before the second module; closes TD-014/036 |
| Temporal kit, bitemporal assignments, dated policy store, calendars, `ref_currencies`/`ref_uom`/`ref_countries`, document-type registry, `tenant_modules` | **1 now** | SLA/escalation, precision invariant and every later module need them; platform-level, no business scope |
| Partitioning of `audit_log`/`outbox`/`idempotency_keys`, `inbox`, partition maintenance, retention hooks | **1 now** | tables are nearly empty; later conversion is a rewrite |
| Integrity engine + findings + exception integration + reconciliation object + seeded-corruption pattern | **1 now** | delivers constitution 17 and the "daily checks" the gates require from Phase 2 |
| Staged import framework + Arabic error report + batch/hash totals (+ mapping DSL v1) | **1 now** | it is Phase 1 slices 9-10 of the delivery plan |
| Custom attribute registry | **1 (late)** | the screen engine's `extraFields` needs a governed destination |
| Envelope encryption primitive, `ISecretProvider`, classification manifest | **1 now** | MFA secrets (P1-25) need it |
| Party master tables, duplicate detection v1, completeness profiles, supplier/customer Excel importers, Data Health Report v1 on party/item files | **3** (design accepted now) | procurement needs suppliers; owner may bring the Data Health Report forward by ADR |
| Numbering service, document flow, tax codes, FX, GL partitioned and chained, period close proofs, trial balance snapshot, GL invariants and reconciliations, chart-of-accounts importer | **2** | Phase 2 slices 1-8 |
| Item master + UoM, cost codes/WBS, GRNI reconciliation, cost-plan invariants | **3** | |
| Assets/equipment ownership dated rows, PO/contract data, retention/advance reconciliations | **4** | |
| Employees/workers as party roles, PII encryption at scale, stock moves partitioned and batch-chained, stock valuation reconciliation, anomaly baselines | **5** | |
| Bank/treasury reconciliations, `rpt_*` + CEO dashboard + KPI re-derivation tests, read replica decision, warehouse sinks, DSAR tooling, restore drill on a large dataset | **6** | |
| Branch sync tables (inbox/outbox/resequencer in production form), readiness bundle, AI measure API and retrieval | **7** | |
| Onyx adapter, opening-balance proof, parallel run, before/after KPI report, installer | **8** | |


---

# 4. Ordered execution plan

Roles (Ruflo agent types): **ARCH** = ruflo-swarm:architect (design, ADR, contracts); **CODE** = ruflo-core:coder (implements; owns the listed paths); **REV** = ruflo-core:reviewer (never the writer of the slice; re-runs commands, quotes output, mutation-proofs the new tests); **RES** = ruflo-core:researcher (spikes, official-source reading, evidence). **LEAD** = the coordinating session (single-writer files, STATE.md, integration commits, owner contact).
Command legend: **[B]** `dotnet build Estr.sln -warnaserror` · **[U]** `dotnet test --project tests/Estr.UnitTests` · **[A]** `dotnet test --project tests/Estr.ArchitectureTests` · **[I]** `dotnet test --project tests/Estr.IntegrationTests` (Testcontainers, Docker running) · **[G]** `dotnet test --project tests/Estr.GoldenTests` · **[V]** `dotnet run --project src/Hosts/Estr.Migrator -- verify` (against a container, never `estr_dev`) · **[W]** `npm --prefix web run lint && npm --prefix web test && npm --prefix web run build` · **[P]** `npm --prefix web run test:browser` · **[C]** `node tools/design-tokens/build.mjs --check; python tools/screens/verify.py; python tools/reference-calcs/verify_cases.py`. Every slice runs [B] + the suites it touches before the reviewer, and the reviewer re-runs them. Results go to STATE.md by LEAD with the command and the real output.
Points follow the delivery-plan scale (1,2,3,5,8,13). **No date is promised**: velocity has not been measured (delivery plan §5: three measured cycles first). Totals: Phase 0 gate ~87 pts, Phase 1 ~222 pts. Per §5.5 about 30% of capacity stays free as margin, so plan the "must" work at 70%.

## 4.1 Waves and parallel groups (no file overlap inside a wave)

| Wave | Starts when | Parallel groups (each owns disjoint paths) |
| --- | --- | --- |
| **0** | now | LEAD asks the owner the section-5 questions. ARCH drafts ADR-022..037 (`docs/adr/ADR-02x-*.md` only). RES writes `docs/engineering/pg18-verified.md` (PG 18.7 container tests of `uuidv7()`, `WITHOUT OVERLAPS`, partial EXCLUDE, partitioned PK rules, trusted extensions, generated columns) and reads Docker's subscription terms and ZATCA's QR tag table (official pages only). No code. |
| **1** | owner approves ADR-022 | **G1** P0-8 golden (golden/**, tools/golden-extractor/**, docs/business-rules new files, `tests/Estr.GoldenTests/GoldenCoverageTests.cs`, `docs/rebuild/phase23-scope.json`) · **G2** P0-7 sync spike (tools/spikes/sync/**, `tests/Estr.IntegrationTests/Spikes/Sync*`, ADR-sync-protocol) · **G3** P0-2 Worker + Docker + Compose (src/Hosts/Estr.Worker/**, deploy/docker/**, deploy/compose/**, deploy/smoke.*) · **G4** P1-17 hygiene (eng/Estr.Analyzers/**, Desktop `MainViewModel.cs`, workflow error codes) then P1-18 DB standards (database/ownership.json, database/grants/tenant/**, database/migrations/CHECKSUMS, tests/Estr.ArchitectureTests/Database*, TableBoundary*, Rls*) · **G5** P0-3 codegen (tools/openapi-codegen/**, web/src/api/**, src/Clients/Estr.ApiClient/**, `src/Hosts/Estr.Api/OpenApiSetup.cs`) · **G6** P0-10(a) and P0-13 (docs/rebuild/owner-review/**, golden/requirements/**, tools/reference-calcs/**, golden/schema/**) |
| **2** | tools approved and installed; G3/G5 merged | **G7** P0-4 Angular + Playwright (web/**, contracts/screens/diagnostics.*) · **G8** P0-5 Capacitor (mobile/**) · **G9** P0-6 branch skeleton (deploy/branch/**, `tests/.../BranchServerCompositionTests.cs`) · **G10** P0-11 ZATCA (tools/spikes/zatca/**, tests/Estr.UnitTests/Spikes/**) · **G11** P0-9 (22 cases) after P0-8 · **G12** P0-10(b-d) · **G13** P1-16a (contracts/screens/** vectors) then P1-16b (web/src/screen-engine/**) ∥ P1-16c (src/Clients/Estr.Desktop/**) · **G14** P1-19 temporal (src/Platform/Access/**, src/BuildingBlocks/Estr.Persistence/Temporal*, platform 0002 extensions, tenant 0013) ∥ **G15** P1-31 reference/policies/calendars (new `src/Platform/Reference/**`, tenant 0015) ∥ **G16** P1-20 partitions (Persistence `Outbox*`/`Audit*`/idempotency files, `src/Platform/Audit/**`, 0014) |
| **3** | G14/G15/G16 merged; P0-14 review done | **G17** P1-21 money classes (Access + Workflow, 0016) — runs alone on Workflow · **G18** P1-35 golden driver (src/BuildingBlocks/Estr.Testing/**, tests/Estr.GoldenTests/**) · **G19** P1-30a integrity runner (new `src/Platform/Integrity/**`; the invariant-header commit merges first, small, so nobody rebases onto reformatted files late) · **G20** P1-36 observability (new `Estr.Observability` project; LEAD applies the `Program.cs` lines) · **G21** P1-32 custom attributes (new `src/Platform/Attributes/**`, 0025) |
| **4** | G17 merged | **G22** P1-22 confidentiality (Access policies on all tables, 0017) ∥ **G23** P1-23 delegation (new `src/Platform/Delegation/**`, 0018; after ADR-033 accepted) ∥ **G24** P1-24 job positions (Organization, 0019) ∥ **G25** P1-27 exceptions module (new `src/Platform/Exceptions/**` + Workflow extraction, 0022) ∥ **G26** P1-25a MFA/sessions (Identity, 0020) ∥ **G27** P1-29 audit/WORM (Audit module + anchors, 0028) ∥ **G28** P1-33 staged import (new `src/Platform/Import/**`, 0026) |
| **5** | G22, G25 merged | **G29** P1-28 workflow depth (Workflow, 0023) ∥ **G30** P1-25b context proof (Persistence `NpgsqlUnitOfWork`, policy rewrite, 0021) ∥ **G31** P1-26 rate limiting (Estr.Web, Identity policy rows 0027) ∥ **G32** P1-30b reconciliations ∥ **G33** P1-16d admin screens (screen definitions only) ∥ **G34** P1-34 ∥ **G35** P1-40 (tests/Estr.Desktop.UiTests/**, CI web job; LEAD edits ci.yml) |
| **6** | endpoints stable | **G36** P1-37 supply chain (LEAD-only files: ci.yml, props, dependabot: runs in a quiet window) · **G37** P1-38 backup/restore drill (ops/**, docs/runbooks/**) ∥ **G38** P1-39 load/perf (tests/load/**, FF-11 tests) |
| **7** | all merged | P0-14 (done earlier), P0-15 and P1-41 gates by LEAD + a REV who wrote none of it; owner signatures |

## 4.2 Slice table

| ID | Slice | Roles (writer / reviewer) | Depends | Verification (besides the legend) | Pts |
| --- | --- | --- | --- | --- | --- |
| P0-1 | Approve and install tool batch 1 (JDK 21, Android SDK, Playwright browser, JDK 11) | LEAD, owner | Q2, Q3 | `java -version`, `echo %JAVA_HOME%`, `sdkmanager --list_installed`, `adb version`, `npx playwright --version` printed | 1 |
| P0-2 | Worker host, Dockerfiles, Compose, smoke | CODE / REV | none | compose block in A1; [B][A][I] | 8 |
| P0-3 | OpenAPI + generated clients (TS, C#) | CODE / REV | P0-2 (Program.cs order) | `node tools/openapi-codegen/build.mjs --check`; [B][W][U] | 5 |
| P0-4 | Angular skeleton + Playwright | CODE / REV (P0-14) | P0-3 | [W][P] + design-token check | 5 |
| P0-5 | Capacitor Android build and run | CODE + RES / REV | P0-1, P0-2, P0-4 | gradle + adb block in A1 | 8 |
| P0-6 | Branch-server skeleton | CODE / REV | P0-2; ADR-branch-server-os for the final form | [A] + two-stack offline run | 5 |
| P0-7 | Sync spike + ADR | ARCH design, CODE harness / REV | none | `dotnet test --filter SyncSpike` | 13 |
| P0-8 | Golden cases for the 33 recorded rules + scope file + coverage test | CODE / REV | none | `emit-cases.cjs`, `verify_cases.py`, [G] coverage line | 8 |
| P0-9 | Record + 22 cases | CODE / REV | P0-8 | extractor run + [G] `coverage: 55/55` | 8 |
| P0-10 | BR-REQ pack (24 chapters) + owner review | ARCH rules, CODE reference calc / REV | P0-8 (schema) | `verify_cases.py`, [G] `requirements: 24/24` | 13 |
| P0-11 | ZATCA QR 7-9 | RES + CODE / REV | owner file; JDK 11 | validator `[QR] PASSED` per order | 3 |
| P0-12 | Onyx file inventory | RES + CODE / REV | owner files | hashes + counts in `onyx-inventory.md` | 3 |
| P0-13 | Glossary review pack and sign-off | RES prepares, LEAD applies | two reviewers | `git diff docs/glossary.md` | 2 |
| P0-14 | Angular + mobile independent review | REV | P0-3,4,5 | axe, audit, manifest dump, re-run of all | 3 |
| P0-15 | Phase 0 gate row, PR #2 | LEAD + REV | all above | block in 4.4 | 2 |
| P1-16 | Screen engine and fieldRules (a spec+vectors 5, b Angular 8, c WPF 8, d admin screens 5) | ARCH(a), CODE / REV | P0-3 | [W][P][C][A] + render-summary byte-equality test + WPF UIA | 26 |
| P1-17 | Hygiene bundle | CODE / REV | none | [B][U][A][I]; analyzer positive/negative tests | 3 |
| P1-18 | DB standards, ownership manifest, grants split, FF-05, FF-03b, immutability | CODE / REV | RES pg18-verified | [A][I][V] + 4 mutation proofs | 8 |
| P1-19 | Temporal kit, bitemporal assignments, dated security policy, grant removal | ARCH(ADR-024), CODE / REV | P1-18 | [I][V][U]; overlap/retro tests | 8 |
| P1-20 | Partition + retention + inbox | CODE / REV | P1-18, RES | [I][V]; 1M-line chain test; `EXPLAIN` pruning test | 8 |
| P1-21 | Money classes, limits, step currency, BR-WF18 | CODE / REV | P1-19, P1-31 | [I][G][U]; 4 shield tests | 8 |
| P1-22 | Confidentiality and clearance | ARCH(ADR-035), CODE / REV | P1-21 | [I][A][V]; matrix + direct-SQL tests | 8 |
| P1-23 | Signed delegation, on-behalf-of | ARCH(ADR-033), CODE / REV | P1-21 | [I][U]; 8 crypto/rule tests; golden scenario | 13 |
| P1-24 | Job positions, leaver flow, TD-027 | CODE / REV | P1-19 | [I][V] | 5 |
| P1-25a | MFA, sessions, device store | CODE / REV | ADR-031 primitive | [I][U][P]; BR-SEC cases | 8 |
| P1-25b | RLS context proof, SCRAM, tenant registry | ARCH(ADR-034), CODE / REV | P1-22 | [I][A]; forged-context test; overhead number | 5 |
| P1-26 | Rate limiting, discovery alert | CODE / REV | P1-25a | [I]; burst test | 3 |
| P1-27 | Exceptions module, watch skeleton | CODE / REV | P1-21 | [I][A][V] | 8 |
| P1-28 | Workflow depth (a) | CODE / REV | P1-27, P1-31 | [I][G]; weekend/holiday SLA | 13 |
| P1-29 | Audit hardening, WORM store | ARCH(ADR-036), CODE / REV | P1-20, owner Q6 | [I][V] with anchors; S3-compatible container tests | 8 |
| P1-30 | Integrity engine v1 (a 8, b 5) | ARCH(ADR-025), CODE / REV | P1-18 | [I][V]; seeded-corruption suite | 13 |
| P1-31 | Reference data, policy store, calendars, document types | ARCH(ADR-024), CODE / REV | P1-18 | [I][G]; policy golden cases | 8 |
| P1-32 | Custom attribute registry | ARCH(ADR-028), CODE / REV | P1-31 | [I][A] | 8 |
| P1-33 | Staged import framework | ARCH(ADR-029), CODE / REV | P1-30a, P1-31 | [I]; 3 templates; Arabic report sample attached | 13 |
| P1-34 | ExplainedResult everywhere, semantic format | CODE / REV | none | [A] FF-09 mutation proof | 3 |
| P1-35 | Golden driver | CODE / REV | P0-8 | [G]: BR-MNY01-04, BR-WF17/18 pass for real | 8 |
| P1-36 | Observability | CODE / REV | none | [I]; `NoSecretsInLogsTests`; trace screenshot from the dev backend | 8 |
| P1-37 | Supply chain | CODE / REV | P0-2 | locked restore, audit, SBOM artifacts, provenance verify output | 5 |
| P1-38 | Backup/restore drill | CODE / REV | P1-20, owner Q6 | drill report with timings | 8 |
| P1-39 | Load/perf baseline | CODE / REV | most endpoints | k6 summary vs `baseline.json`; FF-11 | 8 |
| P1-40 | Desktop smoke, Playwright CI, parity | CODE / REV | P1-16 | UIA smoke output + screenshot; CI run id | 5 |
| P1-41 | Phase 1 gate | LEAD + REV | all | gate block in B5 | 3 |

Data-system slices not in the Phase 1 list (design accepted in Phase 1, built in their phase): party master and duplicate detection v1 (Phase 3 slice 1), item master (Phase 3), numbering + document flow + GL reconciliations (Phase 2), Data Health Report v1 (Phase 3, or earlier by owner ADR), `rpt_*`/KPIs (Phase 6), Onyx adapter and opening-balance proof (Phase 8). Each will be sized when its phase is planned.

## 4.3 Migration number reservations (apply order = number; merge in numeric order)

platform `0002_extensions` (btree_gist, pg_trgm; P1-19) · tenant `0013` temporal + assignments (P1-19) · `0014` partitions + inbox (P1-20) · `0015` reference/policies/calendars/document types (P1-31) · `0016` money classes/limits/step currency/BR-WF18 (P1-21) · `0017` confidentiality (P1-22) · `0018` authorities (P1-23) · `0019` job positions (P1-24) · `0020` MFA/sessions (P1-25a) · `0021` RLS context proof (P1-25b) · `0022` exceptions (P1-27) · `0023` workflow depth (P1-28) · `0024` findings/reconciliations (P1-30) · `0025` custom attributes (P1-32) · `0026` staging (P1-33) · `0027` rate-limit policy rows (P1-26) · `0028` anchor metadata (P1-29). A slice may need to renumber if its dependency slips; LEAD owns the table. Applied migrations are never edited (constitution 7); mistakes get a new number or an ADR-021 repair.

## 4.4 Phase 0 gate command block (output pasted into STATE, nothing summarised)

```
dotnet build Estr.sln -warnaserror
dotnet test --project tests/Estr.UnitTests
dotnet test --project tests/Estr.ArchitectureTests
dotnet test --project tests/Estr.IntegrationTests --output Detailed        # prints "PostgreSQL mode: container; server_version 18.x"
dotnet test --project tests/Estr.GoldenTests                               # prints coverage 55/55 and requirements 24/24
dotnet test --project tests/Estr.IntegrationTests --filter "FullyQualifiedName~SyncSpike"
node tools/golden-extractor/emit-cases.cjs --recorded golden/_recorded --scope docs/rebuild/phase23-scope.json --out golden --check
python tools/reference-calcs/verify_cases.py
python tools/screens/verify.py ; node tools/design-tokens/build.mjs --check ; node tools/openapi-codegen/build.mjs --check
npm --prefix web ci ; npm --prefix web run lint ; npm --prefix web test ; npm --prefix web run build ; npm --prefix web run test:browser
docker compose -f deploy/compose/compose.yaml up -d --build --wait ; pwsh deploy/smoke.ps1 ; docker compose -f deploy/compose/compose.yaml run --rm migrator verify ; docker compose -f deploy/compose/compose.yaml down -v
cd mobile\android ; .\gradlew.bat assembleDebug ; adb install -r app\build\outputs\apk\debug\app-debug.apk ; adb exec-out screencap -p > artifacts\mobile-ping.png
gh run list --branch merge/local-into-github --limit 1    # CI run id and conclusion for linux, windows, web, contracts, compose, android
```
The gate is "passed" only for the lines whose output is in STATE. Platforms not exercised (iOS, a real branch server on Linux hardware, heavy concurrent load) stay under "ما لم يُختبر".

## 4.5 Main risks of this plan

1. **Scope creep:** Part C is large. Mitigation: ADR-022 is the only door; the "Phase 1 now" list is closed; anything else is a Phase 2+ item with its own decision.
2. **Parallel agents colliding:** single-writer files, reserved migration numbers, path ownership per group, small integration commits by LEAD.
3. **Unverified external facts** (Capacitor/Android level, PG 18 features, PDPL text, retention periods, ZATCA tag order): each marked `[VERIFY]` with the verifying step; none is asserted as fact.
4. **Owner/human dependencies** (Onyx files, accountant, project manager, counsel, SDK file): Phase 1 backend work does not wait for them; Phase 0 gate does.
5. **Window of rework:** partition conversion and bitemporal assignments touch live tables; both run now while data is minimal, with chain-equality and `verify` proofs.
6. **Context-proof honesty:** B4.2 improves safety against SQL-level attackers only; stated in ADR-034 so the owner is not told more than is true.

---

# 5. Questions for the owner (الأسئلة للمالك)

عشرة قرارات فعلية، لكلٍّ توصيتي. الباقي سأقرره وأسجّله.

1. **اعتماد أساس البيانات:** هل تعتمد ADR-022 (نبني في المرحلة 1 أساسات البيانات فقط: الزمن الثنائي، التقسيم، محرك السلامة، المراجع، الاستيراد المرحلي، تسجيل الحقول المخصصة، ولا نبني جداول أعمال المرحلتين 2 و3 قبل وقتها)؟ وهل تقبل ADR-017 و020 و021 (أو تسمّي قائد التقنية الذي يقبلها)، وADR-033 (توقيع التفويض بـECDSA P-256 بدل Ed25519 لأن .NET لا يوفر Ed25519 أصلًا)؟ **الموصى:** نعم للأربعة.
2. **الأدوات (دفعة أولى، بعد موافقتك فقط):** Temurin JDK 21 وضبط `JAVA_HOME` (عندك الآن Java 8)؛ أدوات سطر أوامر أندرويد وSDK (`platform-tools`، `platforms;android-36` بعد التحقق من إصدار Capacitor، `build-tools;36.0.0`)؛ متصفح Chromium لـPlaywright؛ Temurin JDK 11 بجانبها لمدقق ZATCA. بلا Android Studio. وسؤال تابع: هل عندك **جوال أندرويد حقيقي** بكابل USB (الأسرع)، أم نستعمل المحاكي (يحتاج تفعيل Windows Hypervisor Platform)؟ **الموصى:** وافق على الدفعة، واستعمل جوالًا حقيقيًا.
3. **الحزم (كل واحدة بسطر سبب ورخصة):** مولِّدات العميل (`openapi-typescript`، `openapi-fetch`، Kiota، `Microsoft.Extensions.ApiDescription.Server`)، Capacitor وإضافة التخزين الآمن، OpenTelemetry، `ExcelDataReader`، FlaUI، `@axe-core/playwright`. **الموصى:** نعم. أدوات لاحقة (k6 وTrivy وCycloneDX وcosign عبر حاويات أو CI، وتوزيعة Ubuntu 24.04 على WSL) أسألك عنها قبل كل واحدة.
4. **ADR خادم الفرع:** لينكس Ubuntu LTS مع Docker Engine أم ويندوز مع Docker Desktop؟ **الموصى:** لينكس LTS (بلا رسوم ترخيص Docker Desktop، ويناسب جهازًا صغيرًا بلا فريق)، وسيتحقق الوكيل من شروط Docker الحالية من موقعهم قبل أن يُكتب القرار.
5. **ADR الاعتماد الآلي والتأجيل وتفويض الإجازة (مفتوح ويوقف جزءًا من الاعتماد والتفويض):** (أ) هل يُعتمد آليًا ما دون حد صغير لفئة مال محددة؟ (ب) هل يُضاف «تأجيل» بموعد إلزامي ولا يزيد على مرتين؟ (ج) هل يبدأ تفويض الإجازة وينتهي آليًا من طلب الإجازة، ولا يتجاوز سقف المفوِّض ولا يُعاد تفويضه؟ **الموصى:** نعم للثلاثة بالشروط المكتوبة في الـADR (سياسة مؤرخة، سقف شهري، عيّنة مراجعة 10%، المنشئ ≠ المستفيد).
6. **أين تُحفظ نقاط تثبيت التدقيق خارج القاعدة، وأهداف النسخ الاحتياطي؟** تخزين كائنات بخاصية القفل (Azure Blob immutable إن كان لديكم Azure أو Microsoft 365، وإلا S3 مع Object Lock)، وهدف النسخ: المركز RPO 15 دقيقة وRTO 4 ساعات، والفرع RPO 24 ساعة. **الموصى:** Azure Blob immutable إن توفر حساب، وإلا S3، وبالأهداف المذكورة.
7. **هوية تطبيق الجوال:** معرّف التطبيق (`applicationId`) نطاق معكوس لا يتغير بعد النشر. ما نطاق المنتج الذي نبني عليه الاسم؟ **الموصى:** نطاق إستر نفسه إن كان مسجلًا، لا اسم شبيل، لأن المنتج يُباع لغيرهم.
8. **الأشخاص والتواقيع:** سمِّ المحاسب (يوقّع حالات المال الذهبية والمسرد وحالات المتطلبات المالية)، ومدير المشروع (المسرد وحالات التكلفة والمعدات)، ومستشارًا قانونيًا (فترات الاحتفاظ، ونظام حماية البيانات الشخصية، وإرسال بيانات لنموذج خارج المملكة). **الموصى:** تسميتهم الآن ومنح كل واحد جلسة مراجعة قصيرة لكل دفعة، لا مرة واحدة في النهاية.
9. **ملفان من عندك:** (أ) تصدير أونكس: ميزان المراجعة لسنة مقفلة والسنة الحالية، وسطور الأستاذ لشهر كامل، والموردون والعملاء بأرصدتهم، والأصناف والمخزون، والمشاريع، والأصول، وأوامر الشراء المفتوحة؛ أو ملف `.dmp` مع إصدار Oracle ومجموعة المحارف؛ (ب) حزمة ZATCA SDK الحالية (3.4.8) من بوابة الهيئة، أو إذن بتنزيلها من الموقع الرسمي. **الموصى:** أرسل CSV أو Excel أولًا (أسهل وأسرع من `.dmp`).
10. **«تقرير صحة البيانات» لكسب الشركات المحتملة:** هل تريد مسارًا موازيًا أبكر يُري أي شركة مشاكل بياناتها الحالية بتقرير عربي وكيف يعالجها إستر (بعد الأستاذ العام وجدول الأطراف، بـADR-029 وبيئة تجربة معزولة تُحذف بإتلاف المفتاح)، مع قبول أن أول تقرير يعمل على ملفات Excel للأطراف والأصناف وميزان المراجعة فقط؟ **الموصى:** نعم، بعد نهاية المرحلة 2، وبصياغة قانونية لاتفاق معالجة البيانات مع كل شركة.

**أعمال على جهازك أنت (لا يلمسها أي وكيل):** إيقاف الخادم وأخذ `pg_dump` ثم `.\eng\dev.ps1 db-setup` لتطبيق 0011 و0012 على `estr_dev` من PowerShell عادي (لا من داخل Claude Desktop)، وقرار حذف نسخة المفتاح الخاص المكررة في مجلد الحزمة، وضبط `PATH` ليظهر `gh` في الصدفة الجديدة.

---

# 6. What this plan does not claim

- Nothing here was executed or tested; every command is a plan with the evidence it must produce.
- Tool versions beyond those I read from the machine (node 26.13.0, npm 11.20.0, dotnet 10.0.404, Docker 29.9.3, Compose 5.7.1, Python 3.14.0, java 27.0.1 with JAVA_HOME at JRE 8) are marked `[VERIFY]`; Capacitor's Android API level, the exact SDK build numbers and the `commandlinetools` revision must be read at install time.
- PostgreSQL 18 feature claims, KSA data-protection and retention rules, ZATCA tag order, VAT/CR/IBAN/national-id validation rules are marked `[VERIFY]` or "confirm with counsel"; none is a fact in this document.
- The memory-store and post-task hook commands of the architect workflow were not run (they would download packages through `npx`; "no installs"). LEAD can record the decisions after the owner answers section 5.
- No estimate is a commitment: velocity is unmeasured, and the delivery plan forbids a date before three measured cycles.
