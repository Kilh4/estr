# ADR-038: بروتوكول المزامنة بين الموقع والمركز: قُبل ما أمكن تعويضه، ورُفض ما لا يُسترد، وانتظر ما يعتمد على غيره

- **الحالة:** مقترح (يحتاج قبول المالك؛ نتيجة تجربة المرحلة 0 «المزامنة» P0-7)
- **التاريخ:** 2026-11-25، وحُدِّث 2026-11-27 بعد إصلاحات مراجعة P0-7 (تطبيق عملية واحدة لكل معاملة، إعادة محاولة محدودة، سجل الأثر، إعادة الرفض إلى الموقع، `holds_site_order`، وفحص السجل عند التسجيل)، ثم 2026-12-02 بعد الجولة الثانية (تحرير معتمدي المرفوض عند التسليم، شكل الأثر من كوده، معرّف العملية في استثناء خطوة الحفظ، واختبار حتمي لفرع إعادة الفحص)
- **صاحب القرار:** المالك (التوصية من قائد التقنية)
- **يمس:** الدستور 12 و13 و14، مهارة `estr-sync-integrity` §2 و§3 و§5، المعمارية المستهدفة §9 إلى §12، ADR-016، الصادر والوارد (outbox/inbox)، والمرحلة 7.
- **ترقيم:** الرقم 038 اختير لأن الأرقام 022 إلى 037 محجوزة في `MASTER-PLAN-2026-11-25.md` §C9 لمسودات أخرى. إن أراد القائد رقمًا آخر فالتغيير هو اسم هذا الملف وسطره الأول وتعليق الصنف `SyncSpikeProtocolTests`.

## السياق
مواقع المشاريع تعمل أيامًا بلا شبكة وتحتفظ بقاعدة محلية، والمركز هو الحكم (الدستور 12). عملية واحدة من موقع قد تمس سجلًّا يمسه موقع آخر، أو حدًّا ماليًا مشتركًا، أو تصل مرتين، أو قبل ما يجب أن يسبقها. المطلوب قبل بناء المرحلة 7: قياس السلوك على PostgreSQL فعلي لا افتراضه، وتسجيل القرار لكل فئة عمليات: **قبول، رفض، أم تعويض**.

لا يقرر هذا ADR نظام تشغيل خادم الفرع (`ADR-branch-server-os` ما زال مفتوحًا بانتظار المالك). البروتوكول هنا لا يعتمد على نظام التشغيل؛ أما أرقام السرعة المقاسة فتعتمد على عتاد القياس وليست أرقام خادم فرع (انظر «ما لم يُختبر»).

## التجربة

### البنية (قرار التصميم)
ثلاثة خوادم PostgreSQL حقيقية، كل واحد في حاوية `postgres:18` من Testcontainers: **المركز، الموقع A، الموقع B**. اختيرت ثلاث حاويات لا ثلاثة مخططات (schemas) في قاعدة واحدة للأسباب الآتية:
- المعاملة والقفل والتسلسل (sequence) في المخطط الواحد مشتركة؛ في الحاويات الثلاث لا يشترك الموقع مع المركز في شيء إلا الرسائل التي تنقلها الأداة، وهذا هو الواقع (خادم فرع بقاعدته).
- «الموقع المنقطع» يعني ببساطة أن أحدًا لا يشغّل نقل رسائله؛ لا شيء مصطنع في الاتصال.
- الثمن: تشغيل ثلاث حاويات، ومدة اختبارات `SyncSpike*` من 4 إلى 11 دقيقة على جهاز القياس المشترك تحت ضغط الذاكرة في 2026-11-27 (انظر «السرعة»؛ مدة تشغيلتي القائد لم تُنقل هنا). في وضع `ESTR_TEST_PG_EXTERNAL=1` (مشغّل ويندوز في GitHub لا يشغّل حاويات لينكس) تصير الأدوار الثلاثة ثلاث قواعد في خادم خارجي واحد، ويُعلن ذلك في سطر التشخيص ولا يحدث صامتًا. الأقفال لا تعبر القواعد في PostgreSQL، فالسلوك المنطقي واحد، لكن أرقام السرعة تخص الوضع الأول.

النقل بين الطرفين استدعاء دوال في العملية نفسها (لا HTTP): القياس هنا للمنطق ولقاعدة البيانات، لا للشبكة.

### غلاف العملية (من المهارة §2)
`operation_id` (UUID v7) وهو مفتاح منع التكرار، `site_id`، `seq` (عدّاد الموقع بلا فجوات، يُحدَّث في معاملة الكتابة نفسها)، `depends_on[]`، `dependency_check` (اسم من سجل لا SQL حر)، `merge_policy`، `schema_version`، `created_at` (ساعة الموقع، للعرض فقط). الصادر `outbox` يُكتب في معاملة التغيير المحلي نفسها مع المستند المحلي بحالة `tentative`. في المركز: `inbox` بمفتاح `operation_id` مع بصمة للمحتوى، وصف مؤشر `site_cursor` لكل موقع، وعدّاد `committed_seq` يحدد الترتيب النهائي.

### سجل `dependency_check` و`merge_policy` (المركز هو المرجع لا الموقع)
| نوع العملية | `dependency_check` | `merge_policy` | الفئة |
| --- | --- | --- | --- |
| `time.entry`، `transfer.dispatch` | `none` | accept | حقائق إضافة فقط |
| `stock.issue` | `stock_non_negative` (قفل صف الرصيد) | compensate | قابل للتعويض |
| `commitment.add` | `budget_available` (قفل صف البند) | reject | حد مالي صارم |
| `bank.payment` | `period_open` | reject | لا يُسترد |
| `transfer.receive` | `depends_committed` | park | يعتمد على عملية موقع آخر |
| `approval.apply` | `authority_valid` | park | تفويض موقّع له تاريخ انتهاء |
| `doc.edit` | `owner_is_site` | reject | مالك واحد للسجل |

