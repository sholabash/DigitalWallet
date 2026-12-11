# Hosting DigitalWallet for free

Same recipe as Bash Event - three free services, about 30 minutes.

| Part | Service | Free plan |
|---|---|---|
| Database (PostgreSQL) | **Neon** - neon.com | 1 GB per project, no card needed |
| API (.NET 10, Docker) | **Render** - render.com | Sleeps after 15 min idle, wakes in ~1 minute |
| Website (Blazor) | **Netlify** - netlify.com | Static files, always on |

> Passwords and keys go into Render's "Environment" page only - never into GitHub.

## 1. Database on Neon

1. In your Neon account create a **new project** `digitalwallet`, region **Europe (Frankfurt)**.
2. From **Connect**, build a .NET (Npgsql) connection string:

   ```
   Host=ep-xxxx.eu-central-1.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=xxxx;SSL Mode=Require
   ```

## 2. API on Render

1. Push the repo to GitHub (`sholabash/DigitalWallet`).
2. Render: **New > Blueprint**, choose the repo - `render.yaml` creates `digitalwallet-api`.
3. Fill in the secrets:

   | Key | Value |
   |---|---|
   | `ConnectionStrings__Default` | the Neon string |
   | `Cors__AllowedOrigins__0` | your Netlify address (step 3) - placeholder for now |
   | `Demo__Password` | password for the two demo customers (public in your README) |
   | `Admin__Emails__0` | the email of **your own** account - sign up on the live site, then restart the API to become admin |

4. Check `https://digitalwallet-api.onrender.com/api/health` says `healthy`.

## 3. Website on Netlify

1. If Render's address differs, update `src/DigitalWallet.Web/wwwroot/appsettings.Production.json`.
2. Build:

   ```powershell
   dotnet publish src/DigitalWallet.Web -c Release -o publish/web
   ```

3. Netlify: **Add new site > Deploy manually**, drag **`publish/web/wwwroot`** in, rename the site
   (e.g. `digitalwallet-demo` -> `https://digitalwallet-demo.netlify.app`).
4. On Render set `Cors__AllowedOrigins__0` to that address (no trailing slash).

## Demo accounts (created automatically)

| Customer | Email | Password |
|---|---|---|
| Ada Okafor | `demo.ada@digitalwallet.app` | your `Demo__Password` |
| Bola Adeyemi | `demo.bola@digitalwallet.app` | your `Demo__Password` |

Each has EUR and NGN wallets and two months of history (top-ups and transfers with notes), so the
dashboard, history, insights chart and CSV statement all have data. Ada and Bola can send each other money.
The demo accounts are **not** admins.

## Updating later

- **API**: push to GitHub - Render redeploys.
- **Website**: run `dotnet publish` again and drag the new `wwwroot` onto the site's **Deploys** page.
