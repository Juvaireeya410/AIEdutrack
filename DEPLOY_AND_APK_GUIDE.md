# AIEdutrack — Deployment & APK Guide

Aapka project ab **Backend (Render + PostgreSQL)**, **Frontend (GitHub Pages)**, aur **Android APK (Capacitor)** ke liye ready hai.

---

## Step 1: Code GitHub pe push karein

1. Agar Git installed nahi hai, install karein: https://git-scm.com/download/win (ya **GitHub Desktop** use karein).
2. GitHub pe ek new repository banayein (e.g. `AIEdutrack`).
3. Folder `AIEdutrack` (jahan `Dockerfile`, `render.yaml`, `.gitignore` hain) ko push karein:

```powershell
git init
git add .
git commit -m "Prepare AIEdutrack for Render, GitHub Pages, and APK"
git branch -M main
git remote add origin https://github.com/<YOUR-USERNAME>/AIEdutrack.git
git push -u origin main
```

> **Security:** `.gitignore` already `appsettings.Development.json` aur `App_Data/` ko ignore karta hai, to aapki API keys GitHub pe push nahi hongi.

---

## Step 2: Backend + PostgreSQL ko Render pe deploy karein

### Option 1 (Recommended — 1-click Blueprint):
1. https://render.com pe login karein → **New +** → **Blueprint**.
2. Apna GitHub repo (`AIEdutrack`) select karein.
3. Render `render.yaml` read karke automatically:
   - `aiedutrack-db` (free PostgreSQL) banayega
   - `aiedutrack-api` (Docker web service) banayega
   - `DATABASE_URL` aur `Jwt__Key` automatically set karega
4. Jab Render pooche `Gemini__ApiKey`, apni local `AIEdutrack/appsettings.Development.json` wali key paste karein.
5. **Apply** dabayein — deploy hone ke baad aapko live URL milega, jaise:
   `https://aiedutrack-api.onrender.com`
6. Check karein: `https://aiedutrack-api.onrender.com/health` → `{"status":"ok"}`

### Option 2 (Manual Web Service):
1. **New +** → **PostgreSQL** (Free plan) banayein.
2. **New +** → **Web Service** → GitHub repo connect karein (`Runtime: Docker`).
3. Environment Variables add karein:
   - `DATABASE_URL` = Postgres ki Internal/External Connection String
   - `Jwt__Key` = kam se kam 32 character ki secret string
   - `Jwt__Issuer` = `AIEdutrack`
   - `Jwt__Audience` = `AIEdutrackClient`
   - `Gemini__ApiKey` = aapki Gemini API key
   - `Gemini__Model` = `gemini-3.5-flash-lite`
4. Health Check Path: `/health`

---

## Step 3: Live Backend URL frontend me set karein

File kholein: `AIEdutrack/wwwroot/config.js`

Line 4 me apna Render URL daalein (end me `/` mat lagayein):
```js
const LIVE_API_BASE = "https://aiedutrack-api.onrender.com";
```

Save karke GitHub pe push karein:
```powershell
git add AIEdutrack/wwwroot/config.js
git commit -m "Set live Render API URL"
git push
```

---

## Step 4: Frontend GitHub Pages pe live karein

1. GitHub repo me **Settings** → **Pages** kholein.
2. **Build and deployment** → **Source** ko **GitHub Actions** pe set karein.
3. `.github/workflows/pages.yml` automatically `AIEdutrack/wwwroot` deploy kar dega!
4. Live website URL milega:
   `https://<YOUR-USERNAME>.github.io/AIEdutrack/`

---

## Step 5: Android APK banayein (Capacitor)

`config.js` me live Render URL update karne ke **baad** ye commands run karein (parent `AIEdutrack` folder me):

```powershell
npx cap sync android
```

Phir Android Studio me open karein:
```powershell
npx cap open android
```

Android Studio me:
- **Build → Build Bundle(s) / APK(s) → Build APK(s)** (debug/testing APK)
- Ya **Build → Generate Signed App Bundle / APK...** (final signed APK / Play Store)

APK yahan milega:
`android\app\build\outputs\apk\debug\app-debug.apk`

---

## Important Notes
- **Render free tier sleep:** Free web service 15 min idle hone ke baad sleep ho jata hai; pehli request 30–60 sec le sakti hai.
- **Render free PostgreSQL expiry:** Render ka free Postgres 30 din baad expire ho sakta hai; long-term free ke liye **Neon** (https://neon.tech) ya **Supabase** (https://supabase.com) ka Postgres URL bhi `DATABASE_URL` me paste kar sakte hain.
- **Uploaded PDFs:** `App_Data/ClassroomUploads` Render free tier pe restart/redeploy ke baad reset ho sakte hain (database data safe rehta hai). Future me cloud storage (Cloudinary / Supabase Storage) connect kar sakte hain.
- **Gemini Key Safety:** Purani key agar pehle kisi repo me share hui ho to Google AI Studio se rotate kar lena achha rahega.
