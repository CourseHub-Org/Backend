# CourseHub API | دليل Apidog وفرق الواجهة

مرجع عملي للـ frontend والـ client teams. ملف `openapi.yaml` هو عقد API قابل للاستيراد إلى Apidog؛ هذا الدليل يشرح تشغيله، تدفق تسجيل الدخول، شكل الردود، الصلاحيات ورفع/تنزيل الملفات.

## استيراد المجموعة إلى Apidog

1. افتح المشروع في Apidog ثم اختر **Import** > **OpenAPI**.
2. اختر `docs/apidog/openapi.yaml` من جذر المشروع.
3. أنشئ Environment باسم **Local HTTPS** واجعل `baseUrl` يساوي `https://localhost:7240`.
4. لو شغّلت profile HTTP استخدم `http://localhost:5236`.
5. بعد تسجيل الدخول، انسخ `data.accessToken` إلى متغير البيئة `accessToken`، ثم أرسل `Authorization: Bearer {{accessToken}}` للعمليات المحمية.

> على HTTPS المحلي قد يظهر تحذير شهادة التطوير. وثّق شهادة ASP.NET على جهاز التطوير، أو استخدم HTTP المحلي. لا تعطل التحقق من الشهادة في بيئة الإنتاج.

## عنوان الخدمة وحالتها

| الغرض | الطريقة | العنوان | يتطلب دخولًا |
|---|---|---|---|
| فحص تشغيل API | GET | `/health` | لا |
| فحص قاعدة البيانات والتخزين | GET | `/health/ready` | لا |

## شكل الاستجابة

كل استجابات JSON تستخدم envelope موحدًا:

```json
{
  "success": true,
  "data": { "...": "..." },
  "error": null,
  "traceId": "00-..."
}
```

عند الخطأ تكون `success=false` و`data=null`، ويحتوي `error` على `code` و`message` وقد يحتوي `details` لكل حقل. احتفظ بـ`traceId` عند إرسال بلاغ للفريق. تنزيل PDF استجابة binary مباشرة، وليس envelope.

أكواد شائعة: `validation_failed` (بيانات غير صالحة)، `unauthorized` (تسجيل دخول مطلوب/منتهي)، `forbidden` (الدور لا يسمح)، `not_found`، `rate_limited`، `file_too_large`، `unsupported_file_type`.

## تسجيل الدخول وتجديد الجلسة

### 1. تسجيل طالب

`POST /api/auth/register`

```json
{
  "fullName": "Ada Lovelace",
  "email": "ada@example.com",
  "password": "CourseHub8",
  "studentCode": "12345678",
  "enrollmentYear": 2024,
  "specializationId": 1
}
```

`enrollmentYear` هي سنة دخول الجامعة. `studentCode` ثمانية أرقام بالضبط. كلمة المرور 8 أحرف على الأقل وبها حرف كبير وصغير ورقم. التسجيل العام ينشئ دور `Student` فقط.

### 2. تسجيل الدخول

`POST /api/auth/login`

```json
{ "email": "ada@example.com", "password": "CourseHub8" }
```

الـ access token يرجع في `data.accessToken` ومدته الافتراضية 15 دقيقة. الـ refresh token يوضع في cookie باسم `refreshToken`، HttpOnly ومساره `/api/auth` ومدته الافتراضية 7 أيام. لا يستطيع JavaScript قراءة هذه الـ cookie عمدًا.

### 3. حفظ الجلسة في المتصفح

استخدم `credentials: "include"` مع login/refresh/logout حتى تُرسل وتُستقبل الـ cookie. في بيئة production يجب أن يكون frontend والـ API على origins متوافقة مع SameSite/CORS وHTTPS. CORS يسمح بالـ credentials فقط للـ origins الموجودة في إعداد `Cors:AllowedOrigins` على الخادم.

```js
const response = await fetch(`${baseUrl}/api/auth/login`, {
  method: "POST",
  credentials: "include",
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify({ email, password })
});
const result = await response.json();
if (!result.success) throw new Error(result.error.message);
const accessToken = result.data.accessToken;
```

خزّن access token في ذاكرة التطبيق قدر الإمكان وأرفقه بالطلبات المحمية:

