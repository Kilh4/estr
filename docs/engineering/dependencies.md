# تبعيات الحزم الخارجية: السبب والرخصة

الدستور (القيود): «كل حزمة خارجية تُضاف بسطر يبرر سببها ورخصتها»، وAGENTS.md: لا تبعية بلا سطر يبرر. لم يكن في المستودع سجل مخصص، فهذا الملف هو السجل. يُضاف سطر لكل تبعية جديدة في الطلب نفسه الذي يضيفها. مصدر الرخصة هو حقل `license` في `package.json` للحزمة المثبَّتة في `web/node_modules` وفي `web/package-lock.json` (قُرئ كلاهما، وتطابقا).

## web (`web/package.json`)
| الحزمة | الإصدار المثبَّت | النوع | لماذا | الرخصة |
| --- | --- | --- | --- | --- |
| `@angular/common`, `@angular/core`, `@angular/platform-browser` | 22.3.0 | تشغيل | إطار واجهة الويب المعتمد في ADR-ui-stack-review (البند 2) | MIT |
| `@angular/build`, `@angular/cli`, `@angular/compiler`, `@angular/compiler-cli` | 22.3.0 | تطوير | بناء Angular وفحص الأنواع (`ngc --noEmit` للـlint) | MIT |
| `rxjs` | 7.8.2 (النطاق `~7.8.2`) | تشغيل | تبعية نظيرة مطلوبة من `@angular/core` | Apache-2.0 |
| `tslib` | 2.9.1 (النطاق `^2.8.1`) | تشغيل | مساعدات TypeScript التي يتطلبها Angular | 0BSD |
| `typescript` | 6.0.3 (النطاق `~6.0.0`) | تطوير | المترجم الذي يشترطه Angular 22 | Apache-2.0 |
| `@playwright/test` | 1.65.1 | تطوير | اختبار المتصفح (`npm run test:browser`) لمحرك الشاشات | Apache-2.0 |

## خطوط الواجهة (ملفات لا حزم npm)
مخزّنة في `assets/brand/fonts/web` و`desktop`، وتُنسخ إلى `web/public/fonts` بـ`tools/design-tokens/build.mjs --web-assets`. نصوص الرخصة محفوظة بجانب الخطوط.

| الخط | لماذا | الرخصة (الملف) |
| --- | --- | --- |
| IBM Plex Sans Arabic، IBM Plex Mono | خط الواجهة والأرقام (docs/design/identity.md) | SIL OFL 1.1 (`OFL-ibm-plex-sans-arabic.txt`, `OFL-ibm-plex-mono.txt`) |
| Kufam | عناوين عربية | SIL OFL 1.1 (`OFL-kufam.txt`) |
| Unbounded | عناوين لاتينية | SIL OFL 1.1 (`OFL-unbounded.txt`) |

عبارة «Version 1.1» موجودة في الملفات الأربعة (بحث نصي).

## .NET (Directory.Packages.props)
| الحزمة | الإصدار المثبَّت | النوع | لماذا | الرخصة |
| --- | --- | --- | --- | --- |
| `Mono.Cecil` | 0.11.3 | اختبار | قارئ IL الذي تعتمد عليه `NetArchTest.Rules` 1.3.2 أصلًا (تبعية انتقالية بالإصدار نفسه تمامًا، فلا تبعية جديدة). ثُبّتت صراحةً لأن اختبارات FF الذاتية تبني وحدة في الذاكرة وتسلّمها إلى NetArchTest عبر مُنشئها الداخلي (الواجهة العامة للملفات تُبقي الملف مقفولًا على ويندوز)، فلا يجوز أن يتحرك إصدارها مع تحديث NetArchTest دون قصد. اختبار «canary» يفشل برسالة واضحة إذا تغيّر المُنشئ. | MIT |