نتيجة الفحص ثلاث حالات: ناجح، أو **انتظار** (شيء لازم لم يصل)، أو **فشل** (عابر مثل تفويض منتهٍ، أو دائم مثل تجاوز حد). الدلالة: `accept` يطبّق دائمًا؛ `reject` يرفض عند أي فشل؛ `park` يؤجل الفشل العابر ويرفض الدائم؛ `compensate` يطبّق ويضيف قيد تصحيح واستثناءً. العملية غير المسجلة، أو التي تخالف سجل المركز في الفحص أو السياسة، تُرفض بسبب (`kind_not_registered`، `policy_mismatch`)؛ فلا يستطيع موقع أن يخفف قيدًا بإرسال `accept`.

### مسار التطبيق في المركز (معاملة واحدة، READ COMMITTED)
1. قفل صف مؤشر الموقع `FOR UPDATE` أولًا (يسلسل عمليات الموقع الواحد، ويجعل التكرار المتزامن آمنًا).
2. فحص `inbox`: المفتاح موجود بالبصمة نفسها = إعادة الحكم المخزَّن؛ ببصمة مختلفة = `idempotency_key_reused` بلا أثر.
3. `seq` أكبر من المتوقع: يُخزَّن بحالة `parked/gap` ويُنتظر السابق. يساوي المتوقع: يُحكم عليه، ثم تُفرَّغ العمليات التالية المنتظرة بالتسلسل، **كل واحدة في معاملة مستقلة** (لا معاملة واحدة لعدة عمليات؛ انظر L5c). `seq` أصغر من المتوقع لعملية جديدة (موقع استُعيد من نسخة احتياطية) = رفض `seq_reused`.
4. الفحص ثم الأثر ثم `committed_seq` (آخر قفل في المعاملة) ثم رسالة الحكم للموقع في جدول `outbound_result` ضمن المعاملة نفسها. **كل رفض** يُرسل للموقع أيضًا، حتى الرفض الذي لا يُخزَّن في `inbox` (مثل `operation_id_conflict` و`idempotency_key_reused`)، ويُحفظ في سجل الرفض.
5. كل حكم نهائي (`committed` أو `rejected` أو `compensated`) يُعيد فحص العمليات المنتظرة عليه (`parked/wait`)، فالمعتمد على عملية مرفوضة يُرفض فورًا `dependency_rejected` ولا ينتظر المهلة.
6. الأثر يُسجَّل في `effect_ledger` بمفتاح `operation_id`؛ إعادة الحكم أو إعادة الفحص لعملية طُبّق أثرها لا تطبّقه ثانية.
7. الانتظار يحجز ما بعده من عمليات الموقع (`parked/gap`) فقط لأنواع `holds_site_order` (مثل `approval.apply`)؛ نوع لا يحجز (`transfer.receive`) ينتظر وحده ويمضي ما بعده.
8. خطأ `40P01` أو `40001` يُعاد بعدد محدود (5 محاولات)، ثم يُرفع استثناء بمالك (`sync_operator`) يحمل `operation_id` حتى إن فشلت خطوة الحفظ قبل دخول العملية `inbox`، وتبقى العملية منتظرة أو غير محفوظة بلا فقد (الموقع يعيد إرسالها).
9. `operation_id` رُفض عند التسليم (`seq_reused` أو `idempotency_key_reused` أو `operation_id_conflict`) نهائي: لا يدخل `inbox` بعدها ولو بمحتوى آخر، و`depends_committed` يقرأ `rejection_log` إن لم يجده في `inbox`، ويُعاد فحص المنتظرين عليه في الاستدعاء نفسه، فيُرفضون `dependency_rejected` فورًا لا عند المهلة.
10. انتظار جديد `dependency_missing` يُعاد فحصه مرة واحدة في معاملة جديدة بعد إيداعه. هذا يغلق الإيقاظ الضائع: تبعية أُودعت بين قراءة المعتمد لها وإيداعه لم يرها استعلام الإيقاظ لأن المعتمد كان ما زال `gap` في الحالة المودعة (S19).
11. الأثر يكتب عبر كاتب يصنّف كل جملة SQL بحسب ما تفعله (إضافة صف، أو إضافة/طرح على عمود واحد بمعاملات فقط، أو تعديل سجل مملوك، أو تعيين مطلق) ويرفض أي شكل لم يعلنه الأثر قبل تنفيذه. السجل يقرأ الأشكال من الأثر نفسه.

ترتيب الأقفال ثابت: صف مؤشر الموقع، ثم صف العملية في `inbox` (`FOR UPDATE`، أو إدراجه في خطوة الحفظ)، ثم صف نطاقي واحد على الأكثر (بند موازنة أو رصيد مخزون أو فترة أو تفويض أو سجل مملوك)، ثم صف عدّاد `committed_seq` آخرًا (ADR-016 البند 4). وتنتظر خطوة الحفظ على المفتاح الفريد في `inbox` إن أدرج موقع آخر المعرّف نفسه في اللحظة نفسها (S11).

