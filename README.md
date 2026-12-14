# רשת לדוגמה · מערכת דשבורדים

A sample budget-dashboard system for a retail chain: a fictional home-goods chain with eight branches, five mall kiosks and a few other divisions (online store, wholesale, logistics center, customer club, service). It reads the chain's budget tree from an ERP API (planned vs. actual by account and month), maps accounts to business units, and shows three dashboards with per-user permissions.

## על המאגר הזה

<div dir="rtl">

המאגר הוא העתק של מערכת אמיתית שפותחה עבור לקוח ונמצאת אצלו בשימוש. הוא מפורסם כפרויקט לדוגמה, והפרטים המזהים של הלקוח שונו:

- **נשאר כמו במקור:** הארכיטקטורה, הקוד, מודל ההרשאות, מערך היומנים, ואופן החישוב וההצגה של הדשבורדים.
- **שונה:** הארגון ותחום הפעילות של הלקוח הוחלפו ברשת חנויות בדויה. היחידות העסקיות, שמות הסעיפים, הכיתובים, המינוח ושמות המשתנים בקוד שונו כך שיתאימו לרשת חנויות.
- **הוסר:** כל נתוני הלקוח, הסודות, מזהי ההתחברות (Client IDs), כתובות המערכות של הלקוח ומסמכי האפיון.

כל הנתונים במאגר בדויים ונוצרים על ידי [`tools/generate-sample-data.js`](tools/generate-sample-data.js). כל דמיון לעסק אמיתי מקרי.

</div>

| Folder | What |
|---|---|
| `server/StoreChain.Dashboards.Api` | .NET 9 Web API: fetches and caches the budget tree, checks permissions, manages users, keeps error and access logs, serves the built client |
| `client` | Angular 21 app (RTL Hebrew, Chart.js via ng2-charts), builds into the server's `wwwroot` |
| `tools` | Sample-data generator |

## Screens

1. **מבט ניהולי מאקרו** (`/macro`): chain-wide income and expenses against the year's pace, cumulative trend with a forecast, income sources (sales, supplier rebates, rent, franchise fees…), utilisation by segment, the branches / kiosks / other-activity breakdown, and a reconciliation check that the segments add up to the totals.
2. **תצוגת סניפים** (`/branches`): totals for the branches, income against expenses per branch, and a card per branch (expense coverage, open purchase orders, badges for overspending or a branch closed for renovation) with sorting.
3. **כרטיס סניף** (`/branches/:key`): one branch's income by product category, expenses by group and account, automatic alerts (accounts over the year's pace, spending without a budget, under-used budgets), and monthly actuals.
4. **ניהול משתמשים** (`/admin/users`) and **יומנים** (`/admin/logs`).

The monthly charts use the API's monthly fields (`Current_Planed_XX`, `Current_Execution_XX`).

## Quick start with Docker

```bash
docker compose up --build
```

Open http://localhost:8080 and sign in with **admin@example.com** in the development sign-in box. The compose file starts PostgreSQL, applies the migrations, loads the sample data and creates that user as a general manager. Add more users with other roles on the users screen.

## Running locally

Requirements: .NET 9 SDK, Node 22+ / npm, PostgreSQL (or only the `db` service: `docker compose up db`).

```bash
# 1. configuration
cp server/StoreChain.Dashboards.Api/appsettings.Development.example.json \
   server/StoreChain.Dashboards.Api/appsettings.Development.json
#    edit the connection string and the JWT key if needed

# 2. server (http://localhost:5072): applies the EF migrations on start-up
cd server/StoreChain.Dashboards.Api
dotnet run --launch-profile http

# 3. client dev server with hot reload (http://localhost:4200, proxies /api to the server)
cd client
npm install
npm start
```

To serve everything from the .NET server instead, run `npx ng build` in `client`. The output goes to `server/StoreChain.Dashboards.Api/wwwroot`.

The development example configuration:
- `BudgetApi:UseSampleData = true`: data is read from `SampleData/budget-tree.tsv` instead of the ERP API.
- `Auth:EnableDevLogin = true`: the login page offers a sign-in by e-mail, for testing without Google or Microsoft.
- `Auth:BootstrapAdmins`: these e-mails are created as general managers on start-up if they do not exist.

## Roles and permissions

| Role | Dashboards | Data | User admin | Refresh cache |
|---|---|---|---|---|
| מנהל כללי (GeneralManager) | all | all | yes, including other general managers | yes |
| כלכלן (FinanceOfficer) | the screens chosen in admin | the branches chosen in admin (none chosen = all branches) | no | yes |
| מנהל סניף (BranchManager) | branches view and/or branch card, as chosen in admin | only the branches chosen in admin (at least one) | no | no |
| מנהל משתמשים (UserManager) | none | none | yes, except general managers | no |

The server enforces all of this. Every request reloads the user's access from the database (cached for 60 seconds, cleared when the user is edited), so a deactivated user is locked out right away. The client guards each route with the same rules.

