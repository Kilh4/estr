# إستر ERP — المستودع الجديد

إعادة بناء إستر لشركة شبيل العربية للمقاولات. القواعد في `AGENTS.md` و`docs/constitution.md`، والحالة الحالية في `docs/rebuild/STATE.md`.

## مكان المستودع
يتوقع المستودع أن يكون بجانب المصدر القديم والحزمة:

```
workspace/
├─ legacy/               مصدر إستر 5.0 كما هو (للقراءة فقط)
├─ estr-rebuild-kit/     حزمة إعادة البناء
└─ estr/                 هذا المستودع
```

## الأوامر (من داخل `estr/`)
| الأمر | ما يثبته |
| --- | --- |
| `dotnet build Estr.sln -warnaserror` | البناء نظيف، وأي تحذير يفشله |
| `dotnet run --no-build --project tests/Estr.Kernel.Tests` | المال والتقريب |
| `dotnet run --no-build --project src/Platform/Ping/Estr.Ping.Tests` | أمر الهيكل الماشي: التدقيق والصادر في التزام واحد، ومنع التكرار |
| `dotnet run --no-build --project tests/Estr.ArchitectureTests` | دوال اللياقة FF-01 إلى FF-04 وFF-17 |
| `dotnet run --no-build --project tests/Estr.GoldenTests` | الحالات الذهبية. **تفشل عمدًا في المرحلة 0** لأن النظام لم يُبنَ |
| `python3 tools/reference-calcs/verify_golden.py` | الحاسبة المرجعية تطابق الحالات الذهبية (يحتاج `pip install pyyaml`) |
| `bash tools/spikes/isolation/run.sh` | تجربة write skew على PostgreSQL (متغيرات `PGHOST` و`PGUSER` و`PGPASSWORD`) |

أوامر الأدوات، وتُشغَّل من مجلد `workspace/`:
```
node estr/tools/catalog-converter/convert.ts legacy estr
node estr/tools/golden-extractor/extract.cjs legacy estr/golden/_recorded BR-GL BR-M BR-F06 BR-F07
python3 estr/tools/legacy-inventory/inventory.py legacy estr-rebuild-kit/estr-file-map.csv estr
```

المتطلبات: ‎.NET 10 SDK، وNode 22.18 أو أحدث، وPython 3، وPostgreSQL 16 لتجربة العزل.
