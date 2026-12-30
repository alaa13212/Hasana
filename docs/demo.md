# Run a demo site

`src/Hasana.Demo` is Hasana with made-up data, where a visitor signs in as any person with one click. Never point it at real data: whoever reaches it can be anyone, workspace admins included. The product image contains none of it.

Build its image from this repository and run it with the same settings as Hasana, plus those below:

```sh
docker build --build-arg PROJECT=Hasana.Demo -t hasana-demo .
docker run --entrypoint dotnet hasana-demo Hasana.Demo.dll
```

| Setting | Default | |
|---|---|---|
| `Demo__Data` | the sample company | The file of demo data. [`sample.json`](../src/Hasana.Demo/sample.json) shows the format; days count from the reset, so the data never looks old. |
| `Demo__AccessCode` | none | A code visitors give once per browser. `/demo?code=<code>` gives it by link. Without it anyone who finds the site is in. |
| `Demo__ManageCode` | none | Opens `/demo/manage`, which backs up, restores and resets the site. Without it only the command line does. |

An empty database is filled at the first start, which takes a few minutes. From the command line, with the site running:

```sh
docker exec <container> dotnet Hasana.Demo.dll backup
docker exec <container> dotnet Hasana.Demo.dll restore backup_20260131_120000
docker exec <container> dotnet Hasana.Demo.dll reset
```

An unknown command or backup ends at once with an error; options such as `--urls` go to the server. Each command stops the site and is done as it starts again, so the container needs a restart policy such as `unless-stopped`. Backups are copies in the same PostgreSQL server, and in the same Azure Blob account when files are kept there; other file storage is left out of them. The database user must be allowed to create databases. The newest ten backups are kept, and one is made before every reset and restore.

A new version keeps the data and migrates it at start, as any install does.
