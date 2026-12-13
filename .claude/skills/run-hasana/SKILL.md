---
name: run-hasana
description: Launch Hasana locally and drive it in a browser. Use when asked to run, start, smoke-test or screenshot the app, or to confirm a change works in the real app rather than in tests.
---

# Run Hasana

Hasana is a Blazor WebAssembly app served by `src/Hasana.Server`, backed by PostgreSQL 16. A run is done when every page the change touches has been driven in the browser and screenshotted, and the app and database are torn down.

## 1. Start a throwaway database

Port 5432 is often held by another project's PostgreSQL, so run a dedicated container on 55432. A fresh container also guarantees the first-run setup page.

```sh
docker run -d --name hasana-run-pg -e POSTGRES_DB=hasana -e POSTGRES_USER=hasana -e POSTGRES_PASSWORD=hasana -p 55432:5432 postgres:16
```

## 2. Build and launch

```sh
dotnet build Hasana.slnx -v q
ConnectionStrings__Hasana="Host=localhost;Port=55432;Database=hasana;Username=hasana;Password=hasana" \
Hasana__SecretKey="dev-secret-key-0123456789abcdefghijklmnop" \
ASPNETCORE_ENVIRONMENT=Development \
dotnet run --no-build --project src/Hasana.Server --launch-profile http
```

Run the launch in the background. It is up when the log says `Now listening on: http://localhost:5218`; migrations apply on start. `Hasana__SecretKey` (32+ characters) is required for the sign-in provider page to save anything.

## 3. Drive it

Open `http://localhost:5218` in the browser preview tools.

- **First run** lands on `/setup`. Fill organisation name, your name, email and a password of 14+ characters, then submit; you are signed in as workspace admin. Submitting it empty is a quick check of validation.
- **Pages**: the sidebar menu lists every page the signed-in person may open. Navigate by URL path (`/teams`, `/organisation-settings`, …) rather than clicking sidebar links: at narrow viewports the sidebar collapses and clicks time out.
- **Renders are async**: after an action, wait a second or two (or `wait_for` a selector such as `main h1`) before reading or screenshotting, or you capture the pre-update state.
- **Form fields**: target them by label (`internal:label="Team name"i`) or by id (`#invite-email`); native `<select>`s take the `select` action by option label.
- **A second person**: with no SMTP configured, `/invites` shows the invite link on the page. Open it in a new tab on the `incognito` profile to accept it and act as a non-admin alongside the admin tab.
- **Arabic / RTL**: settings menu (⋮) → Language → العربية. The page reloads into right-to-left layout.

The console logs a 404 for `_framework/dotnet-browser-tools/hot-reload-settings.json` on every load in Development; it is harmless.

## 4. Tear down

Close the preview tabs you opened, stop the background `dotnet run` by its task id, then:

```sh
docker rm -f hasana-run-pg
```
