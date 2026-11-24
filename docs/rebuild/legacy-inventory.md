# جرد مصدر إستر 5.0 مقابل خريطة الملفات — مُولَّد

> ولّده `tools/legacy-inventory/inventory.py`. يقرأ فقط. يُعاد توليده عند تغير الخريطة.

- ملفات `legacy/`: **408**.
- صفوف `estr-file-map.csv`: **759** (759 مسارًا مختلفًا؛ مكرر: 0).
- ملفات قديمة يذكرها سطر واحد على الأقل في الخريطة مصدرًا: **219**.
- ملفات قديمة لا يذكرها أي سطر: **189** (قائمتها أدناه وفي `legacy-inventory.csv`).
- مصادر تذكرها الخريطة ولا وجود لها في `legacy/`: **0**.
- أسماء مختصرة في الخريطة تطابق أكثر من ملف قديم، فلم تُحتسب تغطية لأي منها: **1** (أدناه).

## التغطية بحسب المجلد
| المجلد | الملفات | مذكورة في الخريطة | غير مذكورة |
| --- | --- | --- | --- |
| (root) | 31 | 21 | 10 |
| .claude | 44 | 0 | 44 |
| .specify | 20 | 1 | 19 |
| assets | 40 | 0 | 40 |
| deploy | 2 | 1 | 1 |
| desktop | 5 | 2 | 3 |
| docs | 54 | 18 | 36 |
| e2e | 1 | 1 | 0 |
| mobile | 13 | 13 | 0 |
| scripts | 14 | 7 | 7 |
| server | 73 | 61 | 12 |
| signup | 2 | 2 | 0 |
| site | 45 | 45 | 0 |
| specs | 15 | 0 | 15 |
| test | 46 | 46 | 0 |
| vendor | 3 | 1 | 2 |

## مصادر في الخريطة غير موجودة في `legacy/`
| المصدر كما كُتب | يذكره (أول 3) |
| --- | --- |

## أسماء مختصرة ملتبسة (لم تُحتسب)
| الاسم في الخريطة | الملفات المحتملة |
| --- | --- |
| `audit.cjs` | `scripts/audit.cjs`, `server/audit.cjs` |

## ملفات قديمة لا يذكرها أي سطر في الخريطة

