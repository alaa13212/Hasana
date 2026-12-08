# Hasana

An open-source, self-hosted work manager with Reviews and team-based assignment.

Hasana is in early development and has no stable release yet.

## Run it

Hasana is one container image plus PostgreSQL 16 or later. With Docker:

```sh
POSTGRES_PASSWORD=change-me docker compose up
```

Then open http://localhost:8080 (set `HASANA_PORT` to use another port). Migrations run on start; a container that finds a database schema newer than it knows refuses to start.

## Develop

Needs the .NET 11 SDK and Docker (tests run PostgreSQL 16 in Testcontainers).

```sh
dotnet tool restore
dotnet build Hasana.slnx
dotnet test
```

`lefthook install` turns on the pre-commit build and inspectcode checks and the pre-push leak guard. Code follows [CODE_STANDARDS.md](CODE_STANDARDS.md).

## Releases

Pull requests merge to `development`. A release happens when `development` is merged into `master` by a pull request: a `vX.Y.Z` tag, the `ghcr.io/alaa13212/hasana` image tagged `X.Y.Z`, `X.Y` and `X`, and a GitHub release with generated notes. It bumps the patch; label that pull request `semver:minor` or `semver:major` to bump more. Until `v1.0.0` is tagged by hand, a major bump becomes a minor one.

## Contributing

Until the first stable release we are not accepting pull requests. To suggest a change, open an issue instead:

- **Bug report:** what you did, what you expected, and what happened.
- **Feature request:** the problem you want solved and how you work around it today.

Pull requests will open once Hasana is stable; the contributing guide will say how.
