# Install Hasana with Docker Compose

Hasana is one container image plus PostgreSQL 16 or later. The `compose.yaml` at the root of the repository runs both and nothing else: a `hasana` service and a `db` service.

## Before you start

- Docker with the Compose plugin. Use Docker Engine 28 or later: older releases let other machines on the same network reach a port published on `127.0.0.1`.
- A machine that keeps running, and a place to keep backups. See [Back up Hasana](backups.md).
- For people other than you to reach Hasana: a name for it and a reverse proxy that serves it over HTTPS. The `hasana` container speaks plain HTTP on port 8080.

## Start it

1. Copy `compose.yaml` to the server, or clone the repository.
2. Next to it, create a `.env` file that Compose reads:

   ```sh
   POSTGRES_PASSWORD=pick-a-long-password
   HASANA_SECRET_KEY=at-least-32-random-characters
   HASANA_PORT=8080
   ```

   - `POSTGRES_PASSWORD` is the database password. Without it every `docker compose` command for this file stops with an error, and nothing starts. The password is fixed when the `db` volume is first created; changing it later means changing it in PostgreSQL too. An install started before the password was required, with none set, has the password `hasana`: set that to start it, then change it in both places.
   - `HASANA_SECRET_KEY` becomes `Hasana__SecretKey`. Make it at least 32 random characters, for example the output of `openssl rand -base64 32`. It encrypts organisation secrets such as the sign-in provider's client secret, the Asana token, the [Turnstile](#public-forms) secret key and the [Slack](#slack) keys, and the key pair that signs [push messages](#push-messages). Hasana takes none of them, and offers no push, until it is set. Keep it with your backups: without it a stored secret cannot be read.
   - `HASANA_PORT` is the port the host publishes; it defaults to `8080`.
   - `HASANA_BIND` is the address of the server the port is published on. It defaults to `127.0.0.1`, so only the server itself reaches Hasana, such as a reverse proxy that runs on it. `HASANA_BIND=0.0.0.0` publishes the port to every machine that can reach the server, over plain HTTP.
3. Start it:

   ```sh
   docker compose up -d
   ```

   The `hasana` service waits for the `db` service's health check, migrates the database and then serves pages.
4. **Finish setup before others can reach the server.** Setup asks for no proof of who you are: whoever opens a new install first creates its first workspace admin and owns the install. So leave `HASANA_BIND` unset, and do not point a reverse proxy at Hasana, until you have finished it. To reach a remote server from your own computer, open an SSH tunnel with `ssh -L 8080:127.0.0.1:8080 you@your-server`.

   Then open `http://localhost:8080` (or your port). A new install offers the setup page, `/setup`: name your organisation, set the time zone, the work week and the default language, create the first workspace admin (you), and optionally connect a [sign-in provider](sign-in-google-workspace.md). Setup works once.

The image is `ghcr.io/alaa13212/hasana:0`: it tracks the major version, so minor and patch releases arrive when you pull and restart. Moving to a new major version is a deliberate edit of the tag in `compose.yaml`.

## Put it behind HTTPS

Point your reverse proxy at the published port, `127.0.0.1:8080` when the proxy runs on the same server. A proxy on another machine needs `HASANA_BIND` set to an address it can reach; let only the proxy reach that port. Then:

