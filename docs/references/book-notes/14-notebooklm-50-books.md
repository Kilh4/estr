# دفتر NotebookLM للمالك: «Software Architecture and JavaScript Design Guide» (50 مصدرًا) — 17 نوفمبر 2026

**طريقة العمل وحدودها:** لم أقرأ نصوص الكتب الخمسين. سألت الدفتر تسعة أسئلة مركّزة، وكل سؤال يقصر الإجابة على مجموعة كتب سمّيتها. الإجابات مولَّدة آليًا (Gemini) ومستندة إلى المصادر بإحالات رقمية لم أفتحها واحدةً واحدة. راجعت المعادلات على ما أعرفه، وصحّحت أربعة أخطاء:
1. منحنى ZATCA: كُتب «P-256 (secp256k1)»، وهما منحنيان مختلفان. يبقى بندًا مفتوحًا للتحقق من نص المعيار.
2. معادلة عدم الاستقرار: انقلبت فيها Ca وCe. الصحيح `I = Ce/(Ca+Ce)`.
3. معادلة هامش الجدول عند Cohn: تشوّهت. الصحيح `√Σ(w−a)²`.
4. تجزئة أول فاتورة في ZATCA: القيمة المذكورة (`47DEQpj8…`) هي تجزئة النص الفارغ لا الحرف "0"، تحققت من ذلك بالحساب.

ونبّه الدفتر بنفسه إلى أن المتوسط المتحرك والتمهيد الأسي غير موجودين في المصادر. وما وصفه عن «معالجة الفاتورة المرفوضة» استنتاج منه لا اقتباس.

## قائمة المصادر الخمسين
89999.pdf (قاموس بيانات الفاتورة الإلكترونية) · ZATCA Electronic Invoice Security Features Implementation Standards · Accounting Information Systems · Agile Estimating and Planning (Cohn) · API Design Patterns (Geewax) · Lean Construction Principles to Highway Projects · ASP.NET Core in Action · Building Evolutionary Architectures · Benefits and challenges of cloud ERP (مراجعة منهجية) · Building Microservices (Newman) · Business Process Management · Computer Systems: A Programmer's Perspective · C# in Depth · Clean Architecture · Clean Code · Cloud-Based Enterprise Systems (Healthcare & Finance) · Construction Contracts Law and Management · Construction Management · Cryptography Engineering · CSS The Definitive Guide · Database System Concepts · Design Patterns (GoF) · Designing Data-Intensive Applications · Digital Transformation through Enterprise Systems · Distributed Systems Concepts and Design · Docker Deep Dive · Domain-Driven Design · EFD 41-09 CEM 30100 · Effective C# · Effective Java · ejise vol18 article947 · Eloquent JavaScript · Enterprise Architecture at Work · Enterprise Integration Patterns · ERP Global Opportunities and Challenges · enterprise resource planning (LPU) · Enterprise Systems for Management · Enterprise Systems Integration · Fundamentals of Database Systems · Hacking: The Art of Exploitation · High Performance MySQL · JavaScript The Good Parts (نسختان) · Kubernetes in Action · Lecture Notes on Construction Planning and Scheduling · Mathematics for Machine Learning · Microservices Patterns (Richardson) · Network Security Essentials · Operating System Concepts · Practical Malware Analysis.

**لم تُسأل عنها:** CSS The Definitive Guide، Effective Java، JavaScript The Good Parts، Eloquent JavaScript. هي كتب لغات لا تغيّر قرارًا معماريًا في إستر.