```js
const response = await fetch(`${baseUrl}/api/auth/me`, {
  headers: { Authorization: `Bearer ${accessToken}` }
});
```

### 4. عند انتهاء access token

نادِ `POST /api/auth/refresh` مع `credentials: "include"` ومن دون إرسال refresh token في body أو قراءته من JavaScript. الخادم يدوّر cookie ويرجع access token جديدًا. إذا رجع 401 اطلب من المستخدم تسجيل الدخول مجددًا.

`POST /api/auth/logout` يحتاج Bearer access token و`credentials: "include"` لمسح cookie وإنهاء الجلسة. `GET /api/auth/me` يعيد بيانات المستخدم والدور والتخصص.

> App/API على origin مختلفين؟ `credentials: include` وحده لا يكفي: على الخادم تحديد origin الواجهة بدقة في CORS. Cookie `SameSite=Lax`؛ لو frontend مستضاف على موقع مختلف تمامًا فقد يلزم تغيير إعداد cookie إلى `SameSite=None` مع Secure وتهيئة CSRF مناسبة قبل الاعتماد على cookies cross-site.

## الصلاحيات

| المجموعة | زائر | Student | Admin |
|---|---:|---:|---:|
| قائمة التخصصات والمواد | نعم | نعم | نعم |
| قراءة موارد المادة والبحث والتنزيل | لا | نعم | نعم |
| التسجيل والدخول | نعم | نعم | نعم |
| رفع مورد PDF | لا | نعم | لا (حسب policy الحالية) |
| إنشاء/تعديل/حذف التخصصات والمواد | لا | لا | نعم |
| حذف مورد | لا | لا | نعم |
| بيانات المستخدم الحالية والخروج | لا | نعم | نعم |

عمليات الموارد تتطلب access token. أي عملية Admin ترجع `403` إذا كان المستخدم مسجلًا بدور آخر.

## التخصصات والمواد

### Specializations

- `GET /api/specializations` يعرض النشط فقط افتراضيًا.
- أرسل `?includeInactive=true` لعرض غير النشط؛ هذا الخيار مؤثر للـ Admin فقط.
- `POST /api/specializations`, `PUT /api/specializations/{id}`, `DELETE /api/specializations/{id}` للـ Admin.

### Subjects

- `GET /api/subjects` يقبل `level` من 1 إلى 4، و`semester` من 1 إلى 2، و`specializationId`، و`includeInactive` (للـ Admin).
- `GET /api/subjects/{id}` لقراءة مادة واحدة.
- إنشاء/تعديل مادة للـ Admin. الطلب يضم `specializations`، وكل رابط يحدد `specializationId`, `level`, `semester`:

```json
{
  "code": "CS101",
  "name": "Introduction to Programming",
  "description": "Programming fundamentals",
  "isActive": true,
  "specializations": [
    { "specializationId": 1, "level": 1, "semester": 1 },
    { "specializationId": 2, "level": 1, "semester": 1 }
  ]
}
```

القائمة المزروعة في بيئة Development تشمل CS وAI وIS وNT وموادها وروابط التخصصات. استخدم IDs التي ترجعها endpoints، ولا تفترض أن أرقامها ثابتة بين قواعد البيانات. `CreditHours` موجودة في ملف المنهج المصدر لكنها غير ممثلة حاليًا في موديل المادة أو API.

## الموارد: استعراض وبحث

قراءة قوائم الموارد والبحث وتفاصيل المورد عامة ولا تحتاج Bearer token. تنزيل/معاينة الملفات يتطلب تسجيل الدخول، والرفع متاح للطالب والمدير، والحذف للمدير فقط.

- `GET /api/resources/subject/{subjectId}?page=1&pageSize=20&order=desc`
- `GET /api/resources/search?query=algorithms&subjectId=1&category=LectureNotes&page=1&pageSize=20&order=desc`
- `GET /api/resources/{id}` يعرض metadata.
- الترتيب `asc` أو `desc`، الافتراضي `desc`. الصفحة تبدأ من 1؛ الحجم الافتراضي 20 والحد الأقصى 50.
- `category` إحدى القيم النصية `LectureNotes`, `Summary`, `PreviousExam`.

نتيجة القائمة مقسمة داخل `data` إلى `items`, `page`, `pageSize`, `totalCount`, `totalPages`، وقد تحتوي `message` على توضيح اختياري. قارن `page` مع `totalPages` لتحديد وجود صفحة تالية.