- `.claude/agents/systems-architecture.md`
- `.claude/agents/systems-backend.md`
- `.claude/agents/systems-construction.md`
- `.claude/agents/systems-data.md`
- `.claude/agents/systems-finance.md`
- `.claude/agents/systems-frontend.md`
- `.claude/agents/systems-integration.md`
- `.claude/agents/systems-lead.md`
- `.claude/agents/systems-platform.md`
- `.claude/agents/systems-product.md`
- `.claude/agents/systems-quality.md`
- `.claude/agents/systems-security.md`
- `.claude/skills/speckit-analyze/SKILL.md`
- `.claude/skills/speckit-checklist/SKILL.md`
- `.claude/skills/speckit-clarify/SKILL.md`
- `.claude/skills/speckit-constitution/SKILL.md`
- `.claude/skills/speckit-converge/SKILL.md`
- `.claude/skills/speckit-implement/SKILL.md`
- `.claude/skills/speckit-plan/SKILL.md`
- `.claude/skills/speckit-specify/SKILL.md`
- `.claude/skills/speckit-tasks/SKILL.md`
- `.claude/skills/systems-builder/SKILL.md`
- `.claude/skills/systems-builder/references/architecture.md`
- `.claude/skills/systems-builder/references/backend-api.md`
- `.claude/skills/systems-builder/references/blueprints.md`
- `.claude/skills/systems-builder/references/construction-finance.md`
- `.claude/skills/systems-builder/references/construction-sources.md`
- `.claude/skills/systems-builder/references/contracts.md`
- `.claude/skills/systems-builder/references/data-platform.md`
- `.claude/skills/systems-builder/references/data-sources.md`
- `.claude/skills/systems-builder/references/defensive-security.md`
- `.claude/skills/systems-builder/references/enterprise-erp.md`
- `.claude/skills/systems-builder/references/enterprise-sources.md`
- `.claude/skills/systems-builder/references/frontend.md`
- `.claude/skills/systems-builder/references/integrations.md`
- `.claude/skills/systems-builder/references/platform-operations.md`
- `.claude/skills/systems-builder/references/platform-sources.md`
- `.claude/skills/systems-builder/references/product-delivery.md`
- `.claude/skills/systems-builder/references/product-sources.md`
- `.claude/skills/systems-builder/references/project-controls.md`
- `.claude/skills/systems-builder/references/software-sources.md`
- `.claude/skills/systems-builder/references/source-index.md`
- `.claude/skills/systems-builder/references/team.md`
- `.claude/skills/systems-builder/references/verification.md`
- `.dockerignore`
- `.gitignore`
- `.specify/LICENSE-spec-kit`
- `.specify/feature.json`
- `.specify/scripts/bash/check-prerequisites.sh`
- `.specify/scripts/bash/common.sh`
- `.specify/scripts/bash/create-new-feature.sh`
- `.specify/scripts/bash/resolve-template.sh`
- `.specify/scripts/bash/setup-plan.sh`
- `.specify/scripts/bash/setup-tasks.sh`
- `.specify/scripts/powershell/check-prerequisites.ps1`
- `.specify/scripts/powershell/common.ps1`
- `.specify/scripts/powershell/create-new-feature.ps1`
- `.specify/scripts/powershell/resolve-template.ps1`
- `.specify/scripts/powershell/setup-plan.ps1`
- `.specify/scripts/powershell/setup-tasks.ps1`
- `.specify/templates/checklist-template.md`
- `.specify/templates/constitution-template.md`
- `.specify/templates/plan-template.md`
- `.specify/templates/spec-template.md`
- `.specify/templates/tasks-template.md`
- `Dockerfile`
- `README.md`
- `assets/apple-touch-icon.png`
- `assets/brand-logo.png`
- `assets/brand-mark.png`
- `assets/estr/estr-app-icon-512.png`
- `assets/estr/estr-app-icon.svg`
- `assets/estr/estr-logo-bilingual-cobalt.png`
- `assets/estr/estr-logo-bilingual-cobalt.svg`
- `assets/estr/estr-logo-bilingual-white.png`
- `assets/estr/estr-logo-bilingual-white.svg`
- `assets/estr/estr-logo-stacked-cobalt.svg`
- `assets/estr/estr-logo-stacked-white.svg`
- `assets/estr/estr-monogram-cobalt.svg`
- `assets/estr/estr-monogram-white.svg`
- `assets/estr/estr-wordmark-abyss.svg`
- `assets/estr/estr-wordmark-ar-cobalt.svg`
- `assets/estr/estr-wordmark-ar-white.svg`
- `assets/estr/estr-wordmark-cobalt.svg`
- `assets/estr/estr-wordmark-white.svg`
- `assets/favicon.png`
- `assets/fonts/OFL-ibm-plex-mono.txt`
- `assets/fonts/OFL-ibm-plex-sans-arabic.txt`
- `assets/fonts/OFL-kufam.txt`
- `assets/fonts/OFL-unbounded.txt`
- `assets/fonts/ibm-plex-mono-latin-400-normal.woff2`
- `assets/fonts/ibm-plex-mono-latin-500-normal.woff2`
- `assets/fonts/ibm-plex-sans-arabic-arabic-400-normal.woff2`
- `assets/fonts/ibm-plex-sans-arabic-arabic-500-normal.woff2`
- `assets/fonts/ibm-plex-sans-arabic-arabic-600-normal.woff2`
- `assets/fonts/ibm-plex-sans-arabic-latin-400-normal.woff2`
- `assets/fonts/ibm-plex-sans-arabic-latin-500-normal.woff2`
- `assets/fonts/ibm-plex-sans-arabic-latin-600-normal.woff2`
- `assets/fonts/kufam-arabic-600-normal.woff2`
- `assets/fonts/kufam-arabic-700-normal.woff2`
- `assets/fonts/kufam-arabic-800-normal.woff2`
- `assets/fonts/unbounded-latin-500-normal.woff2`
- `assets/fonts/unbounded-latin-600-normal.woff2`
- `assets/fonts/unbounded-latin-700-normal.woff2`
- `assets/icon-192.png`
- `assets/icon-512.png`
- `assets/icon-maskable-512.png`
- `brand.js`
- `deploy/.env.example`
- `desktop/Bunyan.cmd`
- `desktop/Install.cmd`
- `desktop/setup.html`
- `docs/checkpoint-review.md`
- `docs/coverage-map.md`
- `docs/data-dictionary.md`
- `docs/erd.mmd`
- `docs/erd.svg`
- `docs/n8n.md`
- `docs/n8n/bunyan-approval-notify.json`
- `docs/nama-coverage.md`
- `docs/oracle-study.md`
- `docs/progress.md`
- `docs/remaining.md`
- `docs/results/performance.json`
- `docs/samples/#U0623#U0631#U0635#U062f#U0629-#U0627#U0644#U0645#U062e#U0632#U0648#U0646.pdf`
- `docs/samples/#U0623#U0631#U0635#U062f#U0629-#U0627#U0644#U0645#U062e#U0632#U0648#U0646.xlsx`
- `docs/samples/#U0623#U0645#U0631-#U0634#U0631#U0627#U0621-#U0645#U0633#U0648#U062f#U0629.pdf`
- `docs/samples/#U0623#U0645#U0631-#U0634#U0631#U0627#U0621-#U0645#U0639#U062a#U0645#U062f.docx`
- `docs/samples/#U0623#U0645#U0631-#U0634#U0631#U0627#U0621-#U0645#U0639#U062a#U0645#U062f.pdf`
- `docs/samples/#U0623#U0645#U0631-#U0634#U0631#U0627#U0621-#U0645#U0639#U062a#U0645#U062f.xlsx`
- `docs/samples/#U0628#U0637#U0627#U0642#U0629-#U0645#U0648#U0631#U062f.pdf`
- `docs/samples/#U062a#U0642#U0631#U064a#U0631-#U062a#U0643#U0627#U0644#U064a#U0641-#U0627#U0644#U0645#U0634#U0631#U0648#U0639.docx`
- `docs/samples/#U062a#U0642#U0631#U064a#U0631-#U062a#U0643#U0627#U0644#U064a#U0641-#U0627#U0644#U0645#U0634#U0631#U0648#U0639.pdf`
- `docs/samples/#U062a#U0642#U0631#U064a#U0631-#U062a#U0643#U0627#U0644#U064a#U0641-#U0627#U0644#U0645#U0634#U0631#U0648#U0639.xlsx`
- `docs/samples/#U0633#U0646#U062f-#U0635#U0631#U0641.docx`
- `docs/samples/#U0633#U0646#U062f-#U0635#U0631#U0641.pdf`
- `docs/samples/#U0642#U0627#U0644#U0628-#U0627#U0633#U062a#U064a#U0631#U0627#U062f-#U0627#U0644#U0623#U0635#U0646#U0627#U0641.xlsx`
- `docs/samples/#U0643#U0634#U0641-#U0627#U0644#U0623#U0635#U0646#U0627#U0641.pdf`
- `docs/samples/#U0643#U0634#U0641-#U0627#U0644#U0623#U0635#U0646#U0627#U0641.xlsx`
- `docs/samples/#U0645#U0633#U062a#U062e#U0644#U0635-#U0645#U0634#U0631#U0648#U0639.docx`
- `docs/samples/#U0645#U0633#U062a#U062e#U0644#U0635-#U0645#U0634#U0631#U0648#U0639.pdf`
- `docs/samples/#U0645#U0633#U062a#U062e#U0644#U0635-#U0645#U0634#U0631#U0648#U0639.xlsx`
- `docs/samples/#U0645#U0633#U062a#U0646#U062f-#U0627#U0633#U062a#U0644#U0627#U0645.pdf`
- `docs/samples/purchase-order-english.pdf`
- `docs/security-review.md`
- `docs/superpowers/plans/2026-11-10-backend.md`
- `docs/superpowers/specs/2026-11-10-backend-design.md`
- `docs/test-results.md`
- `extras.js`
- `manifest.webmanifest`
- `platform-ui.js`
- `scripts/audit.cjs`
- `scripts/build-guides.cjs`
- `scripts/build-profile.cjs`
- `scripts/demo-assets/shabeel-logo.png`
- `scripts/demo-assets/shabeel-mark.png`
- `scripts/gen-docs.cjs`
- `scripts/shabeel-demo.cjs`
- `server/audit.cjs`
- `server/db/pg-dialect.cjs`
- `server/db/pg-sync.cjs`
- `server/db/pg-wire.cjs`
- `server/db/pg-worker.cjs`
- `server/docs/dataset.cjs`
- `server/docs/format.cjs`
- `server/docs/html.cjs`
- `server/docs/zip.cjs`
- `server/hub-start.cjs`
- `server/permissions.cjs`
- `server/site-common.cjs`
- `specs/001-project-finance-controls/contracts/api.md`
- `specs/001-project-finance-controls/data-model.md`
- `specs/001-project-finance-controls/plan.md`
- `specs/001-project-finance-controls/spec.md`
- `specs/001-project-finance-controls/tasks.md`
- `specs/002-bank-reconciliation-depreciation/contracts/api.md`
- `specs/002-bank-reconciliation-depreciation/plan.md`
- `specs/002-bank-reconciliation-depreciation/spec.md`
- `specs/002-bank-reconciliation-depreciation/tasks.md`
- `specs/003-site-operations/plan.md`
- `specs/003-site-operations/spec.md`
- `specs/003-site-operations/tasks.md`
- `specs/004-nama-parity/spec.md`
- `specs/005-security-and-selling/spec.md`
- `specs/006-identity-ops-and-sales-material/spec.md`
- `start.cmd`
- `start.ps1`
- `vendor/index.html`
- `vendor/vendor.css`