# NotebookLM Q1 — Construction algorithms (sources: Construction Management; Construction Contracts Law and Management; Lecture Notes on Construction Planning & Scheduling; Lean Construction Highway Projects; EFD 41-09 CEM 30100)
## CPM
- Forward: ES_start=0; ES_j=max_i(EF_i+lag_ij); EF_j=ES_j+T_j (end-of-day convention EF=ES+RD-1); PD=max EF terminal.
- Backward: LF_terminal=PD; LF_i=min_j(LS_j-lag_ij); LS_i=LF_i-T_i.
- TF=LS-ES=LF-EF; FF=min_succ(ES_j)-EF_i; IndF=max(0,min_succ ES_j - max_pred LF_k - T_i); critical = TF=0 chain.
- Relations: FS ES_j=EF_i+lag; SS ES_j=ES_i+lag; FF EF_j=EF_i+lag; SF EF_j=ES_i+lag.
## Resources
- Leveling (unconstrained PD): minimise sum(R_t^2) (method of moments) by shifting TF>0 activities within float; techniques smoothing, splitting, stretching, crunching.
- Allocation (Rmax): per day sum demand; if >Rmax rank by min TF, then min LS, then shortest duration; delay lower priority; PD may extend.
## EVM
- PV/BCWS, EV/BCWP=PC×BAC, AC/ACWP. CV=EV-AC, SV=EV-PV, CPI=EV/AC, SPI=EV/PV.
- ETC=BAC-EV (budget rate) or (BAC-EV)/CPI; EAC=AC+(BAC-EV)/CPI (or BAC/CPI); VAC=BAC-EAC; TCPI_BAC=(BAC-EV)/(BAC-AC); TCPI_EAC=(BAC-EV)/(EAC-AC).
- Earned schedule: C=whole periods with PV<=EV; I=(EV-PV_C)/(PV_{C+1}-PV_C); ES=C+I; TV=ES-AT; TPI=ES/AT; IEAC(t)=PD/TPI.
## Progress measurement
- Units completed PC=AQWP/BQAC; incremental milestones (fixed % steps per stage); cost/hours ratio; supervisor opinion (minor items); project PC weighted = sum(PC_i×BCAC_i)/sum BCAC_i.
## Commercial
- IPC: gross = executed work value + approved unfixed materials on site; net = gross - retention - advance recovery - previous certified.
- Retention 3-5% (up to 10%); 50% at practical completion, 50% at end of defects liability / final certificate.
- Advance recovery proportional to progress until fully recovered.
- Variation valuation hierarchy: bill rates (similar character & conditions) → star/adjusted rates (similar character, different conditions/quantities) → fair rates/dayworks (labour+material+plant cost + markup).
- Claims: written notice within contractual period (e.g., 28 days) + contemporary records. HO overhead: Hudson = (HO OH%/100)×(contract sum/contract period)×delay; Emden = (total OH&profit/turnover)×(contract sum/period)×delay.
- LDs daily rate after certificate of non-completion; EOT extends completion date and relieves LDs for the period.
## WBS / cost codes
- Project→deliverable→subsystem→cost account→work package→activity; work package: distinct boundary, dates, cost, linked to control account; WBS×OBS = control accounts.
- Code: project-area-work type (CSI MasterFormat)-distribution (1 labour,2 perm materials,3 temp materials,4 installed equip,5 construction plant,8 subcontract,9 overhead).
## Lean (Last Planner)
- Master (should) → lookahead 3-6 weeks screening constraints (can) → weekly work plan (will) → done; PPC = completed planned/planned ×100 weekly, with root cause per miss.
- Constraint log categories: drawings/RFIs, materials, equipment, labour, space/access, predecessor, permits.


