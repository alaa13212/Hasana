# Hasana

An open-source, self-hosted work manager with Reviews and team-based assignment.

Hasana is in early development and has no stable release yet.

## Run it

Hasana is one container image plus PostgreSQL 16 or later. With Docker, choose a database password, keep it in a `.env` file next to `compose.yaml` and start both:

```sh
echo "POSTGRES_PASSWORD=change-me" >> .env
docker compose up
```

Without `POSTGRES_PASSWORD` every `docker compose` command here refuses to run. Then open http://localhost:8080 (set `HASANA_PORT` to use another port) and finish setup before others can reach the server: the first visitor creates the first workspace admin. The port is published to the server itself only; `HASANA_BIND=0.0.0.0` publishes it to every machine that can reach the server. Migrations run on start; a container that finds a database schema newer than it knows refuses to start.

Install configuration is set in the environment:

| Variable | Default | Meaning |
|---|---|---|
| `ConnectionStrings__Hasana` | none | The PostgreSQL connection string. |
| `Hasana__Role` | `all` | `all` serves pages and runs background jobs; `web` runs no jobs; `worker` serves no pages. Background jobs queue in PostgreSQL, so a large install can run the same image as web and worker containers with no broker. |
| `Hasana__ClamAv` | none | The host and port of a ClamAV daemon, such as `clamav:3310`; turns on malware scanning. See [Malware scanning](#malware-scanning). |
| `Hasana__Redis` | none | A Redis address such as `redis:6379`. Live updates reach people on the container they are connected to; set it when you run several web containers or a separate worker, so a change made on one reaches people on the others. Optional: one container needs only PostgreSQL. |
| `Hasana__MigrateOnStart` | `true` | `false` stops migrating on start, so you migrate on your own schedule with `docker compose run --rm hasana migrate`, which applies pending migrations and exits. |
| `Hasana__Storage` | `local` | Where attached files, Person pictures and logos are kept: `local` disk, an S3-compatible store (`s3`) or Azure Blob (`azureblob`). See [File storage](#file-storage). |
| `Hasana__AttachmentsPath` | `/var/lib/hasana/attachments` in the image | With `local` storage, the folder attached files, Person pictures and logos are kept in; `docker compose` keeps it in the `attachments` volume. Web and worker containers must share it. Back it up with the database, the database first. |
| `Hasana__UploadCeilingMegabytes` | `100` | The largest attachment size limit, in megabytes, any organisation setting may allow. Lowering it lowers a larger limit with it. |
| `Hasana__Email__SmtpHost` | none | The SMTP server that sends invites and password reset links. Without it Hasana sends no email: invites are copied links, and a workspace admin copies a password reset link from **People** for whoever forgot theirs. |
| `Hasana__Email__SmtpPort` | `587` | The SMTP server's port. |
| `Hasana__Email__ShouldUseTls` | `true` | `false` sends email to the SMTP server unencrypted. |
| `Hasana__Email__SmtpUsername`, `Hasana__Email__SmtpPassword` | none | The SMTP sign-in, when the server needs one. |
| `Hasana__Email__From` | none | The address emails come from; needed with an SMTP host. |
| `Hasana__Email__PublicUrl` | none | The address people open Hasana at, such as `https://hasana.example.com/`, which links in emails start with; needed with an SMTP host. It also stands in for `Hasana__PublicUrl` while that is not set. |
| `Hasana__PublicUrl` | `Hasana__Email__PublicUrl`, else the address of each request | The address people and agents open Hasana at, such as `https://hasana.example.com`. Agents' tokens are bound to it, push messages name it to the push services and messages in Slack link to it; push and Slack need it to be an `https` address. Once it is `https`, sign-in works only over `https`. Set it behind a reverse proxy that terminates TLS, where requests would otherwise read as `http`. Once it (or `Hasana__Email__PublicUrl`) is set, Hasana answers only its host and `localhost`, `127.0.0.1` and `[::1]`; it must start with `http://` or `https://`, or Hasana does not start. |
| `AllowedHosts` | the address set and the loopback names, else any host | The host names Hasana answers, without ports and separated by semicolons, such as `hasana.example.com;localhost`; `*` allows any. It replaces the default list. |
| `Hasana__TrustedProxies` | none | The addresses of the reverse proxies in front of Hasana, separated by commas, each one address or a range such as `10.0.0.0/8`. Hasana takes a visitor's address from the `X-Forwarded-For` header of requests that come from them and from nowhere else; the limits on forms open to anyone need it. See [Name the proxy](docs/install.md#name-the-proxy). |
| `Hasana__SecretKey` | none | At least 32 random characters, such as the output of `openssl rand -base64 32`. It encrypts organisation secrets such as the sign-in provider's client secret, the secret key of Cloudflare Turnstile and the Slack keys, and the key pair that signs push messages, so a sign-in provider or Slack can be connected, Turnstile keys saved and push turned on only once it is set. Keep it with your database backups: without it, a stored secret cannot be read. |
| `Hasana__Push__Hosts` | none | Hosts of further push services Hasana may send push messages to, separated by commas, such as `push.example.com, *.push.example.org`; those of Chrome, Edge, Firefox and Safari are always allowed. See [Push messages](docs/install.md#push-messages). |

If the sign-in provider fails and nobody can sign in, `docker compose run --rm hasana admin-link [email] [address]` prints a one-time link that signs in the workspace admin with that email, or the first workspace admin. When no active workspace admin is left, it makes the active person with that email one again. Give your Hasana address, such as `https://hasana.example.com/`, to print the whole link; without it, open the printed path on your Hasana address. The link works within an hour. An admin who lost their authenticator app can also remove their code after signing in with it.

### File storage

With `s3` or `azureblob`, create the bucket or container yourself and keep it private; Hasana needs the right to read, write and delete files in it, nothing more. Logos and Person pictures are kept there too. Uploads pass through Hasana, and Hasana streams logos and Person pictures itself. A download of an attached file is checked by Hasana, then redirected to a link that the storage serves for that one file for 60 minutes, so browsers must reach the storage. Web and worker containers must use the same settings. A wrong or missing setting stops the start; storage that cannot be reached is logged, and file actions fail until it is back. Changing `Hasana__Storage` moves no files.

| Variable | Meaning |
|---|---|
| `Hasana__S3__Bucket` | The bucket; required. |
| `Hasana__S3__Region` | The AWS region, such as `eu-west-1`; required without `Hasana__S3__ServiceUrl`. |
| `Hasana__S3__ServiceUrl` | The address of a store other than AWS, such as `http://minio:9000`. The bucket is addressed in the path. |
| `Hasana__S3__PublicUrl` | The address browsers reach that store at, when it differs from `Hasana__S3__ServiceUrl`; download links use it. |
| `Hasana__S3__AccessKey`, `Hasana__S3__SecretKey` | The access key. With neither, Hasana signs in as the host, such as by an IAM role; a link then stops working when the role's temporary credentials expire, if that is sooner. |
| `Hasana__AzureBlob__Container` | The container; required. |
| `Hasana__AzureBlob__ConnectionString` | A connection string with the account key. |
| `Hasana__AzureBlob__PublicUrl` | The address browsers reach the account's blobs at, when it differs from the one Hasana uses; download links use it. |
| `Hasana__AzureBlob__AccountUrl` | Used without a connection string, the account's own blob address such as `https://account.blob.core.windows.net`, not a custom domain: Hasana signs in as the host, such as by a managed identity. To sign download links, the identity also needs the Storage Blob Delegator role on the storage account. |

On S3, add a lifecycle rule that aborts incomplete multipart uploads, which a container stopped during a large upload leaves behind.

### Small copies of pictures

A background job makes a small copy of each PNG, JPG, GIF, WebP and BMP picture for the lists of attachments, once it is scanned when scanning is on. Pictures over 50 MB or 64 megapixels keep an icon, as do SVG and AVIF. The job works on one picture at a time and can take some 600 MB of memory for the largest, so leave the container that runs jobs that much room.

Person pictures may have at most 4,096 pixels on each side. Each container reads one of them at a time, during the upload or, for one from the sign-in provider or Asana, in a background job. That can take some 150 MB of memory, so leave every container that much room.

### Malware scanning

With `Hasana__ClamAv` set, each new upload is blocked as scanning until a background job has had ClamAV check it; files uploaded before stay downloadable and are not scanned. Web and worker containers must use the same setting, and need `Hasana__Redis` for an open page to show a scan's answer without a reload. While ClamAV cannot be reached or does not answer a `PING`, or file storage fails or does not answer in time, the files wait and are tried every minute, without a limit. A file is tried three times with a growing wait, and then stays blocked as "Could not be scanned" with the reason in the log, when its content is missing from storage, or when ClamAV answers with an error for it, hangs up on it, gives no usable answer or takes over 4 minutes, and right after that still scans a few clean bytes within 5 seconds. When ClamAV does not scan those either, the file or ClamAV may be at fault: the file keeps waiting, and each such try in a row doubles the wait before the next, from 1 minute to at most 1 day. Scans run beside the other background jobs, and turning scanning off leaves waiting files blocked until it is on again. Set ClamAV's `StreamMaxLength`, `MaxFileSize` and `MaxScanSize` to at least `Hasana__UploadCeilingMegabytes`: a file over the stream limit stays blocked as "Could not be scanned". Set `AlertExceedsMax yes` too, or ClamAV can call a file over its other limits clean without reading all of it.

People without an account can add files to a form only while scanning is on; see [Public forms](docs/install.md#public-forms).

## Guides

- [Install with Docker Compose](docs/install.md), including upgrades.
- [Sign in with Google Workspace](docs/sign-in-google-workspace.md).
- [Back up Hasana](docs/backups.md) and [move files between storage backends](docs/moving-storage.md).
- [Run a demo site](docs/demo.md) with made-up data, where visitors sign in as anyone.
- [Moving from Asana](docs/moving-from-asana.md).

## Connect an AI agent

Give an MCP client the address `https://your-hasana/mcp`, also shown under **Connected agents** in the settings. The client opens Hasana in your browser, where you allow it to read, to read and change, or to read, change and review, as you. A reverse proxy must pass `/mcp`, `/oauth/` and `/.well-known/` through to Hasana along with everything else, keep the `Authorization` header and not buffer responses on `/mcp`. Registering a client is open, as MCP clients expect, and Hasana does not limit how often clients register; limit `/oauth/register` at the proxy if Hasana is reachable from the internet.

## Use the command line

The `hasana` CLI does everything an AI agent can do through the MCP server, as you. Download it for Windows, Linux or macOS from the [latest release](https://github.com/alaa13212/Hasana/releases/latest), or run it from the source with `dotnet run --project src/Hasana.Cli --`.

```sh
hasana login https://your-hasana     # allow it in your browser; add --no-browser on a computer without one
hasana help                          # every command
hasana help create-task              # its options
hasana create-task 12 "Book the studio" --due-date 2027-01-15 --files brief.pdf
hasana list-my-tasks | jq '.items[].name'
hasana logout                        # ends the connection in Hasana too
```

Answers are JSON on the standard output; refusals go to the standard error with exit code 1, and a command written wrong ends with 2. What you do with it is marked "[bot]", as an agent's work is, and it is listed under **Connected agents** as Hasana CLI. The sign-in is kept in `%LOCALAPPDATA%\hasana` or `~/.local/share/hasana`, in a file only your account may read; set `HASANA_CONFIG_DIR` to another folder to be signed in to a second Hasana.

## Develop

Needs the .NET 11 SDK, Node.js 22 or later (the build joins the rich text editor's script with it) and Docker (tests run PostgreSQL 16, Redis, an S3 store and an Azure Blob emulator in Testcontainers).

```sh
dotnet tool restore
dotnet build Hasana.slnx
dotnet test
```

`lefthook install` runs the quick script checks before each commit and the leak guard before each push; the commit hook first rewrites CRLF line endings as LF. Before pushing, `sh scripts/check.sh` checks duplicates and whitespace and builds the projects your changes can break; run the tests that cover your change with `dotnet test --filter`. `--full` adds unused property accessors and every affected test, for an integration branch before its push. CI checks pull requests into `development`, and the whole solution on every push to it. The build runs every code analyzer. Code follows [CODE_STANDARDS.md](CODE_STANDARDS.md).

On a pull request, CI checks only the projects the changes can break: the changed ones and those that reference them (`scripts/affected-projects.sh`). When that includes the server, it also builds the Docker image and opens the main pages in it (`scripts/check-image.sh`). After each merge it checks everything on `development`.

## Releases

Pull requests merge to `development`. A release happens when `development` is merged into `master` by a pull request: a `vX.Y.Z` tag, the `ghcr.io/alaa13212/hasana` image tagged `X.Y.Z`, `X.Y` and `X`, and a GitHub release with generated notes and the CLI for each system. It bumps the patch; label that pull request `semver:minor` or `semver:major` to bump more. Until `v1.0.0` is tagged by hand, a major bump becomes a minor one.

The images a release is built from are pinned by digest, so their security updates do not arrive by themselves. Before a release, raise the base images in `Dockerfile` and BuildKit in `.github/workflows/release.yml`; a comment in each file gives the command that prints the new digest.

## Contributing

Until the first stable release we are not accepting pull requests. To suggest a change, open an issue instead:

- **Bug report:** what you did, what you expected, and what happened.
- **Feature request:** the problem you want solved and how you work around it today.

Pull requests will open once Hasana is stable; the contributing guide will say how.