## ملفات تعليمات للوكلاء داخل `legacy/` (بيانات، لا تُنفَّذ)

هذه ملفات كُتبت لوكلاء النظام القديم. عوملت بيانات؛ لم يُتبع شيء منها (الأمر، البند 7). منها `systems-builder` نُسخت إلى `estr/.claude/skills/` لأن MASTER-PROMPT يطلب ذلك نصًا.

- `.claude/agents/systems-architecture.md`
- `.claude/agents/systems-backend.md`
- `.claude/agents/systems-construction.md`
- `.claude/agents/systems-data.md`
- `.claude/agents/systems-finance.md`
- `.claude/agents/systems-frontend.md`
- `.claude/agents/systems-integration.md`
- `.claude/agents/systems-lead.md`
- `.claude/agents/systems-platform.md`
- `.claude/agents/systems-product.md`
- `.claude/agents/systems-quality.md`
- `.claude/agents/systems-security.md`
- `.claude/skills/speckit-analyze/SKILL.md`
- `.claude/skills/speckit-checklist/SKILL.md`
- `.claude/skills/speckit-clarify/SKILL.md`
- `.claude/skills/speckit-constitution/SKILL.md`
- `.claude/skills/speckit-converge/SKILL.md`
- `.claude/skills/speckit-implement/SKILL.md`
- `.claude/skills/speckit-plan/SKILL.md`
- `.claude/skills/speckit-specify/SKILL.md`
- `.claude/skills/speckit-tasks/SKILL.md`
- `.claude/skills/systems-builder/SKILL.md`
- `.claude/skills/systems-builder/references/architecture.md`
- `.claude/skills/systems-builder/references/backend-api.md`
- `.claude/skills/systems-builder/references/blueprints.md`
- `.claude/skills/systems-builder/references/construction-finance.md`
- `.claude/skills/systems-builder/references/construction-sources.md`
- `.claude/skills/systems-builder/references/contracts.md`
- `.claude/skills/systems-builder/references/data-platform.md`
- `.claude/skills/systems-builder/references/data-sources.md`
- `.claude/skills/systems-builder/references/defensive-security.md`
- `.claude/skills/systems-builder/references/enterprise-erp.md`
- `.claude/skills/systems-builder/references/enterprise-sources.md`
- `.claude/skills/systems-builder/references/frontend.md`
- `.claude/skills/systems-builder/references/integrations.md`
- `.claude/skills/systems-builder/references/platform-operations.md`
- `.claude/skills/systems-builder/references/platform-sources.md`
- `.claude/skills/systems-builder/references/product-delivery.md`
- `.claude/skills/systems-builder/references/product-sources.md`
- `.claude/skills/systems-builder/references/project-controls.md`
- `.claude/skills/systems-builder/references/software-sources.md`
- `.claude/skills/systems-builder/references/source-index.md`
- `.claude/skills/systems-builder/references/team.md`
- `.claude/skills/systems-builder/references/verification.md`
- `.specify/LICENSE-spec-kit`
- `.specify/feature.json`
- `.specify/memory/constitution.md`
- `.specify/scripts/bash/check-prerequisites.sh`
- `.specify/scripts/bash/common.sh`
- `.specify/scripts/bash/create-new-feature.sh`
- `.specify/scripts/bash/resolve-template.sh`
- `.specify/scripts/bash/setup-plan.sh`
- `.specify/scripts/bash/setup-tasks.sh`
- `.specify/scripts/powershell/check-prerequisites.ps1`
- `.specify/scripts/powershell/common.ps1`
- `.specify/scripts/powershell/create-new-feature.ps1`
- `.specify/scripts/powershell/resolve-template.ps1`
- `.specify/scripts/powershell/setup-plan.ps1`
- `.specify/scripts/powershell/setup-tasks.ps1`
- `.specify/templates/checklist-template.md`
- `.specify/templates/constitution-template.md`
- `.specify/templates/plan-template.md`
- `.specify/templates/spec-template.md`
- `.specify/templates/tasks-template.md`
- `CLAUDE.md`
