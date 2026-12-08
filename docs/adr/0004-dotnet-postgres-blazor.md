# .NET, PostgreSQL and Blazor

Status: hosting superseded by ADR 0008. The stack (.NET, PostgreSQL, Blazor WebAssembly, SignalR) stands.

Hasana uses ASP.NET Core on .NET 11 in a layered solution (Domain, Application, Infrastructure, Server, Server.Apis, Server.Client), a Blazor WebAssembly client, SignalR for live updates, and PostgreSQL. PostgreSQL rather than MySQL because its full-text search stems English and Arabic, so advanced search runs in the database and per-task privacy is checked in the same query as the match.

## Considered Options

- **MySQL**: rejected; its FULLTEXT index has no Arabic stemming, so search would need a separate engine kept in sync.
- **Meilisearch or OpenSearch**: rejected for Phase 1; a second index to sync and secure for a few thousand tasks.
- **React with TypeScript**: rejected; a second language for engineers who write C#, despite its richer editor and drag-and-drop parts.
