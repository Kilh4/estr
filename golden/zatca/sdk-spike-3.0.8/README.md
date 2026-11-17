# أدلة تجربة ZATCA SDK 3.0.8

| الملف | ما هو |
| --- | --- |
| `simplified-1.xml` | فاتورة مبسطة كتبناها للتجربة (بائع وهمي، رقم ضريبي تجريبي 312345678900003). |
| `simplified-1.signed.xml` | الفاتورة نفسها بعد `-sign` من الـSDK بمفتاحه وشهادته التجريبيين. فيها الشهادة العامة فقط، ولا مفتاح خاص. |

القيم المسجلة من الـSDK:

- تجزئة الفاتورة: `jmFWKdK9aACrTApXm5Jc2pR6yQZ1T6HCAVBXuOTAi/M=`
- PIH أول فاتورة: `NWZlY2ViNjZmZmM4NmYzOGQ5NTI3ODZjNmQ2OTZjNzljMmRiYzIzOWRkNGU5MWI0NjcyOWQ3M2EyN2ZiNTdlOQ==`
- تجزئة «الخصائص الموقّعة» (hex قبل Base64): `85616c0f5feb05b4347a72903958b25c25afbf676076f305eade4bd49114e68e`
- وقت التوقيع: `2026-11-17T10:21:47Z`

نتيجة `-validate` على Java 11: `GLOBAL VALIDATION RESULT = PASSED`.

الملفات تُجزّأ بايتًا ببايت، فـ`.gitattributes` يمنع تغيير نهايات أسطرها. لا تُعدَّل يدويًا. لإعادتها: وقّع `simplified-1.xml` بالـSDK من جديد وحدّث القيم هنا وفي `tests/Estr.UnitTests/Spikes/ZatcaSdkSpikeTests.cs`.
