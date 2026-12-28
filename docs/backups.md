# Back up Hasana

Hasana has no backup or restore command. You back up with the standard tools of PostgreSQL and of wherever the files live. A complete backup is three things:

1. **The database**, which holds everything people typed, every reference to a file and the key pair that signs push messages.
2. **The files**: attachments with the small copies of pictures, Person pictures, logos and the Raw crawl of an Asana import (kept under `crawl/`).
3. **`Hasana__SecretKey`**, kept with the backup; [Install](install.md#start-it) says what it protects. The push key pair must be kept too: if it is lost, or cannot be read without this key, Hasana makes a new one, and each device gets no push messages until its person next opens Hasana there.

## Take the database first, then the files

Always in that order. Files uploaded between the two copies are then only extra, but the other way round the database could name a file the backup lacks.

### Database

With the Compose install (service `db`, database and user `hasana`):

```sh
docker compose exec -T db pg_dump -U hasana -d hasana -Fc > hasana-$(date +%F).dump
```

### Files on local disk (the default)

The files are in the `attachments` volume. Its name starts with your Compose project name, usually the folder name; list it with `docker volume ls`.

```sh
docker run --rm -v hasana_attachments:/data:ro -v "$PWD":/backup alpine \
  tar czf /backup/attachments-$(date +%F).tar.gz -C /data .
```

### Files in S3 or Azure Blob

Use the store's own tools: versioning or replication of the bucket or container, or `aws s3 sync` / `azcopy` into a second one. Take the copy right after the database dump.

## Restore

Restore into an install running the same Hasana release as the backup, or a newer one, which migrates the restored database on start. Never an older one: it refuses to start on a database whose schema is newer than it knows.

1. Stop Hasana, leaving the database up: `docker compose stop hasana`.
2. Restore the database. To replace an existing one:

   ```sh
   docker compose exec -T db pg_restore -U hasana -d hasana --clean --if-exists --no-owner < hasana-2026-01-01.dump
   ```

   On a fresh install, bring up only `db` first with `docker compose up -d db`.
3. Restore the files into the same place: for local disk, extract the tar into the volume.

   ```sh
   docker run --rm -v hasana_attachments:/data -v "$PWD":/backup alpine \
     sh -c "find /data -mindepth 1 -delete && tar xzf /backup/attachments-2026-01-01.tar.gz -C /data && chown -R 1654:1654 /data"
   ```

   The image runs as the .NET `app` user (`$APP_UID` in the Dockerfile, 1654 in current images). Check it with `docker compose run --rm --entrypoint id hasana`, and use that id for `chown`. For S3 or Azure Blob, restore the bucket or container.
4. Set the same `Hasana__SecretKey` as before and start: `docker compose up -d`.

A file that the database names but the storage lacks fails to download; the rest of Hasana works.

## Try a restore before you need one

Restore into a second, empty Compose project and open it. A backup you have not restored is a hope.