- Set `Hasana__PublicUrl` to the address people open, such as `https://hasana.example.com`. Behind a proxy that ends TLS, requests reach Hasana as `http`, and AI agents' tokens are bound to this address.
- Once `Hasana__PublicUrl` (without it, `Hasana__Email__PublicUrl`) is an `https` address, people can sign in only through that address: every cookie is `Secure`, and a browser drops such a cookie on plain `http`. Have the proxy send HSTS (`Strict-Transport-Security`), so browsers never try plain `http`.
- With the address set, Hasana answers only requests whose `Host` header names that address's host, that of `Hasana__Email__PublicUrl` when it is set too, or `localhost`, `127.0.0.1` or `[::1]`, and refuses others with `400 Bad Request`. Have the proxy pass the `Host` header on (nginx: `proxy_set_header Host $host;`, since it sends the upstream's name unless set).
- A health check or another container that calls Hasana by another name, such as `hasana:8080` or an IP address, is refused too. To allow more names, set `AllowedHosts` to every host Hasana should answer, without ports and separated by semicolons, such as `hasana.example.com;hasana;localhost`: it replaces the whole list, so keep the public name in it. `*` allows any.
- A proxy must pass `/mcp`, `/oauth/` and `/.well-known/` along with everything else, keep the `Authorization` header and not buffer responses on `/mcp`. It must also let large requests through: up to 25 MB, and more for attachments when your attachment size limit is higher (nginx: `client_max_body_size`, 1 MB unless set).
- Only on an `https` address can Hasana open without a connection, because browsers allow that nowhere else (except on `localhost`).
- Add these variables under `environment:` of the `hasana` service in `compose.yaml`.

### Name the proxy

A form that is open to anyone takes 20 requests an hour from one internet connection. To tell connections apart behind a proxy, Hasana has to know which proxy to believe:

- Set `Hasana__TrustedProxies` on the `hasana` service to the address its requests come from, as Hasana sees it, such as `172.18.0.5`. Give several addresses or ranges with commas between them, such as `172.18.0.0/16, 10.0.0.4`. Host names do not work. With several proxies in a row, name them all.
- For a proxy in the same Compose project, give the range of its network: `docker network inspect <network>` shows it as `Subnet`. For a proxy on the host itself, requests usually come from the `Gateway` address shown there.
- Have the proxy send `X-Forwarded-For` with the visitor's address. Caddy and Traefik do so by themselves; nginx needs `proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;`.
- Let nobody reach Hasana around the proxy: whoever connects from a trusted address can claim any visitor's address. With a proxy on the host, leave `HASANA_BIND` unset, so the port is published to the host alone.

Without this setting Hasana ignores `X-Forwarded-For`, so no visitor can pretend to be someone else, but everyone behind the proxy counts as one connection: all visitors together can then send only 20 requests an hour through such forms, and share 120 reads a minute: each opening of a form is one read, and each sending another. These limits do not count people who are signed in.

Someone who is signed in, together with the agents that act for them, sends the same form at most 60 times an hour, whatever connection they use. A form filled in on a task that exists does not count.

Do not set `ASPNETCORE_FORWARDEDHEADERS_ENABLED` to `true`: it would believe `X-Forwarded-For` from anyone, whatever `Hasana__TrustedProxies` says, so Hasana refuses to start with it.

Hasana keeps the address of a connection that sent such a form for one day, for this limit alone, and neither shows nor logs it. Your proxy keeps logs of its own.

## Configure it