## النتائج المقيسة
PostgreSQL **18.7 (Debian 18.7-1.pgdg13+5)** في ثلاث حاويات `postgres:18`، Docker Desktop على ويندوز 11، التاريخ **2026-11-27** (بعد إصلاحات P0-7). الأمر:
`dotnet test --project tests/Estr.IntegrationTests --filter-class "*SyncSpike*" --output Detailed`، **ثلاث تشغيلات متتالية، كل واحدة 33 اختبارًا، 0 فاشل** (المدة 8:51 و10:47 و4:23). كل سطر أدناه نص من سجل التشغيلة الأولى. أسطر السلوك **متطابقة حرفيًا في التشغيلات الثلاث** بعد حذف أرقام الزمن، والاستثناء الوحيد بصمة O1 (`659a041b44f2` و`f33a53f9b90a` و`22d850ea6d8d`)، لأن `operation_id` يُولَّد جديدًا في كل تشغيلة، وهي في كل تشغيلة متساوية بين صادر الموقع ووارد المركز. (نتائج 2026-11-25، قبل الإصلاحات، كانت 17 اختبارًا؛ حلت محلها هذه.) بعد الجولة الثانية شُغّل الصنف مرة واحدة في **2026-12-02**: 47 اختبارًا، 46 ناجحًا وفاشل واحد هو `Every_effect_writes_exactly_the_shapes_it_declares`، والسبب في بديل الاختبار نفسه لا في الكود المختبَر (`cond ? 1L : 5m` يحوّل 1L إلى decimal فيفشل تحويل معرّف الاستثناء إلى long). أُصلح البديل وبُني بلا أخطاء، ولم يُعد التشغيل لضيق الذاكرة (0.39 GB حرة)؛ يعيده القائد. أسطر S17 وS18 وS19 أدناه من تشغيل 2026-12-02، وبقية الأسطر من 2026-11-27، وسطر O1 السلوكي متطابق في التشغيلين.