# NotebookLM Q2 — ZATCA security standard (+ data dictionary 89999.pdf), Cryptography Engineering, Network Security Essentials, Accounting Information Systems
## ZATCA (cited to the standard)
- SHA-256; ECDSA 256-bit; signature SHA256withECDSA. NOTE: answer wrote "P-256 (secp256k1/NIST P-256)" — these are different curves; must verify in the standard text (ZATCA SDK uses secp256k1). Open item.
- XAdES enveloped B-B (ETSI EN 319 132-1) for XML; PAdES for PDF/A-3. Canonicalization XML-C14N 1.1 on SignedInfo; transforms exclude ext:UBLExtensions, cac:Signature, cbc:ID='QR'; digest SHA-256 Base64.
- PIH (KSA-13) = Base64 SHA-256 of previous invoice (excl. QR KSA-14 & stamp KSA-15); first invoice seed = hash of "0". VERIFIED WRONG: 47DEQpj8… is SHA-256 of the EMPTY string. SHA-256("0") Base64 of bytes = X+zrZv/IbzjZUnhsbWlsecLbwjndTpG0ZynXOif7V+k=; Base64 of the hex string = NWZlY2ViNjZmZmM4NmYzOGQ5NTI3ODZjNmQ2OTZjNzljMmRiYzIzOWRkNGU5MWI0NjcyOWQ3M2EyN2ZiNTdlOQ== (the form seen in ZATCA samples). Confirm with SDK.
- ICV (KSA-16) sequential per EGS unit +1, no gaps. UUID KSA-1 RFC 4122.
- QR: Base64 TLV (tag 1B, length 1B, UTF-8 value), ≤700 chars; tags 1 seller name, 2 VAT no., 3 timestamp ISO8601, 4 total with VAT, 5 VAT total, 6 hash(32B), 7 ECDSA signature, 8 public key, 9 ZATCA CA signature of stamp cert (simplified). Simplified = tags 1-9; standard = 1-8 (cleared by ZATCA).
- CSR PKCS#10 signed by EGS key: CN (EGS name/asset no.), SN in SAN "1-maker|2-model|3-serial", organizationIdentifier 15-digit VAT (starts/ends 3), OU branch, O legal name, C=SA, invoice type 4-digit "TSCZ" (1100 = standard+simplified), registeredAddress (short address), businessCategory (industry).
- CSID up to 5 years; renewal = new CSR, old revoked; revoke on key compromise/decommission/wrong data; CRL valid 7 days → EGS can operate ≤7 days offline on CRL; OCSP alternative.
- Private key: FIPS 186 generation, non-exportable, HSM or SSM, disk encryption for software store.
- Clearance (standard B2B) real-time before sending to buyer; reporting (simplified B2C) within 24h. OAuth basic with CSID as client id + secret.
- Rejection handling (answer's own inference, not quoted): don't overwrite; fix source, resubmit with new UUID/ICV/PIH. Needs verification against the standard/FAQ.
## Cryptography Engineering / Network Security
- CSPRNG for keys; Fortuna-style entropy pools; ensure initial seed before key generation on install.
- Private keys encrypted with keys derived from passphrase; never store master key with secrets; limit key lifetime/scope.
- Passwords: per-user random salt ≥128 bit + stretching (PBKDF2/HMAC-SHA-256 iterations). (Kit already says modern salted hash; keep Argon2id/PBKDF2 choice in ADR.)
- MAC = integrity/authenticity between sharers, no non-repudiation; signature = non-repudiation → audit chain sealing uses signatures for third-party verifiability, HMAC for internal.
- Don't invent primitives; never reuse nonce/IV; standard canonicalization/padding; wipe keys from memory.
## AIS
- Cycles: revenue, expenditure, production, HR/payroll, financing, GL & reporting.
- Input: check digits on IDs, sequence checks on prenumbered docs, range/reasonableness (credit limit), validity/completeness vs master.
- Processing: batch totals, hash totals, record counts; zero-balance/cross-footing (Dr=Cr); concurrent update control.
- Output: control account vs subledger reconciliation; restricted distribution.
- SoD four functions: authorization, custody, recording, reconciliation. Revenue: order entry ≠ shipping ≠ billing ≠ cashier. Expenditure: purchasing ≠ receiving ≠ AP ≠ cheque signer.
- Audit trail bidirectional: source → journal → subledger → GL → statements and back; posting reference, timestamp, user, status on every entry.


# NotebookLM Q3 — Clean Architecture, DDD, Microservices Patterns, Building Microservices, Building Evolutionary Architectures, EIP, DDIA
## Context map (DDD)
- Patterns: shared kernel, customer/supplier, ACL, published language, open host service, conformist, separate ways.
- Suggested for ESTR: Shared kernel = value objects only (Money, TaxCode, DateRange, OrgUnitId) — never tables/entities. GL = Open Host + Published Language (posting event / JournalEntry contract) consumed by Procurement, Payroll, Billing, Treasury. Customer/Supplier: Contracting→ProjectControl (WBS/cost codes, EVM), SiteOperations→Equipment (availability). ACL: ZATCA/UBL, Onyx migration, banks, devices, legacy.
## Aggregates
- Small; invariants inside one transaction; reference other aggregates by id; one aggregate per transaction; cross-aggregate eventual consistency via domain events.
## Clean Architecture components
- Dependency rule inward. REP, CCP, CRP; ADP (no cycles), SDP (depend toward stability), SAP (stable ⇒ abstract).
- Metrics (corrected — answer swapped Ca/Ce labels): Ca = afferent (incoming), Ce = efferent (outgoing); I = Ce/(Ca+Ce); A = Na/Nc; D = |A+I−1|. Suggested CI threshold D ≤ 0.2 (NotebookLM's suggestion, not a book number — treat as starting value).
## Sagas (Richardson)
- Choreography vs orchestration; compensating transactions in reverse; countermeasures: semantic lock, commutative updates, pessimistic view (risky steps first), reread value, version file, by value (route high-value via synchronous/strict path).
- ESTR: semantic lock states on PO/payment (APPROVAL_PENDING, RESERVED), commutative stock/ledger deltas for site sync, by-value = big payments go strict path (matches constitution 13).
## CQRS / Event sourcing
- CQRS read projections updated from outbox. Do NOT event-source: CRUD/master data, personal data needing deletion (Saudi PDPL analogue), unstable schemas. (ESTR stays state-based + append-only ledger/audit.)
## Fitness functions (Evolutionary Architectures)
- atomic+triggered: ArchUnit-style dependency tests, D metric; holistic+triggered: outbox-in-same-transaction test; atomic+continuous: API contract/latency probes; holistic+continuous: site replication lag, schema drift across branch servers.
## Extraction (Building Microservices / strangler fig)
- Extract only for different scaling profile, team autonomy blocked by release cadence, or isolation needs (e.g., e-invoice signing with HSM). Protocol: façade/route, new service own schema, incremental traffic, remove old module.


# NotebookLM Q4 — API Design Patterns, ASP.NET Core in Action, Effective C#, C# in Depth, Clean Code, Fundamentals of Database Systems, High Performance MySQL, Database System Concepts
## API (Geewax)
- Plural collection names, opaque ids; standard methods by HTTP semantics; custom methods `POST /v1/x/{id}:approve|:post|:cancel` (matches kit "named state actions").
- Long-running ops: 202 + operation resource to poll (e.g., month-end close, payroll run, Onyx import).
- Cursor pagination pageToken/nextPageToken (not offsets); filters as query params; PATCH with field mask.
- Idempotency key header; store response and replay (kit already: idempotency_key separate from business numbers).
- validateOnly flag (=SAP "Check Create").
- Revisions/concurrency: ETag/resourceVersion + If-Match.
- "Soft delete" — in ESTR only for non-posted master data; posted effects are reversed, never deleted.
- Batch endpoints `:batchCreate`; SemVer + expand/contract with v1/v2 side by side.
## ASP.NET Core
- Middleware order: exception handler → HSTS → HTTPS redirect → static files → routing → authentication → authorization → endpoints.
- Filters: authorization → resource → action → exception → result. Validate model at boundary → 400 (ProblemDetails).
- Policies with requirements/handlers; resource-based authorization via IAuthorizationService.AuthorizeAsync(user, resource, policy) — fits project/department/confidentiality checks.
- Options pattern (IOptions/Snapshot/Monitor) with validation; DI: DbContext scoped, never scoped inside singleton (captive dependency).
- BackgroundService for outbox dispatcher, watch rules, sync; /health liveness+readiness incl. DB; structured logging with templates, no interpolation.
## Clean Code
- Small single-purpose functions; intention-revealing searchable names; exceptions over error codes; isolate try/catch; don't return/pass null (empty collections, special case objects, NRT).
## Database
- Normalize to 3NF/BCNF; denormalize only for proven read hotspots (read projections instead).
- Index: leftmost prefix; equality columns before range columns (PostgreSQL); selectivity; covering indexes (INCLUDE in PG). Book heuristic "most selective first" comes from MySQL book — verify with EXPLAIN.
- Isolation: RC prevents dirty reads; RR/snapshot prevents non-repeatable reads & lost updates (PG) but allows write skew; Serializable/SSI prevents all.
- Deadlock: consistent lock order, short transactions, SELECT…FOR UPDATE.
- Optimistic (version) for low-contention UI edits; pessimistic for hot balances/stock/limits.
- Partition huge tables by range (fiscal period) to prune; EXPLAIN ANALYZE review in CI for top queries.


# NotebookLM Q5 — Business Process Management, Agile Estimating and Planning (Cohn), Enterprise Systems for Management, cloud ERP papers, ejise article (Shatat CSFs), Digital Transformation, ERP (LPU notes), ERP Global Opportunities
## BPM
- Lifecycle: identification → discovery (as-is) → analysis → redesign (to-be) → implementation → monitoring (KPIs) → loop.
- Process architecture levels 1 value chain → 2 process classes (tendering, procurement, site ops, contract admin, finance) → 3 sub-processes → 4 activities → 5 tasks.
- BPMN: descriptive / analytical / executable levels; sequence flow inside a pool, message flow across pools; models must be sound (no deadlock, no lack of synchronisation) → ESTR approval paths & workflows must be checked for soundness before activation.
- Analysis: value-added (VA / business-required NVA / waste), DOWNTIME wastes, issue register, 5-whys. CT = processing + waiting; effort = Σ task effort; Little's law WIP = λ × CT; utilisation U = demand/capacity, queue time grows non-linearly as U→100%.
- Redesign heuristics: remove waste steps (duplicate entry), parallelise, automate rules, minimise handoffs.
## Agile estimating (Cohn)
- Story points (relative size, don't decay) vs ideal days; velocity = accepted points/iteration; duration = backlog/velocity.
- Feature buffer: Must-haves ≤ ~70% of planned capacity. Schedule buffer (Cohn ch.17) = sqrt(Σ (w_i − a_i)^2) with a=50% estimate, w=90% estimate (answer's rendering garbled; formula as in Cohn). Feeding buffers at cross-team integration.
- Prioritise by value, cost, risk (risky+valuable first); Kano (must-be, linear, delighters). Split epics into stories within one order of magnitude; planning poker 1,2,3,5,8,13,20,40.
## ERP rollout
- CSFs: top-management support, clear goals, dedicated cross-functional team, training, user involvement/UAT, process reengineering + minimal code customisation, champion, vendor/consultant support, monitoring.
- Failures: too much at once (Hershey), forcing software onto flawed habits, training-to-go-live gap (knowledge decay), scope creep without PMO.
- Training just before go-live in practice environment.
- Data migration steps: identify data (masters + open balances), timing (low activity), templates with validation, freeze migration tools, setups/posting rules, archive policy for inactive history.
- Go-live: big bang / phased / parallel; stabilisation 30–90 days; post-implementation review on adoption, proficiency, savings.
## Cloud vs on-prem
- Cloud: opex, speed, elasticity, auto upgrades, limited customisation; risks: confidentiality, data sovereignty, connectivity dependence, weak SLAs. Recommendation for Shabeel: on-prem/private (matches kit decision).


# NotebookLM Q6 — Hacking: Art of Exploitation, Practical Malware Analysis, Network Security Essentials, OS Concepts, CS:APP, Kubernetes in Action, Docker Deep Dive, Distributed Systems
## Threats & countermeasures
- Native memory bugs (overflow, format string %n) → Rust agent avoids `unsafe` where possible; any C FFI to device SDKs: static format strings, stack-protector-strong, PIE/ASLR, NX. CI check that release binaries are PIE+NX.
- Privilege escalation → least privilege service accounts per process (device agent, branch server, DB).
- Credential theft / MITM / replay → mutual TLS (X.509) site↔HQ; replay protection with timestamp+nonce in each sync batch (kit: idempotency + seq already; add signed batch with nonce and expiry).
- DoS → cgroup resource limits per container.
## Network
- Site↔HQ over VPN tunnel (IPsec ESP tunnel mode / IKEv2; book cites HMAC-SHA1 — use modern AEAD suites, WireGuard acceptable) + TLS at application level (defence in depth).
- Firewall zones: DMZ for anything internet-facing; sites never reach DB directly; HQ DB only from app tier.
- Host & network IDS (anomaly + signature).
- Kerberos/AD optional for Windows desktop SSO; X.509 PKI for branch servers and devices (device certificates revocable from HQ).
## OS hardening
- Dedicated service accounts; file ACLs on config/keys/serial ports; per-process address spaces.
## Malware/persistence monitoring (Windows clients, branch hosts)
- Watch Run keys, AppInit_DLLs, Winlogon, new services under HKLM\SYSTEM\CurrentControlSet\Services, unexpected child processes of cmd/powershell, binaries in System32/Temp, unexplained listening ports / periodic outbound beacons. → ops health checks + EDR; not ERP code, but runbook.
## Containers
- Namespaces; CPU/memory limits; non-root user; drop capabilities; read-only root fs; secrets as tmpfs files not env vars (kit already); liveness/readiness probes; rolling update / blue-green for branch server upgrade.
## Clocks (Distributed Systems / DDIA)
- Physical clocks drift; NTP/Cristian t = t_server + T_round/2; never order offline-site events by wall-clock.
- Lamport: L:=L+1 on event; on receive L:=max(L,t)+1; total order tie-break by site id.
- Vector clocks: V[i]++ on event; merge component-wise max; a<b if all ≤ and one <; neither ⇒ concurrent ⇒ conflict path.
- ESTR: each record owned by one site (kit) → per-site seq is enough for ordering ops from that site; vector/version vector only for the few multi-writer records (master data edited at site and HQ) to detect concurrency → exception queue, never silent last-writer-wins.


# NotebookLM Q7 — Mathematics for ML, Construction Management, Construction Planning notes, Agile Estimating, AIS, DDIA (explainable decision algorithms)
## Tender estimating (Construction Management, Planning notes, Lean paper)
- Unit rate: unit cost = crew cost per time / production rate; direct cost = qty × unit cost; duration = qty / (production rate × crews).
- Cost index escalation: cost_now = cost_past × (index_now / index_past).
- Job-site efficiency factor (Dallavia): adjusted unit price = base unit price / efficiency% (factor from rated site conditions).
- Learning curve: T_n = T_1 × n^s, s = log(learning rate)/log 2 (e.g. 80% → s ≈ −0.322).
## Forecasting
- S-curve: cumulative BCWS from CPM dates × activity cost (+ indirects); compare BCWP/ACWP.
- Least squares: θ* = (XᵀX)⁻¹Xᵀy; 1-D slope = Σ(x−x̄)(y−ȳ)/Σ(x−x̄)², intercept = ȳ − slope·x̄.
- Moving average / exponential smoothing: NOT in the sources (NotebookLM said so). Use only as labelled standard method if adopted.
## Weighted scoring (Construction Management)
- Weights w_j = raw_j / Σ raw (Σw=1); score S_i = Σ w_j × r_ij (1–5 ratings); sensitivity: vary each weight over range and check rank changes → ESTR ScoreModel must show sensitivity / rank-stability.
## Anomaly detection (MML)
- z = (x−μ)/σ with sample variance /(N−1); flag |z|>2 or 3 → per equipment type & season baseline for fuel L/h, expense per category.
- PCA reconstruction error for multi-variable (fuel vs hours vs km): centre, covariance, top-M eigenvectors, error = ‖x − B Bᵀx‖² — phase-later; must be explainable (show which variable drove it).
## Equipment economics (Construction Management)
- Depreciation: SL (P−S)/N; DDB rate 2/N × book value; units-of-production (P−S)/total hours × hours.
- Ownership cost/h = depreciation/h + IIT/h, IIT/h = ((P+S)/2 × IIT rate) / annual hours; operating cost/h = fuel + lube/filters + repairs + tyres/undercarriage + operator. Total = own + op → internal hire rate & owned-vs-rent decision.
- Replacement: when marginal annual cost (rising O&M) exceeds equivalent annual cost of a new unit (EAW/PW).
## TVM
- NPV = Σ F_t (1+i)^−t; IRR: NPV(i*)=0 solved iteratively; IRR only meaningful for conventional cash flows (one sign change) — otherwise report NPV/MIRR.


# NotebookLM Q8 — critical review of ESTR decisions (whole notebook). NotebookLM did NOT see the kit, only an 8-line summary; several "missing" items already exist in the kit.
## Supported
- Modular monolith over microservices; schema per module (clean extraction later); decimal/numeric; AI drafts only (SoD/COSO); outbox + idempotency; dated approval rules + self-approval prevention; bitemporal + hash chain.
## Warned against
1. Long parallel run with Onyx → fatigue, duplicate work, divergence. Alternative: short pilot + automated reconciliation + phased cutover per module.
2. Per-site sequences → no causal order for shared entities; ZATCA: each invoice-issuing unit must be its own EGS (own CSID, ICV, PIH) or hash chain breaks.
3. GL commit only at HQ → site cost/EVM lag for days; need provisional local cost visibility.
4. Three UI stacks (WPF+Angular+Capacitor) → triple maintenance, divergent validation.
5. RLS as primary authorization → pooling pitfalls (SET LOCAL per transaction); policy belongs in application layer, RLS as defence in depth.
## Missing (per books)
- ZATCA engine details; WBS/cost codes + EVM; IPCs/retention/advance/variations; Last Planner (lookahead, constraint log, PPC); version vectors for multi-writer data; equipment ownership+operating hourly rates charged to WBS.
## Top 10 (NotebookLM ranking)
1 ZATCA Phase 2 engine, site = separate EGS or no invoicing at site; 2 WBS cost codes + real-time EVM; 3 version vectors for offline sync; 4 subcontract IPC engine; 5 single UI stack; 6 short pilot not long parallel run; 7 provisional site cost; 8 app-layer authorization with RLS secondary; 9 equipment rate engine; 10 Last Planner module.
# NotebookLM Q9 — evolvability for 10+ years (Building Evolutionary Architectures, Clean Architecture, DDD, Clean Code, Microservices Patterns, Building Microservices, DDIA, API Design Patterns, Agile Estimating, EIP, Effective C#)
- Extension points: OCP at component level (add implementation, don't edit workflow); domain rules as Policy/Strategy objects (tax, approval thresholds, overbooking-style limits); small interfaces; wrap volatile externals.
- DB evolution: expand/contract (add nullable/defaulted, run both versions, contract after every node incl. branch servers upgraded); tolerate missing/extra fields; backfills as background batches or derived views, not lock-heavy rewrites.
- API/messages: SemVer (additive = minor, breaking = major); tolerant reader; consumer-driven contracts run in provider CI; v1/v2 coexist; deprecation warnings + transition window.
- Tests: pyramid (many unit, fewer component/contract, few E2E/UI; avoid "snow cone"); characterization tests / Scientist-style side-by-side runs of new vs legacy; contract tests mid-tier.
- Toggles: release, experiment, ops, permission; expiry date per toggle; remove after full rollout.
- Decay control: fitness functions in pipeline (no cycles); last responsible moment; refactoring toward deeper insight; record tech-debt trade-offs in backlog.
- Docs: ubiquitous language glossary shared with domain experts; tests/specs/fitness functions as living documentation.
