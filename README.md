# Hasana

An open-source, self-hosted work manager with Reviews and team-based assignment.

Hasana is in early development and has no stable release yet.

## Run it

Hasana is one container image plus PostgreSQL 16 or later. With Docker:

```sh
docker build -t ghcr.io/alaa13212/hasana:0 .   # until images are published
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

`lefthook install` turns on the pre-commit build and inspectcode checks and the pre-push leak guard.

## Contributing

Until the first stable release we are not accepting pull requests. To suggest a change, open an issue instead:

- **Bug report:** what you did, what you expected, and what happened.
- **Feature request:** the problem you want solved and how you work around it today.

Pull requests will open once Hasana is stable; the contributing guide will say how.