### السلوك
| السيناريو | ما حدث (من السجل) | الحكم |
| --- | --- | --- |
| S1 قابل للتعويض | `site A committed local 2.0000, site B compensated link=exception/1; centre balance 0.0000, sum of moves 0.0000, correction entries 7.0000, exception items 2; site B local stock after compensation verdict -1.0000 (centre 0 less its own 1 still in flight), after that one was compensated too 0.0000, local corrections 2` | تعويض، والموقع يصحح رصيده المحلي |
| S2 لا يُسترد | `closed period: rejected reason='الفترة المالية مقفلة ولا يُسجَّل فيها هذا الدفع. ارفع الطلب إلى المحاسب…'; open period: committed; payment rows 1 (in closed period 0)` | رفض بسبب |
| S3 انتظار تبعية | `B receipt first parked/dependency_missing; after A dispatch: committed, committed_seq dispatch=1 < receipt=2` | انتظار ثم تحرير |
| S3b انتهاء الانتظار | `before ttl 0 exceptions, after ttl 1 (owner data_steward), repeated run 0, operation still parked` | استثناء بمالك، لا فقد |
| S4 تكرار | `3 deliveries -> duplicate flags [False,True,True], +8 concurrent replays all duplicates=True, tampered body rejected/idempotency_key_reused scope delivery (sent again: duplicate=True), commitment rows 1, committed 10.0000, inbox rows 1, stored refusals 1, verdict messages 2 (1 committed + 1 refusal)` | أثر واحد، والرفض يعود للموقع |
| S5 خارج الترتيب | `delivery order [4,2,3,6,1,5], parked while a predecessor was missing 4, seq 1 released 4 (one transaction each), committed_seq by seq [1,2,3,4,5,6], max resequencer queue 4` | إعادة ترتيب بـseq، معاملة لكل عملية |
| S6 انحراف الساعة ±6 ساعات | `centre commit order = arrival then seq … despite created_at A1=14:00 A2=13:00 B1=02:00; order matches=True` | الساعة للعرض فقط |
| S7 التفويض | `valid: committed; expired offline: parked/authority_expired, the next one held behind it parked/gap; after renewal: committed/, rejected/above_authority_limit` | قبول ثم انتظار يحجز ما بعده ثم رفض |
| S8 مالك واحد | `B (arrived first, later wall clock) rejected; A (owner) committed; record body='edited by A' version 2` | رفض انتهاك الملكية |
| S9 `schema_version` | `centre N=3: v3 committed, v2 committed, v1 committed, v0 rejected/schema_unsupported, v4 parked/awaiting_upgrade, next v3 held behind it parked/gap; after centre upgrade to 4: committed, committed, committed_seq v4=4 < next=5` | N وN-1 وN-2، والأحدث ينتظر ويحجز |
| S10 نتيجة غير مؤكدة | `query-before-resend: reached op known=committed, lost op known=no (resent); committed 55.0000; 2 verdicts re-delivered directly to the site twice each (once altered): applied [False,False,False,False], documents unchanged=True` | استعلام قبل الإعادة، والحكم المكرر لا يغير شيئًا |
| L1 المال | `delta merge committed 350.0000 (100 + 250); last-writer-wins baseline would hold 250, silently losing 100.0000; policy downgrade -> rejected/policy_mismatch; absolute overwrite kind -> rejected/kind_not_registered` | لا «آخر كاتب» |
| L2 حد موازنة | `2 backends were blocked on the budget row at the same time; outcomes [committed,rejected], reason budget_exceeded, committed 60.0000, commitment rows sum 60.0000 against limit 100` | واحد يُقبل |
| L3 رصيد مخزون | `2 backends blocked on the stock row; outcomes [committed,compensated], balance 0.0000, sum of moves 0.0000` | واحد يُعوَّض، الدفتر لا ينزل تحت صفر |
| L4 شاهد | `unlocked check-then-insert: both saw 100.0000/100.0000, committed total 120.0000 against limit 100` | تجاوز (سبب القفل) |
| O1 ثلاثة أيام، مختلطة | `5014 ops over 72 h (5000 accept-class + 14 mixed) delivered as 5614 messages (600 replays after lost acks, shuffled inside batches of 500); after delivery on day 3: committed=4007 compensated=1 rejected=4 parked/wait=2 parked/gap=1000 (waits: dependency_missing,authority_expired); after the dispatch arrived and the authority was renewed: committed=5009 compensated=1 rejected=4 parked/wait=0 parked/gap=0; site outbox 5014/659a041b44f2 = centre inbox 5014/659a041b44f2; effects time=1667 commitment=1670 transfer=1666 receipt=2 payment periods [2026-11] ledger=5010; money site 4197.5000 = centre 4197.5000; steel centre 0.0000 = sum of moves 0.0000 = site after reconciliation 0.0000; committed_seq out of site order 0 (the non-holding receipt excluded); verdicts waiting 9969, applied at the site 9969, on a second pull 0, site/centre state mismatches 0; apply 24 msg/s, p50 16.8 ms, p95 69.7 ms, max resequencer queue 1000; held tail drained 1001 verdicts in 19073.6 ms, longest single-operation transaction 447.9 ms; centre tables: effect_ledger 5162 rows 536 kB, inbox 5166 rows 2544 kB, outbound_result 10121 rows 4880 kB, rejection_log 0 rows 24 kB` | لا فقد ولا تكرار، والمال والمخزون متطابقان |
| S11 `operation_id` من موقعين | `sequential: rejected/operation_id_conflict stored=False; racing (1 backend waited on the unique key): rejected/operation_id_conflict stored=False; A's operation still committed; refusals stored for B 2` | رفض بسبب لا خطأ مفتاح، حتى عند السباق |
| S12 الرفض يصل للموقع | `restored site re-used seq 2: rejected/seq_reused link next_seq/4, outbox refused, document rejected, counter moved to 3, next op seq 4 committed; altered body under a used key: idempotency_key_reused, committed document stays committed, centre committed 10.0000; site refusal log [idempotency_key_reused,seq_reused]; resent after refusal 0` | استعادة من نسخة احتياطية تُرفض `seq_reused`، ولا إعادة إرسال |
| S13 `holds_site_order` | `approval.apply (holds): parked/authority_expired, then parked/gap, parked/gap, A time rows while held 0; after renewal released [committed,committed,committed] in seq order=True; transfer.receive (does not hold): parked/dependency_missing, B's next committed` | الحجز لأنواع معلنة فقط |
| S14 تحرير عند كل حكم | `(a) dependency schema_unsupported -> waiting receipt released at once rejected/dependency_rejected, later receipt rejected/dependency_rejected, B document rejected; (b) receipt on 2 deps parked, 2 dependency commits blocked together, after both: committed; (c) receipt judged while its dependency was in flight (in flight=True, 1 waiter): parked/dependency_missing, after the dependency committed: committed` | لا ينتظر معتمد على مرفوض، ويُحرَّر المعتمد على تبعيتين أُودعتا معًا. الحالة (c) لا تمر بفرع إعادة الفحص (الإيقاظ يصل من إيداع التبعية)؛ فرع الإيقاظ الضائع في S19 |
| S15 إعادة فحص متزامنة | `8 re-evaluations blocked on the cursors then released together: committed verdicts 2, record version 2, doc_edit rows 1, approval rows 1, verdict messages 2, skipped re-applies 0; after a forced re-judge of the committed edit: version 2, skipped re-applies 1` | أثر واحد، و`effect_ledger` يمنع التطبيق الثاني |
| S16 سجل غير موجود | `commitment on an unknown budget line: rejected 'السجل غير موجود في المركز. تأكد من مزامنة بيانات الأساس ثم أعد الإرسال.'; edit of an unknown record: rejected; commitment rows 0` | رفض `record_not_found` |
| S17 إعادة محاولة محدودة (`40P01` **مُحقن** فقط) | `always 40P01 in the judging step: 5 attempts then SyncRetryExhaustedException, exception item owner sync_operator, operation kept parked/; resent with 2 failures then success: committed, total retries 7, time rows 1; always 40P01 in the store step: exception item operation_id matches=True, items with NULL operation_id 0, stored False` | 5 محاولات ثم استثناء بمالك يحمل `operation_id` في خطوتي الحكم والحفظ، لا فقد. الخطأ يحقنه الاختبار، لا جمود تولده PostgreSQL |
| S18 تبعية رُفضت عند التسليم | `receipt first parked/dependency_missing; dependency refused at delivery rejected/seq_reused (stored=False); waiting receipt released in the same call rejected/dependency_rejected; receipt arriving after the refusal rejected/dependency_rejected; dependency resent with another body idempotency_key_reused, its inbox rows 0; exception items 0, parked left for the ttl 0, receipts 0` | المعتمد يُرفض `dependency_rejected` في الاستدعاء نفسه، لا عند المهلة؛ والمعرّف المرفوض لا يدخل `inbox` بعدها |
| S19 الإيقاظ الضائع (ترتيب مصنوع) | `dependency committed inside the dependent's open transaction: wake-up reached the receipt with re-check False, without False; re-check on: receipt committed/, re-check releases 1, receipts 1; re-check off (control): receipt parked/dependency_missing, receipts 0, after ReevaluateParked committed` | إعادة الفحص تحرر ما لم يصله الإيقاظ؛ وبدونها يبقى منتظرًا حتى `ReevaluateParked` |
| L5 تفريغان بترتيب معاكس | `5 rounds, appliers blocked together per round [2,2,2,2,2]; committed 30 of 30, effects 30, 40P01/40001 retries 0, retry exceptions 0, longest single-operation transaction 152.4 ms` | لا جمود ولا فقد |
| L5c شاهد | `two transactions, R1 then R2 against R2 then R1 (the old multi-operation drain): SQLSTATE [40P01,ok]` | جمود (سبب معاملة لكل عملية) |
| R السجل والأثر | `An_unsafe_kind_cannot_be_registered`: خمس حالات مرفوضة عند البناء (مبلغ بسياسة `accept`؛ `commitment.set_total` بتعيين مطلق؛ `payment.owned` مبلغ بتعديل سجل مملوك؛ `counter.set` تعيين مطلق لغير مبلغ؛ `accept` مع `dependency_check`)، و`A_kind_without_an_effect_implementation_cannot_be_registered`؛ `The_writer_derives_the_shape_from_the_sql` (تسع جمل، منها `committed = committed - committed + @a` وupsert بـ`DO UPDATE` وDELETE كلها تعيين مطلق)؛ `A_write_of_a_shape_the_effect_did_not_declare_is_refused_before_it_runs`؛ `Every_effect_writes_exactly_the_shapes_it_declares` (كل أثر مسجل، بتعويض وبدونه)؛ `The_registered_kinds_break_no_rule_and_money_kinds_only_append_facts_or_add_deltas`؛ البصمة على حقول مسبوقة بطولها | الشكل من كود الأثر لا من وسم، والسجل يرفض النوع غير الآمن قبل أن يعمل |

