# One database per organisation, no tenant column

Hasana ships self-hosted, one install per organisation, and keeps the way open to a hosted service for many organisations later. It does this by keeping every piece of an organisation's state, settings included, in that organisation's database, never in config files or install-wide singletons, so a hosted service can later run one database per customer behind a router. Tables and queries carry no tenant id, which keeps every query and per-task privacy check simple, at the cost that a hosted service can never pack many small customers into one shared database.

## Considered Options

- **Tenant id on every row from day one**: rejected; every table, index and query pays for many-organisation hosting that may never come, and a missed filter leaks one organisation's data to another.
- **Build for a single install only**: rejected; settings scattered into config files and install-wide state would make a later hosted service a rewrite.
