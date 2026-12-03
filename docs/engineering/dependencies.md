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
| `openapi-fetch` | 0.17.0 | تشغيل | عميل HTTP مُنمَّط يقرأ الأنواع المولَّدة في `web/src/api/schema.d.ts` (P0-3، TD-002). موافقة المالك 2026-12-03 | MIT |

## الجوال (`mobile/package.json`، P0-5)
| الحزمة أو الأداة | الإصدار المثبَّت | النوع | لماذا | الرخصة |
| --- | --- | --- | --- | --- |
| `@capacitor/core`، `@capacitor/android` | 8.6.2 | تشغيل | يغلّف بناء `web/` نفسه في تطبيق أندرويد (ADR-ui-stack-review، قرار المالك 2026-11-25 بالنسخة 8.6.2؛ 8.6.3 و9.0.0 صدرتا بعده ولم تُعتمدا) | MIT |
| `@capacitor/cli` | 8.6.2 | تطوير | `cap add` و`cap sync` | MIT |
| `@aparajita/capacitor-secure-storage` | 8.0.1 (integrity `sha512-NSYIQtH6…ULsVg==`) | تشغيل | يحفظ **رمز جلسة الجهاز وحده** في Android Keystore (AES/GCM) بين تشغيلات التطبيق (TD-020). موافقة المالك 2026-12-03 بشروط. فُحص قبل التثبيت: المستودع `github.com/aparajita/capacitor-secure-storage`، الرخصة MIT، **لا سكربتات install/preinstall/postinstall** فيه ولا في تبعياته (`@capacitor/app` 8.1.2، `@capacitor/keyboard` 8.0.6، `@capacitor/ios` و`core` و`android` 8.6.2، كلها MIT من مستودعات ionic-team)، ولا كود شبكة أو تشغيل عمليات في جزئه الأندرويدي؛ ثُبّت بـ`--ignore-scripts`. **خطر:** يصونه شخص واحد (`ckgaparajita`)؛ إن توقف أو تغيّر صاحبه نثبّت الإصدار ونراجع أي ترقية سطرًا بسطر، والبديل كتابة إضافة Keystore صغيرة بأنفسنا. | MIT |
| Gradle (عبر الـwrapper) | 8.14.3 | أداة بناء | يحدده مشروع أندرويد الذي ولّده Capacitor 8.6.2، ويُنزَّل من services.gradle.org | Apache-2.0 |
| Android Gradle Plugin | 8.13.0 | أداة بناء | يحدده `@capacitor/android` 8.6.2 | Apache-2.0 |
| Temurin JDK | 21.0.13 | أداة | يشترطه AGP 8.13؛ مثبّت 2026-11-25 بموافقة المالك، و`JAVA_HOME` عليه | GPLv2+CE |
| Android SDK: `platforms;android-36`، `build-tools;36.1.0`، `platform-tools` 37.0.3، `emulator` 37.3.10، `system-images;android-36;google_apis;x86_64` | كما ذُكر | أداة | compileSdk/targetSdk 36 من `@capacitor/android` 8.6.2؛ مثبّت 2026-11-25 (P0-1) | Android SDK License |

## مولّد العقد (`tools/openapi-codegen/package.json`، مجلد مستقل)
| الحزمة | الإصدار المثبَّت | النوع | لماذا | الرخصة |
| --- | --- | --- | --- | --- |
| `openapi-typescript` | 7.13.0 | أداة | يولّد أنواع TypeScript من `contracts/openapi/estr-v1.json` (P0-3). موافقة المالك 2026-12-03 | MIT |
| `typescript` | 5.9.3 | أداة | تبعية نظيرة يشترطها `openapi-typescript` 7 (`^5.x`)؛ لذلك المولّد في مجلده لا في `web/` الذي يستعمل TypeScript 6 | Apache-2.0 |

## أدوات .NET المحلية (`dotnet-tools.json`)
| الأداة | الإصدار المثبَّت | لماذا | الرخصة |
| --- | --- | --- | --- |
| `microsoft.openapi.kiota` | 1.39.0 | يولّد عميل C# (`src/Clients/Estr.ApiClient/Generated`) من العقد (P0-3). موافقة المالك 2026-12-03 | MIT |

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
| `Microsoft.AspNetCore.OpenApi` | 10.0.15 | تشغيل (المضيف) | يولّد وثيقة OpenAPI 3.1 من نقاط النهاية (P0-3). موافقة المالك 2026-12-03 | MIT |
| `Microsoft.Extensions.ApiDescription.Server` | 10.0.15 | بناء فقط (`PrivateAssets`) | يكتب الوثيقة وقت البناء حين يطلبها `tools/openapi-codegen` (`-p:OpenApiGenerateDocuments=true`). موافقة المالك 2026-12-03 | MIT |
| `Microsoft.Kiota.Bundle` | 2.2.0 | تشغيل (العميل) | مكتبات تشغيل عميل Kiota المولَّد (Abstractions وHttpClient وJSON/Text/Form/Multipart). موافقة المالك 2026-12-03 | MIT |
| `Mono.Cecil` | 0.11.3 | اختبار | قارئ IL الذي تعتمد عليه `NetArchTest.Rules` 1.3.2 أصلًا (تبعية انتقالية بالإصدار نفسه تمامًا، فلا تبعية جديدة). ثُبّتت صراحةً لأن اختبارات FF الذاتية تبني وحدة في الذاكرة وتسلّمها إلى NetArchTest عبر مُنشئها الداخلي (الواجهة العامة للملفات تُبقي الملف مقفولًا على ويندوز)، فلا يجوز أن يتحرك إصدارها مع تحديث NetArchTest دون قصد. اختبار «canary» يفشل برسالة واضحة إذا تغيّر المُنشئ. | MIT |