اختبارا L2 وL3 يمسكان قفل الصف بمعاملة خارجية، ويشغلان تطبيقين متزامنين، وينتظران حتى يُظهر `pg_stat_activity` أن الاثنين ينتظران القفل فعلًا (شرط لا مهلة)، ثم يحرران القفل. لا يعتمد الحكم على من يفوز، بل على ما يصح في كل ترتيب.

### السرعة (ثلاث تشغيلات على هذا الجهاز، تُقرأ كتقدير أول لا كوعد)
شُغّلت التشغيلات الثلاث في 2026-11-27 على جهاز مشترك كانت تعمل عليه حاويات وعوامل أخرى، وكانت الذاكرة الحرة أحيانًا أقل من 1 GB من 15.8 GB (توقف Docker Desktop مرة من ضغط الذاكرة في الجلسة نفسها، بعد التشغيلات الثلاث). فالأرقام تحت حمل خارجي غير مضبوط.

| القياس | تشغيل 1 | تشغيل 2 | تشغيل 3 |
| --- | --- | --- | --- |
| O1 تطبيق متتابع، 5614 رسالة (5014 عملية + 600 تكرار): msg/s، p50، p95 (ms) | 24، 16.8، 69.7 | 17، 21.2، 149.7 | 52، 8.7، 25.3 |
| O1 أكبر طابور في الـresequencer | 1000 | 1000 | 1000 |
| O1 تفريغ الذيل المحجوز (1001 حكم) بعد تجديد التفويض: ms | 19073.6 | 67522.2 | 16444.9 |
| O1 أطول معاملة لعملية واحدة: ms | 447.9 | 750.9 | 150.8 |
| O2 30 موقعًا، 600 عملية، عدّاد، بند مشترك: ops/s، p95، max (ms) | 66، 1500.6، 3145.8 | 34، 2998.3، 5954.0 | 84، 1182.5، 1710.7 |
| O2 عدّاد، 30 بندًا منفصلًا | 138، 608.3، 1190.2 | 70، 1170.6، 2094.7 | 83، 922.1، 2066.4 |
| O2 sequence، بند مشترك | 82، 1137.4، 2570.1 | 44، 2174.7، 4768.3 | 93، 959.6، 1588.5 |
| O2 sequence، 30 بندًا منفصلًا | 112، 391.2، 490.2 | 98، 471.5، 776.4 | 137، 305.7، 415.0 |
| O2 حد ضيق 1000، 600 طلب بـ10: ops/s، p50، p95 (ms) | 75، 246.5، 1357.3 | 47، 518.5، 1600.0 | 109، 210.9، 547.7 |
| L5 أطول معاملة لعملية واحدة: ms | 152.4 | 188.2 | 54.1 |
| إعادات 40P01/40001 في O2 وL5 | 0 | 0 | 0 |

تشغيلتان لاحقتان للقائد على الجهاز نفسه والحمل الخارجي أقل (الأرقام كما نقلها القائد في مراجعته؛ سجلهما الكامل ليس في هذا الملف):

| القياس | القائد 1 | القائد 2 |
| --- | --- | --- |
| O1 تطبيق متتابع: msg/s، p95 (ms) | 115، 7.1 | 121، 6.3 |
| O1 تفريغ الذيل المحجوز (1001 حكم) | نحو 4.8 ثانية | نحو 4.9 ثانية |
| O2 30 بندًا منفصلًا: sequence مقابل عدّاد (ops/s) | 381 مقابل 192 | |

تشغيل 2026-12-02 الواحد (بعد الجولة الثانية، 2.3 GB حرة عند البدء، 4:22 دقيقة): O1 `47 msg/s, p50 10.8 ms, p95 29.0 ms`، الذيل المحجوز 13513.6 ms، أطول معاملة 146.1 ms؛ O2 مع 30 بندًا: sequence 170 مقابل عدّاد 111 ops/s؛ حد ضيق 130 ops/s؛ إعادات 0.