Every setting is an environment variable on the `hasana` service. The [README](../README.md#run-it) lists them all with their defaults: the role of the container, email, Redis, ClamAV malware scanning, upload limits and [file storage](../README.md#file-storage) (local disk, S3-compatible or Azure Blob).

Workspace admins can make the server call internal addresses. The sign-in provider and the GitHub server they enter may be on your own network, so Hasana calls whatever address they give, and the token and user info addresses the provider names. If a workspace admin should not reach a service this way, block it from the container with your firewall.

Files attached in Asana and the photos of its users are downloaded straight from their public addresses, never through an outbound proxy such as one set in `HTTPS_PROXY`. An install that reaches the internet only through such a proxy cannot crawl them: the crawl fails at the first attached file or, when there is none, finishes without the photos. Let the `hasana` container (with [separate workers](#bigger-installs), the worker containers) make HTTPS connections, on port 443, itself while you [move from Asana](moving-from-asana.md).

The pictures people have at the sign-in provider are downloaded the same way: only over HTTPS from a public address, and never through such a proxy. A picture that cannot be reached is left out, and signing in goes on without it.

Email is off until you set `Hasana__Email__SmtpHost`, `Hasana__Email__From` and `Hasana__Email__PublicUrl`. Without it invites are links you copy and send yourself, and a workspace admin copies a password reset link from the menu next to a person's name on **People** and passes it on. A person who thinks someone else is in their account changes their password under **Change password** in the settings, or resets it when they forgot it: either signs their other browsers out within 30 minutes, and disconnects their agents and stops push messages in those browsers at once. Adding or removing an authenticator code does the same.

## Push messages

Each person can have Hasana send the notices of their Inbox to a phone or a computer, from the line in the Inbox or **Notice channels** in the settings. An install needs four things for it:

- **HTTPS.** Browsers allow push only on an `https` address. See [Put it behind HTTPS](#put-it-behind-https).
- **Its address.** Set `Hasana__PublicUrl` to that `https` address, on the worker containers too: each message tells the push service whom to contact about it, which is that address (without it, `Hasana__Email__PublicUrl`). While neither is an `https` address, Hasana offers no push and sends none. It reads the address as it sends, so a device that has push on needs nothing turned on again once it is set.
- **A way out to the push services.** Messages go through the service of each browser's maker, encrypted so that only the person's device can read them. Let the `hasana` container (with [separate workers](#bigger-installs), the worker containers) make HTTPS connections, on port 443, to:

  | Host | Browsers |
  | --- | --- |
  | `fcm.googleapis.com` | Chrome and most browsers built on it |
  | `*.push.services.mozilla.com` | Firefox |
  | `*.push.apple.com` | Safari, and every browser on iPhone and iPad |
  | `*.notify.windows.com` | Edge |

  Hasana sends to no other host. For a browser that uses another service, add its host to `Hasana__Push__Hosts`, with commas between several; `*.` at the start stands for every name below it.
- **The key pair.** Hasana makes its own the first time someone opens Hasana, and keeps it in the database encrypted with `Hasana__SecretKey`. There is nothing to create, but [keep both](backups.md): a device takes messages only from the key pair it was turned on with.

A notice waits a minute before it goes; the reminder of the Daily routine goes at once. Notices of one Inbox group, or of the Due dates one change moved, go as one message with a count and no task names, once a minute passes without another and at most 5 minutes after the first.

When a push service cannot be reached, Hasana retries a message for up to an hour and then drops it; the notice stays in the Inbox. The reminder of the Daily routine is retried only until the deadline and is never in the Inbox.

Push to a browser stops when its person has not opened Hasana there for 3 days, and at once when the sign-in provider or Hasana no longer honours their session at a re-check. It starts again when they next open Hasana there, signed in; what came meanwhile is in the Inbox. One person can have push on for 20 devices: turning it on for one more ends it on the one they used longest ago.

## Slack

Hasana can send people the notices of their Inbox as messages in Slack, each to the person alone. It writes in a channel only when a workspace admin sets up [Daily checks](#daily-checks). A workspace admin connects one Slack workspace, and each person who wants the messages then links their own Slack account. An email never links anybody: for Daily checks alone it [suggests whose an account is](#people-who-did-not-link-slack), and a workspace admin decides.

It needs:

- **HTTPS and the install's address.** Slack sends people back only to an `https` address. Set `Hasana__PublicUrl` to it, on the worker containers too, because each message links to Hasana: to its Inbox item, or for the reminder of the Daily routine to where its first step is done. While neither it nor `Hasana__Email__PublicUrl` is an `https` address, nobody can connect or link Slack and no message goes there.
- **`Hasana__SecretKey`**, which encrypts the Slack keys. If it is lost or changed, messages stop until an admin pastes the keys again.
- **A way out to Slack.** Let every `hasana` container make HTTPS connections, on port 443, to `slack.com`. Slack does not need to reach your server; only people's browsers do.

To connect it:

1. In Hasana, open **Slack** in the settings and choose **Create the app in Slack**. Slack opens with a manifest that holds your install's address and lets the app do two things: write messages and sign people in. If Slack opens without it, choose **From a manifest** there and paste the one the page shows.
2. In Slack, install the app to your Slack workspace. Use an account that will last, such as one your admins share for such apps: Slack may stop the app when the person who installed it leaves. Add a second person under **Collaborators**, so that the app never has a single owner. A workspace that approves its apps asks one of its admins first.
3. Copy the **Bot User OAuth Token** from **OAuth & Permissions**, and the **Client ID** and **Client Secret** from **Basic Information**, into the page in Hasana. They are stored encrypted and never shown again.
4. Tell people to open **Notice channels** in the settings, choose **Connect Slack** and sign in once.

If you move the install to another address, change the redirect URL of the app in Slack, under **OAuth & Permissions**, to the new address with `/notice-channels` after it.

Hasana sends a person about one message a second, and waits as long as Slack asks it to. When Slack cannot be reached, it retries a message for up to an hour and then drops it; the notice stays in the Inbox. The reminder of the Daily routine is retried only until the deadline and is never in the Inbox. When Slack refuses the bot token, Hasana stops sending, tells workspace admins in the Activity of their Inbox and shows the reason on the **Slack** page. Paste a new token of the same Slack workspace there: every link stays, and nothing missed meanwhile is sent. A token of another Slack workspace deletes every link, as **Disconnect Slack** does, and with them every Daily check and what admins said of whose an account is.

### Daily checks

A Daily check posts a report in one Slack channel on every Working day, at a time and in a language you choose. It lists the members of the channel with how many open tasks each has, how many of those are overdue, whether at least one is due today or later, and whether the person posted in the channel that day. Daily checks are off until a workspace admin turns them on, on the **Slack** page:

1. Turn on **Post daily checks**. The page then lists the permissions the app needs: `chat:write` to write messages, which the app has from the start, `channels:read` to see public channels and their members, `groups:read` for the private channels it is invited to, `channels:history` and `groups:history` to see who posted in either, `users:read` for people's names and statuses and to tell bots from people, and `users:read.email` to suggest whose an account is. Without the last one the reports work, but nothing is suggested.
2. In Slack, open the app's page and add those under **OAuth & Permissions**, **Bot Token Scopes**. An app made from the manifest while Daily checks are on has them already.
3. Install the app to the workspace again from the same page. If Slack gives you a new bot token, paste it on the **Slack** page in Hasana.
4. In each channel, write `/invite @Hasana`. The app posts only where it is a member.
5. Back in Hasana, choose **Check again**, which asks Slack whether a permission is still missing, then **New daily check**.

Hasana looks at the messages posted in the channel since the start of the day, in the organisation's time zone, to see who posted. It reads only who posted each message, when and of what kind, and never stores or logs what it says. Any message in the channel itself counts, a file or a picture too. Replies in threads, Slack's own lines and messages of bots and apps do not.

For each check you choose what has the report mention a person: no daily update (on at first), no future due date, or overdue tasks. One line above the table mentions each of them once. When nobody has a chosen reason, a line of praise stands there; with no reason chosen, the table comes alone. Someone Hasana does not know can be mentioned only for a missing update.

The figures count every open task assigned to a person, **private tasks included**, and everyone in the channel sees them. The names of tasks, projects and teams never appear. Someone Hasana knows by their linked Slack account, or because a workspace admin said whose the account is, appears under their name in Hasana; anyone else under their name in Slack, or their Slack ID when Slack does not tell the name, with dashes for the task figures.

The pencil beside a check also sets whom and when it skips:

- **People left out** are never in its report, even after they leave the channel and come back.
- **Leave emoji** keep out whoever has one of them in their Slack status when the report is made. A new check has the two that Slack offers for "Vacationing" and "Out sick", `:palm_tree:` and `:face_with_thermometer:`. Hasana compares only the emoji, by its name in Slack, and not the words beside it.
- **Skip dates** have no report, such as public holidays, which Hasana does not know. A date that has passed leaves the list by itself.

The report does not say who was skipped, and none is posted on a day when everybody is.

A report goes out once a day. When Slack cannot be reached, Hasana tries again until the day ends and then drops the report. When Hasana is stopped while a message is on its way and cannot tell whether it arrived, it does not send that message again, and the **Slack** page shows that the report failed. When Slack refuses one channel, for example because the app was removed from it, the other channels and the messages to people go on, and nothing missed is posted later.

When a check cannot run because of something done in Slack (the app was removed from the channel, a permission is missing, the channel was archived or deleted, or only some may post there), Hasana tells every workspace admin once, in the Activity of their Inbox. The **Slack** page says why and what to do. Hasana tries again on each Working day. To check at once after the repair, open the check with the pencil and save it, which looks without posting. When only some may post in the channel, or Slack refuses for another reason, a save may not be able to tell, and the next report shows whether the repair worked. Slack not answering is no such failure and tells nobody. When Slack refuses the bot token, only the notice about the connection comes.

Turning Slack messages off in **Organisation settings** stops the reports too.

#### People who did not link Slack

Under **People in Slack**, the **Slack** page lists the members of the channels whom Hasana does not recognise. A workspace admin chooses who each one is, and from the next report on their tasks are counted. When an account has the email of an active person in Hasana, the page suggests that person. An email only makes a suggestion: nothing changes until an admin accepts it, one at a time or all at once.

This serves the reports only. It sends nobody a personal message, and the person's own settings still say that Slack is not linked. When people link Slack themselves, their own link takes its place. It ends too when the person is deactivated, when Slack is disconnected and when another Slack workspace is connected.

### What Slack keeps

A message holds the sentence of the Inbox row, a link and up to the first 150 or so letters of what was written; the reminder of the Daily routine holds the steps left, how many rows of the Inbox are New and a link. Slack stores it on its servers for as long as your Slack workspace keeps messages, and whoever may export direct messages from that workspace can read it. Hasana does not change or delete a message once it is sent, not even when the task or the comment is deleted, the person is deactivated or Slack is disconnected.

So a task that not everyone in Hasana may read appears as "a private task" with none of its text, and private projects, portfolios, goals and forms, and any Asana project, without their names. A workspace admin can allow the names and text of private work under **Organisation settings**; the change is listed there. The names of the people who act always appear.

Slack also keeps every report of a Daily check, with its figures, for as long as it keeps the messages of that channel. Hasana does not change or delete a report once it is posted, and keeps no figures itself.

When a person links their account, Slack tells Hasana only which account signed in and in which Slack workspace. Hasana keeps those two and deletes the link when the person unlinks or is deactivated, or when Slack is disconnected. For Daily checks, Hasana also asks Slack for the channels, their members, the members' names, emails and statuses, and the channel's messages of the day. It reads the statuses only to skip people on leave as a report is made. It keeps the id and name of each channel with a check, of each person left out of one and of each account an admin chose a person for, and the ids of accounts already listed only while a long report is being posted. It neither stores nor logs the emails, the statuses, the messages or who posted them.

## Public forms

A form open to anyone with its link has Hasana's own checks against robots. A workspace admin can add the check of [Cloudflare Turnstile](https://www.cloudflare.com/products/turnstile/) to every such form:

1. In the Cloudflare dashboard, under **Turnstile**, add a widget for the host name of your install. Copy its site key and secret key.
2. In Hasana, open **Organisation settings** and enter both under **Check for robots on public forms**. The secret key is stored encrypted, so `Hasana__SecretKey` must be set. Do it at the address visitors use: saving asks Cloudflare about the secret key from the server and tries the site key in your browser, and refuses keys Cloudflare rejects. When Cloudflare cannot be reached, or does not pass your browser, the keys are saved unchecked and the page says so.

Let the `hasana` container (with [separate workers](#bigger-installs), the web containers) make HTTPS connections, on port 443, to `challenges.cloudflare.com`. The browsers of the people who fill in the forms connect to the same host. Without keys, neither does.

While Hasana or the visitor's browser cannot reach Cloudflare, nobody without an account can send a form; the page says so and keeps what they typed. If Cloudflare comes to refuse the secret key, workspace admins get a notice in the Activity of their Inbox. Hasana is not told of a site key that stops working later, such as after the widget is deleted or its host names change; visitors then read that the check is out of reach, so open a public form after you change the widget. If an outage lasts, remove the keys to take forms again with Hasana's own checks alone.

People without an account can add files to a form only on an install with [malware scanning](../README.md#malware-scanning): up to 10 files a form, each at most 25 MB or the attachment size limit if that is lower. Without it they add links.

## Upgrade

1. [Back up](backups.md) the database, then the files.
2. `docker compose pull && docker compose up -d`.

Migrations run when the container starts. Of several containers that start together, one migrates under a PostgreSQL lock while the others wait. The same step turns PostgreSQL's JIT compilation off for Hasana's role in Hasana's database, because it slows large workspaces down. Behind a connection pooler this takes effect as the pooler opens new connections, so reconnect the pooler once after the first start. To keep JIT on, run `ALTER ROLE <role> IN DATABASE <database> SET jit = on`; Hasana leaves a saved setting alone.

To migrate on your own schedule, set `Hasana__MigrateOnStart=false` and run `docker compose run --rm hasana migrate` before the upgrade; it applies pending migrations and exits. With automatic migration off, a container still refuses to start on a schema newer than it knows.

**There is no downgrade.** A container older than the database's schema stops with "The database schema is newer than this Hasana release" and changes nothing. To go back, restore the backup you took before upgrading, then run the older image.

## When nobody can sign in

If the sign-in provider fails and nobody can sign in, print a one-time link on the server:

```sh
docker compose run --rm hasana admin-link you@example.com https://hasana.example.com/
```

The link signs in the workspace admin with that email (the first workspace admin when you give none) and works once, within an hour. Without the address it prints a path to open on your Hasana address.

The link also helps a workspace admin who lost their authenticator app: signed in with it, they remove their authenticator code under **Authenticator code** in the settings without entering one.

After 10 wrong passwords in a row for one email, Hasana refuses every password for that email, the right one too, until a minute after the last wrong password it checked; tries it refuses do not make the wait longer. If someone keeps guessing at a workspace admin's email so that the admin never gets their turn, the admin can sign in with this link, or reset the password, by email when email is set up or with a link that another workspace admin copies from **People**.

When teams come from the provider's groups (**Team source**), a workspace admin with a Hasana password can also sign in with it on the sign-in page, under **Organisation sign-in not working?**, while the provider does not answer, is no longer at its issuer address, answers there or at its token address with a redirect, gives no token address or one that is not https, or refuses the client ID or secret Hasana holds, or while Hasana cannot read that secret because `Hasana__SecretKey` changed. The session ends within 30 minutes of the provider working again. Hasana cannot tell that a group is mapped wrongly, so use the link then.

If the groups left nobody a workspace admin, `admin-link` with the email of an active person makes that person a workspace admin, says so, and prints their link. Signed in with it, choose **Manage teams in Hasana** under **Team source** at once. While the groups are the source, the role goes again as soon as Hasana checks any session or agent that person has through the provider, which happens within 30 minutes, and also at their next sign-in through the provider. Then correct the group mappings before you switch back to the groups.

## Bigger installs

The same image can run as web containers and worker containers (`Hasana__Role` set to `web` or `worker`; the default `all` does both). Jobs queue in PostgreSQL, so no broker is needed. Set `Hasana__Redis` when you run more than one web container or a separate worker, so live updates reach everyone, and use S3 or Azure Blob storage or a shared folder for files. Web and worker containers must share the same storage and email settings.
