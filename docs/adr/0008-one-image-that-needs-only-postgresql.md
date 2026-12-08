# One image that needs only PostgreSQL, on managed-safe database features

A Hasana install is one container image plus PostgreSQL 16 or later; everything else (Redis, object storage, a ClamAV scanner, SMTP) is optional install configuration. Background jobs queue in PostgreSQL, one process runs web and worker by default (a role setting splits them from the same image), migrations run on start under a lock, and several web containers need the optional Redis backplane for SignalR. Search uses only database features every managed PostgreSQL allows (built-in stemmers, `pg_trgm`, `unaccent`), so Arabic letter-form normalization will be done in Hasana's code before indexing, never by a dictionary file on the database server. This keeps the smallest install to two containers and keeps Azure, Amazon and Google managed databases fully supported, at the cost of doing in C# what PostgreSQL could do with a custom dictionary, and of a PostgreSQL job queue that a broker would outscale.

Where an install is hosted (a cloud container service, a VM, Kubernetes) is each organisation's own choice, recorded in its deployment profile, not part of the product.

## Considered Options

- **Redis or a message broker as required services** (Plane): rejected; a third container to run and back up for every small organisation.
- **Separate web and worker containers always**: rejected; the role setting gives large installs the split without burdening small ones.
- **Custom Arabic dictionary on the database server**: rejected; managed databases cannot load one.
- **Helm chart from the first release**: deferred until someone needs it.
