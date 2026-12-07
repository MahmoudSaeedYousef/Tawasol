# CI/CD لواصل (Tawasol API) — نفس نمط Orderly

## الملفات

| المسار | بيعمل إيه |
|---|---|
| `.github/workflows/ci.yml` | بناء على أي push لفرع شغل أو أي PR، ويدوي كمان. من غير أي أسرار. |
| `.github/workflows/deploy.yml` | بناء (بوابة) → بناء صورة → نقلها للسيرفر → تشغيل → فحص `/health`. على push لـ `scratch/local-wip` أو يدوي. |
| `compose.yaml` | بيتنسخ للسيرفر في `/root/wasel/` جنب `wasel.env`. |

الفرق الوحيد عن Orderly إن `deploy` بياخد `needs: build` (نفس B59)، وإن الأسرار مش بتتكتب من GitHub.

## اللي بيتحط في GitHub secrets

Settings → Secrets and variables → Actions → New repository secret:

| الاسم | القيمة |
|---|---|
| `SSH_HOST` | `179.254.74.51` |
| `SSH_USER` | `root` |
| `SSH_PASSWORD` | باسورد root |

لما نحوّل لـ SSH key (زي D4 في Orderly)، بنبدّل `password:` بـ `key: ${{ secrets.SSH_PRIVATE_KEY }}` في الخطوتين 5 و6.

## خطوات على السيرفر

مفيش خطوات إعداد مطلوبة. الملفات دي لازم تكون موجودة أصلاً (وهي موجودة):
`/root/wasel/wasel.env`، `/root/wasel/secrets/firebase-service-account.json`، `/root/wasel/uploads`، `/root/wasel/logs`.

أول ديبلوي بس: الحاوية الحالية `wasel-api` اتعملت بـ`docker run` ومش متابعة لـcompose. الـworkflow بيشيلها أوتوماتيك قبل أول `compose up` (بعد ما يتأكد إنها مش compose-managed). يعني في ثواني downtime مرة واحدة.

لو حبيت تشغّل الـcompose بإيدك قبل أول push:

```bash
cd /root/wasel
DB_NETWORK=$(docker inspect -f '{{range $k,$v := .NetworkSettings.Networks}}{{$k}}{{end}}' orderly-sqlserver) \
  docker compose up -d wasel-api
```

## بعد كده إيه اللي بيحصل

push على `scratch/local-wip` → بناء الحل → بناء صورة `wasel-api` → `scp` للصورة والـcompose → `docker load` → `compose up` → فحص `http://127.0.0.1:8086/health` لمدة 90 ثانية → `compose ps`.
لو الصحة فشلت، الـrun بيفشل وبيطبع آخر 80 سطر لوج.

## حاجات لازم تعرفها

- **مفيش تستات في Tawasol** (مفيش مشروع `Tawasol.Tests`)، فالبوابة build بس. أول ما نضيف تستات، بنضيف `dotnet test` في الـ`ci.yml` والبوابة.
- **الأسرار بتفضل على السيرفر**: الـworkflow بينقل الصورة + `compose.yaml` بس. `wasel.env` مش بيتلمس، ومفيش أسرار تطبيق في GitHub.
- **شبكة قاعدة البيانات** مش hardcoded: الـworkflow بياخد اسمها من `orderly-sqlserver` وقت التشغيل (`DB_NETWORK`)، والـcompose فيه قيمة احتياطية.
- **الرجوع لنسخة قديمة**: `wasel-api:previous` بيتحفظ قبل كل ديبلوي.
  ```bash
  cd /root/wasel
  docker tag wasel-api:previous wasel-api:latest
  DB_NETWORK=$(docker inspect -f '{{range $k,$v := .NetworkSettings.Networks}}{{$k}}{{end}}' orderly-sqlserver) \
    docker compose up -d --no-deps wasel-api
  ```
- **Swagger في Production مقفول** إلا لو `Swagger__Enabled=true` — ده سلوك التطبيق مش الـCI.
- **لو الفرع اتغيّر** (بعد الدمج على `main` مثلاً)، عدّل `branches` في `deploy.yml`.
- **الدومين والشهادة** مش من شغل الـCI: nginx وLet's Encrypt على السيرفر زي ما هما.

## التركيب

من جذر المشروع:

```bash
unzip Tawasol-CI-CD.zip
git add .github/workflows compose.yaml README-CI-CD.md
git commit -m "ci: add GitHub Actions build + deploy and docker compose"
git push origin scratch/local-wip
```