## رفع ملف

`POST /api/resources` بصيغة `multipart/form-data` ودور Student. الحقول:

| الحقل | النوع | مطلوب | ملاحظات |
|---|---|---:|---|
| `title` | text | نعم | عنوان المورد |
| `description` | text | لا | وصف اختياري |
| `category` | text | نعم | `LectureNotes` أو `Summary` أو `PreviousExam` |
| `academicYear` | number | لا | السنة الأكاديمية إذا كانت متاحة |
| `subjectId` | number | نعم | ID من قائمة المواد |
| `file` | file | نعم | PDF أو HTML حتى 5 MiB؛ ملفات HTML تُنزّل كمرفق ولا تُعرض داخل الموقع |

مثال browser fetch:

```js
const body = new FormData();
body.append("title", title);
body.append("category", "LectureNotes");
body.append("subjectId", String(subjectId));
body.append("file", file);
if (description) body.append("description", description);
if (academicYear) body.append("academicYear", String(academicYear));
const response = await fetch(`${baseUrl}/api/resources`, {
  method: "POST",
  headers: { Authorization: `Bearer ${accessToken}` },
  body
});
```

لا تضبط `Content-Type` يدويًا مع `FormData`؛ المتصفح يضيف boundary. الخادم يتحقق من PDF والحجم ومحتوى الملف، وقد يرفض نسخة مكررة للمادة نفسها. حد الملف 5 MiB وحد الطلب الكلي 6 MiB لاحتساب multipart overhead. الرفع محدد المعدل بـ20 طلبًا في الساعة لكل مستخدم مسجل.

## تنزيل أو معاينة

- تنزيل: `GET /api/resources/{id}/download` مع Bearer token؛ يدعم ملفات PDF وHTML.
- معاينة: `GET /api/resources/{id}/download?inline=true` لطلب عرض inline.
- ملفات HTML تُرسل دائمًا كمرفقات للتنزيل حتى لا تعمل داخل أصل الـ API. طلب `inline=true` لا يعرضها داخل المتصفح.
- استخدم `fetch` مع Authorization ثم `response.blob()` إذا احتجت تمرير token يدويًا؛ رابط مباشر في `<a>` لا يضيف Bearer header تلقائيًا. بديل الواجهة فتح stream عبر fetch وإنشاء object URL، ثم إلغاءه بعد الانتهاء.
- الخادم يدعم byte ranges للـ PDF.

## أخطاء وتكامل آمن

- تعامل مع كل status code، وليس `success` وحده. 401 تعني محاولة refresh مرة واحدة ثم إعادة الطلب مرة واحدة؛ تجنب refresh loop.
- اعرض أخطاء الحقول من `error.details` بجانب input المناسب. لا تعرض تفاصيل تقنية أو `traceId` للمستخدم، لكن سجله للدعم.
- لا تضع مفاتيح JWT أو أسرار الإدارة في frontend أو ملف environment منشور.
- استخدم HTTPS خارج التطوير، وخلي الـ API يحدد CORS origins المسموح بها.
- حدود تسجيل الدخول/التسجيل: 10 طلبات في الدقيقة لكل IP. في تجاوز الحدود يرجع 429 و`rate_limited`.

## endpoint checklist

| المجموعة | endpoints |
|---|---|
| Authentication | `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/refresh`, `POST /api/auth/logout`, `GET /api/auth/me` |
| Specializations | `GET/POST /api/specializations`, `PUT/DELETE /api/specializations/{id}` |
| Subjects | `GET/POST /api/subjects`, `GET/PUT/DELETE /api/subjects/{id}` |
| Resources | `GET /api/resources/subject/{subjectId}`, `GET /api/resources/search`, `GET /api/resources/{id}`, `POST /api/resources`, `GET /api/resources/{id}/download`, `DELETE /api/resources/{id}` |
| Health | `GET /health`, `GET /health/ready` |

للتفاصيل الدقيقة للحقول والاستجابات، استخدم OpenAPI في `openapi.yaml` داخل Apidog. إذا تغير controller أو DTO، حدّث ملف OpenAPI وهذا الدليل في نفس التغيير.