حجم جداول المركز بعد O1 (متطابق في الثلاث، وفي تشغيل 2026-12-02): `effect_ledger 5162 rows 536 kB, inbox 5166 rows 2544 kB, outbound_result 10121 rows 4880 kB, rejection_log 0 rows 24 kB` (في التشغيلين 2 و3 كان `inbox` نحو 2536 و2648 kB).

القراءة:
- التباين بين التشغيلات يبلغ ثلاثة أضعاف في الرقم نفسه (O1 بين 17 و52 msg/s، وتفريغ الذيل بين 16 و68 ثانية)، والتشغيل 2 أبطأ في كل قياس، وهو ما يوافق الحمل الخارجي على الجهاز. لا تُقرأ الفروق الصغيرة.
- بطء تشغيلات 2026-11-27 (17 إلى 52 msg/s) سببه الحمل على الجهاز لا تطبيق عملية واحدة لكل معاملة: تشغيلتا القائد بالكود نفسه أعطتا 115 و121 msg/s (p95 7.1 و6.3 ms)، أسرع من 86 في قياس 2026-11-25، وتفريغ الذيل نحو 5 ثوانٍ لا 16 إلى 68. فلا يظهر في القياس ثمن مقيس لمعاملة لكل عملية، ولم يُفصل أثر كل جزء (الإيداع، سجل الأثر، رسالة الرفض).
- الـsequence أسرع من صف العدّاد حين لا تنافس على البند في التشغيلات الأقل حملًا: 381 مقابل 192 عند القائد، و482 مقابل 133 في 2026-11-25، أي نحو الضعف أو أكثر؛ صف العدّاد يسلسل المطبِّقين حتى الإيداع. تحت حمل 2026-11-27 اختفى الفرق (112 و98 و137 مقابل 138 و70 و83)، فهو لا يظهر حين يكون الاختناق خارج القاعدة. قفل البند المشترك يرفع p95 وmax في الحالتين.
- العمليات المرفوضة لا تأخذ `committed_seq` (الحد الضيق: 100 مقبولة و500 مرفوضة في كل تشغيل)، ولم تحدث إعادة محاولة واحدة.
- الأرقام كلها بعشرات أو مئات العمليات في الثانية على هذا الجهاز. خمس تشغيلات (ثلاث تحت ضغط وتشغيلتا القائد) لا تكفي لفاصل ثقة.

## الخيارات
| الخيار | المزايا | العيوب |
| --- | --- | --- |
| **أ. سجل مركزي للفحص والسياسة، حكم في المركز، تعويض لما يُعوَّض (المختبَر)** | سلوك حتمي لكل فئة؛ الموقع لا يخفف القيد؛ كل رفض بسبب مكتوب | سجل أنواع العمليات يجب صيانته؛ المركز نقطة تسلسل |
| ب. دمج بآخر كاتب بحسب `created_at` | لا يحتاج حكمًا مركزيًا | يفقد المال بصمت (L1: ضاع 100) وساعات المواقع لا يُوثق بها (S6). مرفوض بنص الدستور 13 |
| ج. متجهات إصدار (version vectors) وتعدد كتّاب لكل سجل | يسمح بتعديل السجل نفسه من موقعين | تعقيد كبير بلا حاجة مثبتة. v1 بلا سجل متعدد الكتّاب؛ المالك الواحد يرفض غيره (S8) |
| د. `SERIALIZABLE` في المركز بدل قفل الصف | لا صف التزام مجمَّع | فشل 40001 عند الإيداع وإعادة محاولات؛ ADR-016 اختار القفل ولم تُقس هنا كبديل |
| هـ. `committed_seq` من sequence | أسرع بلا تنافس على بند: 381 مقابل 192 (القائد) و482 مقابل 133 (2026-11-25)؛ يختفي الفرق تحت حمل خارجي (2026-11-27) | فجوات، ويصبح رقم أكبر مرئيًا قبل أصغر، فالمستهلك الذي يقرأ «ما بعد العلامة» قد يتخطى عملية |

## القرار (مقترح)
اعتماد الخيار أ، بحكم لكل فئة:

| فئة العملية | القرار | الأساس المقيس |
| --- | --- | --- |
| حقائق إضافة فقط (ساعات، إرسال مخزون) | **قبول** بلا فحص، تُدمج بلا تعارض | S5 وO1 |
| صرف مخزون من موقع منقطع | **تعويض**: يُسجَّل الصرف حقيقةً، ويُضاف قيد تصحيح، ويُرفع استثناء لأمين المخزن، وتظهر `compensated(link)` | S1 وL3 |
| التزام ضد حد موازنة | **رفض بسبب** تحت قفل صف البند وREAD COMMITTED (ADR-016)؛ يُضاف قيد CHECK في قاعدة المركز طبقةً ثانية | L2 وL4 |
| دفع بنكي أو ترحيل في فترة مقفلة أو أي أثر لا يُسترد | **رفض بسبب** عربي يقول ما العمل؛ لا تصير الوثيقة نهائية محليًا أبدًا (`tentative` إلى أن يحكم المركز) | S2 |
| عملية تعتمد على عملية موقع آخر | **انتظار** (`parked`) بمهلة؛ عند انتهائها استثناء بمالك (data_steward) والعملية تبقى منتظرة، ويُحررها وصول السابقة دون فقد | S3 وS3b |
| اعتماد داخل تفويض موقّع | **قبول** داخل الحد والمدة؛ **انتظار** إن انتهى التفويض (عابر)؛ **رفض** فوق الحد (دائم) | S7 |
| تعديل مستند من غير مالكه | **رفض** (`ownership_violation`)؛ لا سجل متعدد الكتّاب في v1 ولا version vectors | S8 |
| أي كتابة مطلقة لمبلغ (`set_total`) | **غير مسجلة = مرفوضة**؛ المال يُدمج بإضافات (deltas) فقط | L1 |

