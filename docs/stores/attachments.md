Part of the [MsgHatch store guide](../stores.md).

# 7. Attachment files

The attachment store keeps the files of the email attachments, and the outbox keeps only the key of each file (D604). The contract `IAttachmentStore` is in `MsgHatch`, with `InMemoryAttachmentStore` for the tests. `UseFileAttachmentStore(rootPath)` of `MsgHatch.Data.FileSystem` selects `FileSystemAttachmentStore` on the local file system. Section 4.10 of the design has the attachments of an email.

## 7.1 Rules for each attachment store

- The files belong to the whole system, so the store is one thread-safe singleton with no `For(TenantKey key)`. The tenant is a parameter of the save and a part of the key.
- A store reads the clock only for the write time of a new static version (section 7.6). The email composer gives the creation time of the received message to the save, and the delivery management gives the cutoff to the purge.
- A store returns a `Failure` for each failure, and does not throw.
- `UseAttachmentStore<TStore>()`, or its factory overload, registers the store with its logging wrapper. A second selection gives the setup error of D62.
- The root must be the same storage for each process that composes and each process that sends. Hosts on two machines with one outbox need a shared volume.
- `AttachmentStoreTestsBase<TStore>` of `MsgHatch.Tests.Unit` holds the use cases. A store for another storage gets them with one subclass, and keeps the key pattern of section 7.2, because the stored email holds the key.

## 7.2 Layout of the keys

```
{RootPath}/
├── {yyyy-MM-dd}/
│   ├── no-tenant/{sha256}
│   └── tenants/{tenant name}/{sha256}
└── static/
    ├── shared/[{company folder}/]{language}.{name}/{n}
    └── tenants/{tenant name}/[{company folder}/]{language}.{name}/{n}
```