There is no self-registration. A user signs in with Google or Microsoft, and the e-mail address of that account must match a user that an administrator created.

## The account structure (`budget-structure.json`)

Which accounts make up each branch, kiosk and division, the income-source groups, the expense groups and the income categories (keyword rules on account names) are kept in `budget-structure.json`. The file is reloaded when it changes, so no code change is needed.

| Account | Meaning in the sample data |
|---|---|
| `80` / `90` | Income / expenses roots |
| `800`–`814` / `700`–`714` | Branch income (sales, services, sub-let space) / branch expenses (inventory, salaries, rent…) |
| `838`–`846` / `738`–`746` | Kiosks |
| `828`–`836` / `728`–`736` | Other divisions |
| `880` | Head-office income: supplier rebates, supplier marketing participation, property rent, franchise fees, finance income |
| `300` | Fixed assets (shown separately in the totals) |
| `722`, `724`, `780`, `790` | Operations, head office, administration, finance: not attributed to a unit, shown as "unassigned" under other activity |

- Head-office income can be attributed to branches: list the accounts in a branch's `RebateAccounts` / `MarketingCoopAccounts`. The amounts then count toward the branch's income and leave the "head-office income" row automatically. In the sample data, supplier rebates are attributed to every branch except Ashdod, and supplier marketing participation to none, so both states ("—" = not attributed) are visible.
- The hierarchy is read from `ParentAccountNo`, not from account-number prefixes.
- Amounts are always summed from leaf accounts, because group rows under expenses (`90`) carry negative signs.

## Sample data

```bash
node tools/generate-sample-data.js --check
```

writes `server/StoreChain.Dashboards.Api/SampleData/budget-tree.tsv` in the same tab-separated format as the ERP export. The numbers come from a seeded random generator, so the file is reproducible. `--check` prints how every account is classified by the keyword rules, and income, expenses and net per unit. The data includes a few things for the dashboards to find: a branch whose sales lag the budget (Haifa), unbudgeted flood repairs, a marketing overrun (Petah Tikva), a branch closed for renovation all year (Ashdod), and an annual supplier bonus that arrives at year end.

## Logs (`/admin/logs`)

| Log | What is recorded | Who can see it |
|---|---|---|
| **Error log** (`error_logs`) | Unhandled server exceptions with the stack trace, request, user and trace code; warnings and errors the server logs (for example a failed budget fetch); uncaught errors in the browser | General managers |
| **Access log** (`access_logs`) | Every API request refused with 401/403, sign-ins refused for unregistered users, and navigation the client blocked (for example a branch manager typing `/macro`) | General managers and user managers |

- When the server fails, the user's error message ends with **קוד מעקב** (trace code). Search for that code on the logs screen to find the entry and its stack trace.
- Entries are queued in memory and written in the background, so logging never slows down or breaks a request.
- Retention: errors 90 days, access events 180 days (`LogStore:ErrorRetentionDays`, `LogStore:AccessRetentionDays`).
- Browser error reports are limited per IP address (`LogStore:ClientReportsPerMinute`) and for all users together (`LogStore:ClientReportsPerHourTotal`).

## Configuration

| Key | Meaning |
|---|---|
| `ConnectionStrings:Default` | PostgreSQL (Npgsql format) |
| `BudgetApi:BaseUrl`, `ApiKey`, `TreeNo` | The ERP budget-tree API; the key is sent as `X-Api-Key` |
| `BudgetApi:CacheHours` | How long the budget tree is kept (default 24), in memory and in the `budget_snapshots` table. General managers and finance officers can force a refresh with **↻ רענון נתונים**. If a fetch fails, the previous snapshot is served. |
| `BudgetApi:UseSampleData`, `SampleDataPath` | Read a saved JSON or tab-separated response instead of calling the API |
| `Auth:JwtSigningKey` | Secret of at least 32 bytes used to sign the app's own session token |
| `Auth:GoogleClientId` | OAuth client ID (Web) from Google Cloud Console; add the site's origin to "Authorized JavaScript origins" |
| `Auth:MicrosoftClientId`, `MicrosoftTenant` | App registration in Entra ID, platform "Single-page application", redirect URI `<origin>/auth/redirect`. `MicrosoftTenant` = your tenant ID (only your organization's accounts) or `common`. With `common`, accounts from other organizations are accepted only if the token carries the optional claims `email` and `xms_edov`. |
| `Auth:EnableDevLogin` | Must stay `false` outside development |

In production, set secrets with environment variables (`ConnectionStrings__Default`, `Auth__JwtSigningKey`, `BudgetApi__ApiKey`) or `dotnet user-secrets`, keep `EnableDevLogin` off, and serve over HTTPS.

## Database

EF Core migrations live in `server/StoreChain.Dashboards.Api/Data/Migrations` and are applied on start-up. To add one:

```bash
cd server
dotnet tool restore
dotnet ef migrations add <Name> --project StoreChain.Dashboards.Api -o Data/Migrations
```

Tables: `users`, `budget_snapshots`, `error_logs`, `access_logs`.