قرارات البروتوكول المصاحبة:
1. المركز هو مرجع `dependency_check` و`merge_policy` لكل نوع؛ اختلاف الغلاف عن السجل = رفض `policy_mismatch`.
2. مفتاح منع التكرار هو `operation_id` مع بصمة المحتوى؛ إعادة الإرسال بمحتوى مختلف مرفوضة بلا أثر.
3. العملية المرفوضة **تستهلك** رقم `seq` وتحرك المؤشر؛ وإلا تعطل تسلسل الموقع كله خلف رفضها.
4. المركز يرسل حكمه (`outbound_result`) في معاملة الحكم نفسها، والموقع يطبقه بمفتاح `message_id` فلا يتغير شيء عند تكراره.
5. الموقع الذي قُطع اتصاله بعد الإرسال يسأل المركز عن `operation_id` قبل إعادة الإرسال.
6. `committed_seq` يبقى في v1 من صف عدّاد (بلا فجوات ويطابق ترتيب الإيداع) لأن الحمل المتوقع أقل بكثير من الحد المقيس (انظر العواقب)؛ الانتقال إلى sequence قرار لاحق عند الحاجة، ويستلزم تغيير عقد المستهلكين من «ما بعد العلامة» إلى مراجعة بالفجوات.
7. تفعيل الانتظار بعد تجديد تفويض يحتاج حدثًا صريحًا يعيد فحص المنتظرين (`ReevaluateParked`)؛ لا يحدث تلقائيًا إلا بحكم نهائي على عملية سابقة.
8. **عملية واحدة لكل معاملة** في المركز، حتى عند تفريغ ما انتظر خلف فجوة: معاملة تقفل بندين لعمليتين متتاليتين تجمد مع تفريغ موقع آخر بالترتيب المعاكس (L5c: `40P01`)، ومعاملة لكل عملية لا تجمد (L5).
9. خطأ `40P01` أو `40001` يُعاد بحد أقصى 5 محاولات للعملية، ثم استثناء بمالك `sync_operator` والعملية تبقى منتظرة (S17).
10. كل أثر يُسجَّل في `effect_ledger` بمفتاح `operation_id`، فإعادة الفحص المتزامنة أو إعادة الحكم لا تطبق الأثر مرتين (S15).
11. كل رفض يعود للموقع ويُحفظ، ومنه ما لا يدخل `inbox`: `operation_id_conflict` (المفتاح نفسه من موقعين، S11)، و`idempotency_key_reused` (S4)، و`seq_reused` لموقع استُعيد من نسخة احتياطية (S12). الموقع لا يعيد إرسال المرفوض.
12. الانتظار يحجز ما بعده من عمليات الموقع فقط لنوع معلن في السجل بـ`holds_site_order` (S13)؛ كل حكم نهائي يحرر المعتمدين عليه، فالمعتمد على مرفوض يُرفض `dependency_rejected` فورًا (S14). العملية على سجل غير موجود في المركز تُرفض `record_not_found` (S16).
13. السجل نفسه يرفض عند التسجيل النوع غير الآمن: أثر فيه تعيين مطلق لأي نوع، أو نوع مبلغ أثره غير «إضافة صف» و«إضافة/طرح»، أو نوع مبلغ بسياسة `accept`، أو `accept` مع فحص، أو نوع بلا أثر منفذ. الشكل يُقرأ من الأثر، والكاتب يرفض كل جملة لا يطابق شكلها المعلن، واختبار يشغّل كل أثر ويتحقق أن ما يكتبه يساوي ما يعلنه (R). `bank.payment` و`approval.apply` إضافة صف فقط، و`commitment.add` و`stock.issue` إضافة صف وإضافة/طرح.

## العواقب
- تُبنى المرحلة 7 على هذا السجل: جدول `inbox` ومؤشر الموقع وطابور الحكم وسجل أنواع العمليات يصبح كودًا إنتاجيًا بعقود في `contracts/events/`؛ أما الأصناف `SyncSpike*` فهي أداة قياس في مشروع الاختبارات ولا تُنقل كما هي.
- كل نوع عملية جديد يضيف صفًّا في السجل وحالة ذهبية واختبار تزامن (الدستور 11)، ولا يُسمح بنوع «كتابة مبلغ مطلقة».
- مفاتيح `inbox` تُحفظ مدة أطول من مهلة الانقطاع في الترخيص (لم يُختبر التنظيف، انظر أدناه).
- تقدير حسابي (افتراض لا قياس): لو أرسل كل موقع من الثلاثين ألفي عملية يوميًا فالمجموع نحو 60 ألف عملية، أي قرابة 0.7 عملية في الثانية بالمتوسط. وانقطاع ثلاثة أيام لموقع واحد (5014 عملية، 5614 رسالة) استوعبه المركز على جهاز القياس بمعدل 115 و121 رسالة في الثانية في تشغيلتي القائد، أي 46 إلى 49 ثانية، ثم تفريغ الذيل المحجوز (1001 حكم) في نحو 5 ثوانٍ؛ وتحت ضغط الذاكرة (2026-11-27) بمعدل 17 إلى 52، أي دقيقتين إلى خمس ونصف، والذيل في 16 إلى 68 ثانية. عدد العمليات اليومية الفعلي للموقع غير معروف بعد.
- الأعباء المقبولة: المركز نقطة تسلسل عبر العدّاد والمؤشر؛ والمطلوب في المرحلة 7 اختبار الحمل على العتاد المستهدف.
- حراسة القرار: اختبارات `SyncSpike*` تصبح اختبارات انحدار. تحتاج وظيفة CI على لينكس إلى Docker لثلاث حاويات `postgres:18` وزمن إضافي قيس من 4 إلى 11 دقيقة لاختبارات `SyncSpike*` على جهاز القياس تحت ضغط الذاكرة (2026-11-27، و4:22 لـ47 اختبارًا في 2026-12-02)، وهو حد أعلى لا تقدير لـCI؛ ووظيفة ويندوز تعمل بوضع الخادم الخارجي (ثلاث قواعد). وقواعد السجل (لا `accept` ولا تعيين لنوع مبلغ، والشكل من كود الأثر) صارت فحصًا عند بناء السجل مع اختباراتها (R)؛ أما دالة لياقة في `Estr.ArchitectureTests` للسجل الإنتاجي فتُضاف في المرحلة 7 حين يوجد.

