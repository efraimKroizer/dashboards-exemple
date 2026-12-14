# רשת לדוגמה · מערכת דשבורדים

A sample budget-dashboard system for a retail chain with several branches: a .NET 9 Web API and an Angular 21 client (RTL Hebrew).

| Folder | What |
|---|---|
| `server/StoreChain.Dashboards.Api` | .NET 9 Web API; serves the built client from `wwwroot` |
| `client` | Angular 21 app, builds into the server's `wwwroot` |

## Running locally

Requirements: .NET 9 SDK, Node 22+ / npm.

```bash
# server (http://localhost:5072)
cd server/StoreChain.Dashboards.Api
dotnet run --launch-profile http

# client dev server with hot reload (http://localhost:4200, proxies /api to the server)
cd client
npm install
npm start
```

To serve everything from the .NET server instead, run `npx ng build` in `client`.
