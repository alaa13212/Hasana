# Move files between storage backends

Hasana keeps attachments with the small copies of pictures, Person pictures, logos and the Raw crawl in one storage: local disk, an S3-compatible store (`s3`) or Azure Blob (`azureblob`), chosen with `Hasana__Storage`. **Changing that setting moves no files.** The image's only commands are `migrate` and `admin-link`, so you copy the files with standard tools while Hasana is stopped.

## How files are named

Every file has a 32-hexadecimal-digit key, recorded in the database. Its place in the storage is a folder named after the key's first two characters, then the key:

```
3f/3f9a1c0e5b7d4e2f8a6b9c1d0e2f3a4b
```

The small copy of a picture, a Person picture included, lies beside it, its name ending in `.small`:

```
3f/3f9a1c0e5b7d4e2f8a6b9c1d0e2f3a4b.small
```

The Raw crawl's files are the same, under `crawl/`:

```
crawl/3f/3f9a1c0e5b7d4e2f8a6b9c1d0e2f3a4b
```

That path is the file's name on every backend: a path under the local folder, an object name in an S3 bucket, a blob name in an Azure container. There is no other prefix or extension. So moving files means copying the whole tree, with the same relative paths, into the new place.

## Steps

1. [Back up](backups.md): the database first, then the files.
2. Stop Hasana, so nothing is uploaded or deleted mid-copy: `docker compose stop hasana` (and every web and worker container).
3. Create the new place: a private bucket or container, or an empty folder. Hasana needs the right to read, write and delete files in it, nothing more.
4. Copy everything, keeping the paths. With the local folder as the source (here the `attachments` volume mounted at `/data`):

   | To | Example |
   |---|---|
   | S3-compatible | `aws s3 sync /data s3://my-bucket/` (add `--endpoint-url` for a store that is not AWS) |
   | Azure Blob | `azcopy copy "/data/*" "https://account.blob.core.windows.net/my-container?<SAS>" --recursive` |
   | Local disk, from a bucket | `aws s3 sync s3://my-bucket/ /data` |

   Between two S3 or two Azure stores, use the same tools from one to the other. Files synced into the `attachments` volume are owned by whoever ran the sync: set the owner the container runs as, as in [Back up Hasana](backups.md#restore) (`chown -R 1654:1654 /data` with the id it tells you to check).
5. Check the copy: the number of files and their total size match.
6. Set the new backend's variables on every Hasana container, as the README's [file storage](../README.md#file-storage) lists them.
7. Start Hasana. A missing or wrong setting stops the start. Open a task with an attachment and download it; open a brand logo.
8. Keep the old copy until you have used the install for a while and a backup of the new one exists.

Do not start Hasana on the new backend before the copy is complete: files uploaded meanwhile would exist only there.
