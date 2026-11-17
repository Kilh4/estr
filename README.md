# إستر ERP — شركة شبيل العربية للمقاولات

إعادة بناء إستر من الصفر: C# على .NET 10، PostgreSQL، تطبيق واحد بوحدات، ويب Angular، برنامج ويندوز أصلي WPF، جوال Capacitor.

ابدأ بـ`AGENTS.md` (ملزم)، ثم `docs/constitution.md`، ثم `docs/rebuild/STATE.md` (أين وصلنا).

## التشغيل على ويندوز

```powershell
powershell -ExecutionPolicy Bypass -File eng\dev.ps1 build       # بناء بلا تحذيرات
powershell -ExecutionPolicy Bypass -File eng\dev.ps1 test        # دوال اللياقة + التكامل (PostgreSQL حقيقي) + الحالات الذهبية
powershell -ExecutionPolicy Bypass -File eng\dev.ps1 db-setup    # قاعدة estr_dev ودور التطبيق والمشترك shabeel
powershell -ExecutionPolicy Bypass -File eng\dev.ps1 api         # الخادم على http://localhost:5080
powershell -ExecutionPolicy Bypass -File eng\dev.ps1 desktop     # برنامج ويندوز
```

السجلات الكاملة في `artifacts\logs\`. كلمات المرور من متغيرات بيئة المستخدم فقط (`ESTR_DEV_PG_SUPERPASSWORD`، `ESTR_APP_DB_PASSWORD`).

## الأدوات

| الأداة | الأمر |
| --- | --- |
| تحويل كتالوج الشاشات (978) | `node tools/catalog-converter/convert.ts --legacy ../legacy` |
| تسجيل ما يجيبه إستر 5.0 | `node tools/golden-extractor/extract.cjs --legacy ../legacy --files flow3,gl9` |
| مطابقة الحالات الذهبية مع الحاسبة المرجعية | `python tools/reference-calcs/verify_cases.py` |
