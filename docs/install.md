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

   - `POSTGRES_PASSWORD` is the database password. Without it `compose.yaml` falls back to `hasana`, so set it before the database holds anything. The password is fixed when the `db` volume is first created; changing it later means changing it in PostgreSQL too.
   - `HASANA_SECRET_KEY` becomes `Hasana__SecretKey`. Make it at least 32 random characters, for example the output of `openssl rand -base64 32`. It encrypts organisation secrets such as the sign-in provider's client secret, the Asana token and the [Turnstile](#public-forms) secret key, and the key pair that signs [push messages](#push-messages). Hasana takes none of them, and offers no push, until it is set. Keep it with your backups: without it a stored secret cannot be read.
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
- Add these variables under `environment:` of the `hasana` service in `compose.yaml`.

### Name the proxy

A form that is open to anyone takes 20 requests an hour from one internet connection. To tell connections apart behind a proxy, Hasana has to know which proxy to believe:

- Set `Hasana__TrustedProxies` on the `hasana` service to the address its requests come from, as Hasana sees it, such as `172.18.0.5`. Give several addresses or ranges with commas between them, such as `172.18.0.0/16, 10.0.0.4`. Host names do not work. With several proxies in a row, name them all.
- For a proxy in the same Compose project, give the range of its network: `docker network inspect <network>` shows it as `Subnet`. For a proxy on the host itself, requests usually come from the `Gateway` address shown there.
- Have the proxy send `X-Forwarded-For` with the visitor's address. Caddy and Traefik do so by themselves; nginx needs `proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;`.
- Let nobody reach Hasana around the proxy: whoever connects from a trusted address can claim any visitor's address. With a proxy on the host, leave `HASANA_BIND` unset, so the port is published to the host alone.

Without this setting Hasana ignores `X-Forwarded-For`, so no visitor can pretend to be someone else, but everyone behind the proxy counts as one connection: all visitors together can then send only 20 requests an hour through such forms, and share 120 reads a minute: each opening of a form is one read, and each sending another. People who are signed in are never limited.

Do not set `ASPNETCORE_FORWARDEDHEADERS_ENABLED` to `true`: it would believe `X-Forwarded-For` from anyone, whatever `Hasana__TrustedProxies` says, so Hasana refuses to start with it.

Hasana keeps the address of a connection that sent such a form for one day, for this limit alone, and neither shows nor logs it. Your proxy keeps logs of its own.

## Configure it

Every setting is an environment variable on the `hasana` service. The [README](../README.md#run-it) lists them all with their defaults: the role of the container, email, Redis, ClamAV malware scanning, upload limits and [file storage](../README.md#file-storage) (local disk, S3-compatible or Azure Blob).

Email is off until you set `Hasana__Email__SmtpHost`, `Hasana__Email__From` and `Hasana__Email__PublicUrl`. Without it invites are links you copy and send yourself, and passwords cannot be reset by email. A person who thinks someone else is in their account resets their password: it signs their other browsers out within 30 minutes, and disconnects their agents and stops push messages in those browsers at once. Adding or removing an authenticator code does the same.

## Push messages

Each person can have Hasana send the notices of their Inbox to a phone or a computer, from the line in the Inbox or **Push messages** in the account menu. An install needs four things for it:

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

A notice waits a minute before it goes. Notices of one Inbox group, or of the Due dates one change moved, go as one message with a count and no task names, once a minute passes without another and at most 5 minutes after the first.

When a push service cannot be reached, Hasana retries a message for up to an hour and then drops it; the notice stays in the Inbox.

Push to a browser stops when its person has not opened Hasana there for 3 days, and at once when the sign-in provider or Hasana no longer honours their session at a re-check. It starts again when they next open Hasana there, signed in; what came meanwhile is in the Inbox. One person can have push on for 20 devices: turning it on for one more ends it on the one they used longest ago.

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

Migrations run when the container starts. Of several containers that start together, one migrates under a PostgreSQL lock while the others wait.

To migrate on your own schedule, set `Hasana__MigrateOnStart=false` and run `docker compose run --rm hasana migrate` before the upgrade; it applies pending migrations and exits. With automatic migration off, a container still refuses to start on a schema newer than it knows.

**There is no downgrade.** A container older than the database's schema stops with "The database schema is newer than this Hasana release" and changes nothing. To go back, restore the backup you took before upgrading, then run the older image.

## When nobody can sign in

If the sign-in provider fails and nobody can sign in, print a one-time link on the server:

```sh
docker compose run --rm hasana admin-link you@example.com https://hasana.example.com/
```

The link signs in the workspace admin with that email (the first workspace admin when you give none) and works once, within an hour. Without the address it prints a path to open on your Hasana address.

After 10 wrong passwords in a row for one email, Hasana refuses every password for that email, the right one too, until a minute after the last wrong password it checked; tries it refuses do not make the wait longer. If someone keeps guessing at a workspace admin's email so that the admin never gets their turn, the admin can sign in with this link, or reset the password by email when email is set up.

When teams come from the provider's groups (**Team source**), a workspace admin with a Hasana password can also sign in with it on the sign-in page, under **Organisation sign-in not working?**, while the provider does not answer, is no longer at its issuer address, or refuses the client ID or secret Hasana holds, or while Hasana cannot read that secret because `Hasana__SecretKey` changed. The session ends within 30 minutes of the provider working again. Hasana cannot tell that a group is mapped wrongly, so use the link then.

## Bigger installs

The same image can run as web containers and worker containers (`Hasana__Role` set to `web` or `worker`; the default `all` does both). Jobs queue in PostgreSQL, so no broker is needed. Set `Hasana__Redis` when you run more than one web container or a separate worker, so live updates reach everyone, and use S3 or Azure Blob storage or a shared folder for files. Web and worker containers must share the same storage settings.
