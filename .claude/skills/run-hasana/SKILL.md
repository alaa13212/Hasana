---
name: run-hasana
description: Launch Hasana locally and drive it in a browser. Use when asked to run, start, smoke-test or screenshot the app, or to confirm a change works in the real app rather than in tests.
---

# Run Hasana

Hasana is a Blazor WebAssembly app served by `src/Hasana.Server`, backed by PostgreSQL 16. A run is done when every page the change touches has been driven in the browser and screenshotted, and the app and database are torn down.

## 1. Build and start

```sh
dotnet build Hasana.slnx -v q
sh scripts/run-local.sh start
sh scripts/run-local.sh seed
```

`start` puts a throwaway PostgreSQL container on this checkout's database port, launches the app and returns once it answers, then prints the URL, app port, database port and container name. `sh scripts/run-local.sh info` prints them again, and whether the app is running, without changing anything. Read the URL from the `start` or `info` output and use it wherever this skill says `<url>`; never assume a port, and never swap its host for plain `localhost`: browsers share one host's cookies across ports, so another checkout's sign-in would sign this run out. `seed` sets up two people, a team, and a project with tasks in English and in Arabic, and prints how to sign in; leave it out to see the first-run `/setup` page.

- In PowerShell, which has no `sh`, write `& "C:\Program Files\Git\bin\sh.exe" scripts/run-local.sh start`.
- Run the script as it is, in a command of its own: the owner has approved it, and any other Docker command can stop you at a prompt nobody is watching.
- Each checkout has its own app port (7000-7999), database port (17000-17999) and `hasana-run-pg-<checksum>` container, derived from its path and the same on every run, so checkouts run side by side. Never remove another checkout's container or kill its process by hand, because that destroys another agent's run. `start` refuses with a clear message when a port is held by another program; set `HASANA_RUN_SLOT` to a number from 0 to 999 once: it is remembered for this checkout, so `seed`, `info` and `stop` use the same slot until you set it to another number. Leading zeros are dropped. `start`, `seed` and `stop` still refuse, naming the owning checkout, when the old shared `hasana-run-pg` run left from before belongs to another checkout.
- After changing code, run `stop`, build, and `start` again, since the running app locks its files.

## 2. Drive it

Open `<url>` in the browser preview tools.

- **First run**, without `seed`, lands on `/setup`. Fill organisation name, your name, email and a password of 14+ characters, then submit; you are signed in as workspace admin. Submitting it empty is a quick check of validation.
- **Pages**: the sidebar menu lists every page the signed-in person may open. Navigate by URL path (`/teams`, `/organisation-settings`, …) rather than clicking sidebar links: at narrow viewports the sidebar collapses and clicks time out.
- **Renders are async**: after an action, wait a second or two (or `wait_for` a selector such as `main h1`) before reading or screenshotting, or you capture the pre-update state.
- **Form fields**: target them by label (`internal:label="Team name"i`) or by id (`#invite-email`); native `<select>`s take the `select` action by option label.
- **A second person**: sign in as the seeded member in a new tab on the `incognito` profile, alongside the admin tab. To add more people, `/invites` shows each invite's link on the page, because no SMTP is configured.
- **Screenshots**: take them with `preview_snapshot` and `save: true` only, then read the saved file when you need to look at it. `includeImage` adds the page's whole text to your context each time.
- **Arabic / RTL**: settings menu (⋮) → Language → العربية. The page reloads into right-to-left layout.

The console logs a 404 for `_framework/dotnet-browser-tools/hot-reload-settings.json` on every load in Development; it is harmless.

## 3. Tear down

Close the preview tabs you opened, then run `sh scripts/run-local.sh stop`.