## ما لم يُختبر
- **الشبكة:** النقل استدعاء دوال في العملية نفسها؛ لا انقطاع حقيقي في منتصف إرسال، ولا زمن وصول، ولا TLS، ولا مصادقة جهاز، ولا توقيع للغلاف، ولا حجم الرسالة.
- **نظام تشغيل خادم الفرع وعتاده** (`ADR-branch-server-os` مفتوح): القياسات على Docker Desktop في ويندوز 11 مع تشغيل اختبارات أخرى أحيانًا في العملية نفسها؛ لا تمثل خادم فرع صغيرًا ولا لينكس.
- **سقوط المركز أو الموقع في منتصف المعاملة** (قتل الحاوية)؛ المقيس هو ذرية PostgreSQL فقط بلا حقن أعطال.
- **تنظيف مفاتيح `inbox`** وحفظها بحسب أيام مهلة الترخيص، وحالة `dead` (الإعادة المحدودة مقيسة في S17 لكنها تنتهي باستثناء والعملية منتظرة، لا بحالة `dead`)، والمرفقات (Claim Check)، وحقيبة وشاشة الجاهزية `ReadinessBundle`.
- **التفويض كبيانات مؤرخة:** جدول `authority` عادي فيه `expires_at` وليس صفوف `valid_during` ثنائية الزمن (P1-19)، ولا توقيع للتفويض (P1-23).
- **قفل أكثر من صف في العملية الواحدة**: كل عملية تقفل صفًا نطاقيًا واحدًا. الجمود بين تفريغين على بندين بترتيب معاكس مقيس (L5 وL5c)، أما عملية واحدة تقفل عدة صفوف، وأكثر من بندين، فلم يُجهدا.
- **فتح الفترة المالية والترحيل الفعلي** وسلسلة التجزئة لقيود المركز ووحدات RLS: الجداول هنا مبسطة لهذه التجربة.
- **أكثر من موقعين لسجل واحد**، وحجم طابور الانتظار فوق 1000 لكل موقع، وعدالة إعادة الفحص عند آلاف المنتظرين (تُمسح بالفهرس الجزئي ولم تُقس منفصلة).
- **إعادة المحاولة على جمود حقيقي:** S17 يحقن `40P01` من الاختبار فقط (في خطوة الحكم وفي خطوة الحفظ). لم يحدث `40P01` ولا `40001` حقيقي في أي اختبار (إعادات L5 وO2 صفر)، فمسار الإعادة لم يجرّب على خطأ تولده PostgreSQL نفسها، ولا `40001` إطلاقًا.
- **فرع الإيقاظ الضائع:** S19 يختبره بترتيب واحد مصنوع (التبعية تُودَع كاملة داخل معاملة المعتمد المفتوحة، بعد قراءته). لم يُختبر سباق حقيقي بين جدولين متزامنين، ولا تبعيات متعددة يُودع بعضها في هذه الفجوة.
- **ذاكرة الموقع المحلية وتغذية بيانات الأساس:** رصيد الموقع المحلي يضبطه الاختبار ثم يصححه الموقع من أحكام المركز فقط (S1)؛ لا تغذية دورية من المركز للأرصدة ولا لبيانات الأساس (بنود الموازنة والسجلات المملوكة والتفويض)، فلم يُقس كم يتقادم رصيد الموقع ولا ما يحدث لسجل أنشأه المركز ولم يصل للموقع (S16 يرفض العملية فقط).
- **استثناء خطوة الحفظ:** يحمل الآن `operation_id` ويثبته S17، لكن بخطأ مُحقن عند نقطة `Store` فقط؛ لم يُختبر فشل خطوة الحفظ عند السباق على المفتاح الفريد (S11) مع استنفاد المحاولات.
- إصدارات PostgreSQL غير 18.7، وتباين القياسات: ثلاث تشغيلات تحت ضغط ذاكرة وتشغيلتان للقائد، على جهاز مشترك، بلا فاصل ثقة.

## متى يُعاد النظر
- إذا ظهر سجل يحتاج فعلًا تعديلًا من موقعين (يُعاد النظر في الخيار ج).
- إذا تجاوز الحمل المستمر على العتاد المستهدف نحو 100 عملية في الثانية، أو صار p95 زمن تطبيق عملية واحدة في المركز غير مقبول للمستخدم: يُعاد النظر في `committed_seq` (الخيار هـ).
- إذا قرر المالك `ADR-branch-server-os` ببديل لا يشغّل PostgreSQL محليًا على الفرع.
- إذا غيّر ADR-016 قاعدة العزل أو أُضيف حد يعتمد على أكثر من صف.
- عند أول اختبار حمل في المرحلة 7 بأرقام تختلف عن هذه بأكثر من الضعف.
