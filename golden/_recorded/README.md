# ما سجّله إستر 5.0 فعلًا

مولَّد بـ`node tools/golden-extractor/extract.cjs --legacy ../legacy --out golden/_recorded --files <...>`. لا يُعدَّل يدويًا.

- `traces/<test>.jsonl`: كل طلب HTTP أرسله اختبار قديم إلى الخادم القديم، بالاختبار الذي أرسله، والرد كما أعاده النظام.
- `traces/<test>.tap`: نتيجة تشغيل الاختبار القديم (ناجح/فاشل).
- `index.json`: كل قاعدة BR من `legacy/docs/business-rules.md` مع ملفات اختبارها، وهل سُجّلت، وأي اختبار يذكرها باسمه.

هذه **أدلة** تُكتب منها الحالات الذهبية (`golden/<domain>/BR-xxx.case.yaml`) بالأسماء من المسرد، وليست حالات ذهبية بذاتها.