- The key is `{yyyy-MM-dd}/{tenant folder}/{sha256}`, with `/` between its parts on each operating system (D605). The day is the UTC day of `CreatedAtUtc` of the received message. The tenant folder is `no-tenant`, or `tenants/{tenant name}` with the escape of the message files ([section 2.2](file-system.md#22-message-format)). The hash is the SHA-256 of the bytes in 64 small hex letters, with no extension.
- The day of a received message stays the same for each inbox retry, so a retry finds its files and writes nothing. The same bytes of two events of one day and one tenant share one file.
- A key holds no personal data. The file name of the host is only in the envelope, and never becomes a path.
- The key of a static version is `static/{store}/{company folder?}/{language}.{name}/{n}` (D615, section 7.6). The store is `shared` or `tenants/{tenant name}`, and the company folder and the language have the escape of the tenant folder. The name has the rule of the static files of the templates: small letters, digits, `-`, and `_`, and one `.` before an extension of small letters and digits, from the internal source `src/Shared/StaticFileNames.cs`. The version `n` has ASCII digits from `1`, with no `0` in front.
- The internal source `src/Shared/AttachmentKeys.cs` makes and checks the keys. `MsgHatch` and `MsgHatch.Data.FileSystem` compile it, so the two stores have one pattern.
- The file store checks each path before a write. A tenant name whose escaped form has more than 255 characters gives `FailureTypes.ValidationFailed`, as for the message files ([section 2.1](file-system.md#21-folders)).

## 7.3 Save

- `SaveAsync` hashes the bytes. When the file of the key exists, it gives the key at once and writes nothing.
- Else the file store writes the bytes to a temporary file `{32 hex digits}.tmp` in the folder of the day and the tenant, sends it to the disk with `Flush(flushToDisk: true)`, and gives it the name of the key with `MessageFiles.TryCreate` (D312). A create that finds the file of another caller is a success, because the same name has the same bytes. So a reader never sees half a file.
- The save never creates the root folder (D619). A missing root folder gives `FailureTypes.Unavailable`, so a volume that is not mounted gets no file that the process that sends cannot find. The save creates each missing folder of the path below the root.
- A stop of the process or a failed write can leave a temporary file. The purge of its day deletes it.
- A file system failure gives `FailureTypes.Unavailable`, with the fixed sentence of the file store ([section 1.6](rules.md#16-time-errors-and-test-data)).

## 7.4 Read

- `OpenReadAsync` accepts only a key of the patterns of section 7.2, with each segment checked: a day of the form `yyyy-MM-dd`, `no-tenant`, or `tenants` and an escaped tenant name of small letters, digits, `-_~%^`, and `%2E` for a dot, and a hash of 64 small hex letters, or `static`, the store, an escaped company folder, the escaped language and the name of a static file, and a version. A key with `..`, a rooted key, or another pattern gives `FailureTypes.ValidationFailed` with no file access, so a changed row of the outbox cannot point outside the root. The error and the log do not name such a key.
- A missing root folder gives `FailureTypes.Unavailable`, because the folder is often a volume that is not mounted, and a retry can succeed. A missing file gives `FailureTypes.NotFound`, for example a file that a purge deleted.
- The read opens the file with `FileShare.Read | FileShare.Delete`, so two sends can read one file at the same time, and a delete of the file succeeds while a send reads it.
- The email transport checks the length of each stream against the envelope, and disposes the stream after the send (D611).

## 7.5 Purge

- `PurgeAsync(cutoffUtc)` deletes each folder of the root whose name is a day `yyyy-MM-dd` that ends at or before the cutoff, with all its files, and skips each other name. It gives the number of the deleted day folders. With no root folder, it gives `FailureTypes.Unavailable`, as each other operation does (D619).
- A failed delete gives `FailureTypes.Unavailable`, and the next purge deletes the rest.
- The in-memory store removes the keys of each such day, and counts the days.
- `IDeliveryCommands.PurgeAsync` gives the cutoff: the earlier of `finishedBeforeUtc` and the time minus 31 days, which is the longest `Expiry` that the retry options allow and 1 day (D608, D623, section 4.19 of the design). So a deleted day holds no file of an email that can still go out.
- A tool of the host can delete a day folder by its name in the same way.
- The purge skips the folder `static`, because its name is no day, and then purges the static versions of section 7.6 with the same cutoff.

## 7.6 Static versions

- `SaveStaticAsync(source, content)` saves a version of a static file of the template stores (D615). The folder of the versions is `static/{store}/{company folder?}/{language}.{name}`, and an `AttachmentSource` with an empty language, an empty company, or a name that breaks the rule gives `FailureTypes.ValidationFailed` with no file access.
- The file store reads the highest version number of the folder, and skips each name that is no version, for example `03` or a temporary file. It compares the SHA-256 of the content with the SHA-256 of that version. The same hash gives the key of that version, and writes nothing.
- Else it creates version n+1 with `MessageFiles.TryCreate` (D312), and gives the temporary file the time of `TimeProvider` as its write time before the link or the move. The link on Linux and the move on Windows keep the time (checked facts). A create that finds the file of another process reads the highest version again, at most 3 times, and then gives `FailureTypes.Unavailable`. So two processes that save one new content at the same time get one version.
- The store keeps the SHA-256 of each version file in a cache of the process, by the full path, because the store never changes a version file. After a delete of a folder by hand, a running process still has the old hashes, so restart each process that composes. A second store on the same root reads the hash of a version that it did not write from the file.
- `PurgeAsync(cutoffUtc)` deletes in each folder of the versions each version whose next version has a write time at or before the cutoff (D616), and removes its hash from the cache. The highest version always stays, so a number never comes back. It also deletes each temporary file `*.tmp` of the folder with a write time before the cutoff. `DeletedAttachments.StaticVersions` gives the number of the deleted versions.
- The last version of a source that the template store no longer has stays, with the comment `ponytail: the last version of a removed source stays; delete its folder by hand, and restart the processes that compose`.
- The in-memory store keeps the versions of each folder in a list under one lock, with the same numbers, hashes, write times, and purge rule.
