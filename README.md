# Hasana

An open-source, self-hosted work manager with Reviews and team-based assignment.

Hasana is in early development and has no stable release yet.

## Run it

Hasana is one container image plus PostgreSQL 16 or later. With Docker:

```sh
POSTGRES_PASSWORD=change-me docker compose up
```

Then open http://localhost:8080 (set `HASANA_PORT` to use another port). Migrations run on start; a container that finds a database schema newer than it knows refuses to start.

Install configuration is set in the environment:

| Variable | Default | Meaning |
|---|---|---|
| `ConnectionStrings__Hasana` | none | The PostgreSQL connection string. |
| `Hasana__Role` | `all` | `all` serves pages and runs background jobs; `web` runs no jobs; `worker` serves no pages. Background jobs queue in PostgreSQL, so a large install can run the same image as web and worker containers with no broker. |
| `Hasana__Redis` | none | A Redis address such as `redis:6379`. Live updates reach people on the container they are connected to; set it when you run several web containers so a change made on one reaches people on the others. Optional: one container needs only PostgreSQL. |
| `Hasana__MigrateOnStart` | `true` | `false` stops migrating on start, so you migrate on your own schedule with `docker compose run --rm hasana migrate`, which applies pending migrations and exits. |
| `Hasana__AttachmentsPath` | `/var/lib/hasana/attachments` in the image | The folder attached files are kept in; `docker compose` keeps it in the `attachments` volume. Web and worker containers must share it. Back it up with the database, the database first. |
| `Hasana__UploadCeilingMegabytes` | `100` | The largest attachment size limit, in megabytes, any organisation setting may allow. Lowering it lowers a larger limit with it. |
| `Hasana__Email__SmtpHost` | none | The SMTP server that sends invites and password reset links. Without it Hasana sends no email: invites are copied links and passwords cannot be reset by email. |
| `Hasana__Email__SmtpPort` | `587` | The SMTP server's port. |
| `Hasana__Email__ShouldUseTls` | `true` | `false` sends email to the SMTP server unencrypted. |
| `Hasana__Email__SmtpUsername`, `Hasana__Email__SmtpPassword` | none | The SMTP sign-in, when the server needs one. |
| `Hasana__Email__From` | none | The address emails come from; needed with an SMTP host. |
| `Hasana__Email__PublicUrl` | none | The address people open Hasana at, such as `https://hasana.example.com/`, which links in emails start with; needed with an SMTP host. |
| `Hasana__PublicUrl` | `Hasana__Email__PublicUrl`, else the address of each request | The address people and agents open Hasana at, such as `https://hasana.example.com`. Agents' tokens are bound to it. Set it behind a reverse proxy that terminates TLS, where requests would otherwise read as `http`. |
| `Hasana__SecretKey` | none | At least 32 random characters, such as the output of `openssl rand -base64 32`. It encrypts organisation secrets such as the sign-in provider's client secret, so a sign-in provider can be connected only once it is set. Keep it with your database backups: without it, a stored secret cannot be read. |

If the sign-in provider fails and nobody can sign in, `docker compose run --rm hasana admin-link [email] [address]` prints a one-time link that signs in the workspace admin with that email, or the first workspace admin. Give your Hasana address, such as `https://hasana.example.com/`, to print the whole link; without it, open the printed path on your Hasana address. The link works within an hour.

## Connect an AI agent

Give an MCP client the address `https://your-hasana/mcp`, also shown under **Connected agents** in the account menu. The client opens Hasana in your browser, where you allow it to read, or to read and change, as you. A reverse proxy must pass `/mcp`, `/oauth/` and `/.well-known/` through to Hasana along with everything else, keep the `Authorization` header and not buffer responses on `/mcp`. Registering a client is open, as MCP clients expect, and Hasana does not limit the rate of requests itself; limit `/oauth/register` at the proxy if Hasana is reachable from the internet.

## Develop

Needs the .NET 11 SDK and Docker (tests run PostgreSQL 16 in Testcontainers).

```sh
dotnet tool restore
dotnet build Hasana.slnx
dotnet test
```

`lefthook install` runs the checks of CI on the whole solution: the build, whitespace and the script checks before each commit, and the full format check, inspectcode, the tests and the leak guard before each push. The commit hook first rewrites CRLF line endings as LF. Code follows [CODE_STANDARDS.md](CODE_STANDARDS.md).

On a pull request, CI checks only the projects the changes can break: the changed ones and those that reference them (`scripts/affected-projects.sh`). After each merge it checks everything on `development`.

## Releases

Pull requests merge to `development`. A release happens when `development` is merged into `master` by a pull request: a `vX.Y.Z` tag, the `ghcr.io/alaa13212/hasana` image tagged `X.Y.Z`, `X.Y` and `X`, and a GitHub release with generated notes. It bumps the patch; label that pull request `semver:minor` or `semver:major` to bump more. Until `v1.0.0` is tagged by hand, a major bump becomes a minor one.

## Contributing

Until the first stable release we are not accepting pull requests. To suggest a change, open an issue instead:

- **Bug report:** what you did, what you expected, and what happened.
- **Feature request:** the problem you want solved and how you work around it today.

Pull requests will open once Hasana is stable; the contributing guide will say how.
