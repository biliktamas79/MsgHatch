Part of the [MsgHatch store guide](../stores.md).

# 2. JSON file stores

`MsgHatch.Data.FileSystem` keeps one JSON file for each message (D26). `UseFileStores(rootPath)` selects the inbox and the outbox under one root folder.

The root folder of each file store must exist, and no store creates it (D619): the inbox, the outbox, the registry settings, the tenant registry, the attachment files, the subscriptions, and the templates. Each operation on a missing root folder, a read or a write, gives `FailureTypes.Unavailable` with no file access, so a retry succeeds after the mount of a volume. A store creates each folder below the root. `FileFailures.Run(root, operation)` makes the check for each store of the two file packages, and the template store makes its own.

The subscription store is in [section 2.6](subscriptions.md#26-json-files), the registry settings store is in [section 2.7](registries.md#27-json-files), and the tenant registry store is in [section 2.7.1](registries.md#271-json-files).

## 2.1 Folders

```
{RootPath}/
├── inbox/
│   ├── pending/  claimed/  done/  failed/
│   └── ids/{tenantFolder}/{id}
├── outbox/
│   ├── {channel}/
│   │   ├── pending/  claimed/  done/  failed/
│   │   └── states/{version:D10}.json
│   └── ids/{tenantFolder}/{id}
├── test/
│   ├── inbox/      (the same layout, for test messages)
│   └── outbox/     (the same layout, for test messages)
├── subscriptions/  (the subscription store, section 2.6)
└── registry/       (the registry settings store, section 2.7)
    ├── channels/{channel}.json
    ├── message-types/{type}.json
    └── tenants/{tenant}.json   (the tenant registry store, section 2.7.1)
```

- The outbox has a folder for each channel, so a claim reads only the files of its channel (D104).
- The status folder of a file is its status: `pending`, `claimed`, `done`, `failed`, or `cancelled`. An add writes a file into the folder of its status, so a message that is added as `Cancelled` is never claimed. An unknown status throws `ArgumentOutOfRangeException`, and the store writes no file (D-17 of D385).
- A store writes each new content to a temporary file `{32 hex digits}.tmp` in the folder of its target, sends it to the disk with `Flush(flushToDisk: true)`, and then gives it its name with a rename (D-5 and D-6 of D385). So a crash leaves the old file or the new file whole, and at most a temporary file. This includes the state rows of the channels and the registry entries.
- `{tenantFolder}` is `no-tenant` for no tenant, and `tenants/{tenant name}` for a tenant.
- The id marker `ids/{tenantFolder}/{id}` records a stored key (D519). While an add runs, the marker holds 2 lines of UTF-8 text with `\n` after each line: the path of the temporary file and the path of the message file. Each path is relative to the folder of the add, `inbox` or the folder of the channel, with `/` between its parts on each operating system, for example `pending/0f8e7d6c5b4a39281706f5e4d3c2b1a0.tmp`. After the rename of the temporary file, the marker has the length 0. An empty marker is a stored message, as each marker of an earlier version. Section 2.5 has the protocol.
- A file `{id}.{32 hex digits}.stale` in the folder of the markers is the rest of a take-over that a stop of the process cut. It is not a marker of an id, and nothing reads it.
- The file `takeover.lock` in the folder of the markers is the lock of the take-overs of that folder (D535). It has no content, and it stays. It is not a marker, because the name of a marker is a GUID with no dot.
- From phase 64, the folder of a channel and the file of a registry entry have the name of the channel or the message type escaped as an id, for example `^email` for `Email`, because Windows and macOS ignore the case of a name (D385). So `Email` and `email` have two folders. A store reads the channel or the message type from the content of a file, and never from its name.
- A file or folder name has at most 255 characters, the limit of NTFS, ext4, and APFS. A store checks each path of an id before it writes, and a longer name gives `FailureTypes.ValidationFailed` and not `FailureTypes.Unavailable`, because a retry cannot store it (D385). The message of the error is the fixed sentence "A file or folder name of the file store must have at most 255 characters, the limit of NTFS, ext4, and APFS, and the operating system also has a limit for the whole path. Use a shorter id or a shorter root folder (D385).", and then the name of the exception type and its `HResult` (D496). The operating system also throws `PathTooLongException` for a whole path that is too long, so the sentence gives both fixes. Windows gives a plain `IOException` for such a name, so the check is in the store (checked fact). The longest name of the inbox is the message file `{dueAtUtc}_{sequence}_{id}_{tenant}.json`, with 71 characters and the escaped tenant, so a tenant whose escaped name has more than 184 characters gives this error. In the outbox, the folder of the marker is the escaped tenant, so the limit is 255 characters.

## 2.2 Message format

A file name is `{dueAtUtc:yyyyMMddHHmmssfff}_{sequence:D10}_{key}.json`:

- `dueAtUtc` is the next try time. In `claimed`, it is the end of the lease.
- `sequence` comes from one counter of the store instance, which `Interlocked.Increment` raises for each new file name (D-12 of D385). So a sort by name keeps the add order of the messages with the same due time, also when an add of another due time comes between them (D144). The counter starts at 1 in each instance, so the order holds for the adds of one instance in a row (D26).
- The key of an outgoing message is its id. The key of a received message is its id and the name of its tenant.
- A store finds the file of a key with the search pattern `*_{key}.json`, and takes only a file whose name has exactly the key after the time and the sequence. The pattern alone also finds the file of a tenant whose name is the id of a received message with no tenant, because the key of that file ends with `_{id}`.
- The name of a tenant or another id in a name is escaped with `Uri.EscapeDataString`. Then each capital letter A to Z becomes `^` and the small letter, because Windows and macOS ignore the case of a name, but an id is case-sensitive. Each `.` becomes `%2E`, so that no id names the folder `.` or `..`, and Windows cannot remove a final dot (D359). A name that Windows reads as a device, `con`, `prn`, `aux`, `nul`, `com0` to `com9`, or `lpt0` to `lpt9`, gets its first letter as the percent escape of the scheme: for example `%63on` for `con`, `%6^eul` for `nul`, and `%6^cpt1` for `lpt1` (D481, D493). Windows gives a device, not a file, for such a name, also with an extension, for example `nul.json`. An id such as `CON`, `con.x`, or `console` keeps its name. From phase 79 (version 0.25.0), the stored name of such an id changes. On Windows, no working store has a file or a folder with one of the 24 names. On Linux and macOS, a store with such a name needs a rename before the start of version 0.25.0, for example of the folder `outbox/con` to `outbox/%63on`, or of the file `registry/tenants/nul.json` to `registry/tenants/%6^eul.json`. This applies also to the files of a tenant of the SQLite stores, the folders of the subscription store, and the scope and tenant folders of the file template store.

The file holds the message as `MsgHatchJson` writes it. Section 4.5 of the design shows a whole outgoing message file with one failed try. The object `delivery` has the required `claimCount` (D515, D602). A claim moves a file with no such property to `failed`, as a file with no `tryCount`.

## 2.3 Publish tries

- The file of an outgoing message has the property `tries`: an array of the publish tries, in the order of their record. `MsgHatchJson` ignores this property when it reads a message.
- `RecordTryAsync` writes the new content through a temporary file and a rename, into the folder of the new status, with the next try time as the due time. Then it deletes the old file. So a reader never sees half a file.
- `RecordTryAsync` runs while no claim, retry, cancel, or other try record of the same store instance runs. Without this gate, 8 parallel records of the first try of each of 20 messages kept one try for each message, but about 55 of the 160 calls gave `FailureTypes.Unavailable`, because a rename or a delete found the file of another caller (checked after phase 18).
- A file of a received message has no `tries`.

## 2.4 Claim pattern

- A claim renames each due file from `pending` into `claimed`, with the lease end as its new time prefix (D103). A file in `claimed` is due again when its lease ends.
- A rename is atomic. The first caller that moves a file wins, and the others skip that file. The claims of one store instance take turns.
- On Windows, a rename goes through a handle of the source. So two processes on one folder can rarely claim one file in the same lease.
- A claimed file that the code cannot read stays out of the claim. A file with a newer version stays in `claimed` for a newer instance. A file with a permanent error moves to `failed`.
- The lease write of a claim writes the lease end and `ClaimCount` plus 1 into the JSON of the file (D515). It goes through a temporary file and a rename. On Windows, a rename onto a file that a query of another process holds open fails. Such a file stays out of the claim, stays in `claimed`, and is due again at the end of the lease. The claim takes the other files (D-10 of D385).
- A release (D457) works while no claim runs. For each message, it finds the file in the root of its flags, reads it, and writes the released state of `DeliveryState.ReleasedAt`, with `ClaimCount` minus 1, with `MessageFiles.Replace`. So the file moves from `claimed` to `pending`, with `nowUtc` as its time prefix. A file that the code cannot read, or that another process holds open, is not released, and the release goes on with the next file.
- Each state row of a channel is the file `{channel}/states/{version:D10}.json` (D277). `MessageFiles.TryCreate` writes the whole row to a temporary file, and gives it the path of its version with a call that fails when the file exists: `link()` on Linux and macOS, and `File.Move` with no overwrite on Windows (D312). So of two parallel inserts of one version, only the first succeeds, and a reader never sees half a file. The file with the highest version is the current state.
- A reader opens a state file with `FileShare.Read | FileShare.Delete`. Windows renames a file through a handle with delete access, so a reader that does not share delete gets a sharing violation on the file that a parallel insert just named.
- On Unix, `File.Move` with no overwrite is not enough. .NET does it as `lstat` of the target and then `rename`, and `rename` replaces a file that another caller created between the two calls. An error of `link()` other than `EEXIST`, for example on a file system with no hard links, gives `FailureTypes.Unavailable`.
- `TryStartChannelCheckAsync` holds the lock file `{channel}/states/check.lock` open with no sharing. Then it reads the latest file, and writes the row with the new next check time through a temporary file and a rename (D-5 of D385). So of two parallel callers, only one starts the health check of the channel, and a crash leaves the old row whole. A caller that cannot take the lock, or cannot read the latest file, gets `false`. On Windows, a rename while a reader holds the latest file gives `FailureTypes.Unavailable`, and the next try starts the check.
- A store of version 0.16.0 holds the state file itself, and not the lock file. So when instances of 0.16.0 and 0.16.1 run on one folder, two instances can start the check of one channel.
- Each state row file has `schemaVersion` as its first property (D376). A file with no version is version 1, and a newer version gives `FailureTypes.UnsupportedVersion`.
- A golden-file sample `ChannelState.v1.json` of the file store tests keeps the row format, with camelCase names, enum values as strings, and `previousDuration` as a `TimeSpan` text.

## 2.5 Two parts and the tenant field

- `FileSystemInboxStore` and `FileSystemOutboxStore` are the dispatch stores. `For(key)` gives the tenant store of a key.
- The tenant is the property `tenant` of the message document, and a part of the key of a received message.
- An add of a message has 3 steps (D519):
  1. It writes the message to a temporary file in the folder of its status.
  2. It creates the id marker with its 2 lines (section 2.1) with `MessageFiles.TryCreate`. So the marker gets its content and its name in one step, and of 2 parallel creators only the first succeeds.
  3. It renames the temporary file to the message file, and sets the length of the marker to 0.
- When the rename of step 3 finds no temporary file, another caller finished the add, so the add keeps the marker. Each other exception of the rename deletes the marker and the temporary file, so the next add can store the message.
- An add that finds a marker deletes its own temporary file. For an empty marker, the key is stored, so `AddAsync` ignores the message. For a marker with content, the add finishes the add of the marker in this order:
  1. When the message file of the marker exists, or the search of section 2.2 finds a file of the key, it sets the length of the marker to 0, and ignores the message.
  2. Else it renames the temporary file of the marker to the message file of the marker with no overwrite, sets the length of the marker to 0, and ignores the message. When the rename finds no temporary file, it does step 1 one more time.
  3. Else it takes the marker over (D535). It holds the lock file `takeover.lock` of the folder of the markers with `MessageFiles.TryLock`, and reads the marker one more time. It renames the marker to `{id}.{32 hex digits}.stale` only when the marker still has the text of the first read. Then it deletes that file, and starts again as a new add. A busy lock, a changed text, or a rename that finds no marker also starts the add again.
- An add starts at most 3 times. Then `AddAsync` gives `FailureTypes.Unavailable`. The exception of the error holds the text "The file store cannot take over the id marker of an unfinished add after 3 tries. Add the message again.", because the text of the error itself is the fixed sentence of a file failure (D490). A read of the marker that finds no marker also starts the add again (D531).
- A marker whose text is not 2 paths inside the folder of the add, for example a path with `..` or a rooted path, has no temporary file and no message file of its own. So the add uses only the search and the take-over, and no path of a marker leaves the folder of the add.
- On Linux, one caller wins a rename with no overwrite, and each other caller gets `FileNotFoundException`. On Windows, a rename goes through a handle of the source, so 2 callers can both rename one source. In a probe with 2 or 8 callers, each caller succeeded in about 99 % of 2,000 rounds (checked fact, D531). So 2 callers that finish one add both rename its temporary file to the one message file of the marker, and one file stays. The take-overs of one folder of markers run one at a time, because each take-over holds the lock file.
- The text of a marker holds the unique name of its temporary file, so 2 markers never have the same text. With no lock and no compare, caller B read a marker, caller C took it over and created its own marker, and then B renamed the marker of C. C got `FailureTypes.Unavailable` for a stored message, and B stored a second message file of the id. In a test with a marker of a stopped add with no file and 8 callers, 45 of 100 rounds failed, and 17 of them stored 2 files of one id (checked fact, D535).
- `MessageFiles.TryCreate` reads a failed create as an existing marker only by the error code: `EEXIST` of `link()` on Linux, and `ERROR_ALREADY_EXISTS` (`HResult` `0x800700B7`) of `File.Move` on Windows (checked fact, D535). A check of the file after the failure can miss the marker, because a take-over can remove it in that time.
- The add reads a marker and sets its length to 0 with `FileShare.ReadWrite | FileShare.Delete`, so a reader does not stop a truncate or the rename of a take-over. A reader saw a marker with its 2 lines or empty, and never with a part of its content (checked fact on Windows and Linux).
- A stop of the process in an add leaves at most a temporary file, a marker with the paths of the add, or a file `*.stale`. The sender of an event and the inbox add again after a stop, so the next add of the same id finishes the add, and the store needs no scan at its start. A take-over trusts one search, which can miss a file that a claim of another process renames at that time.
- A test message goes under `{RootPath}/test/inbox` or `{RootPath}/test/outbox`. `DeleteTestDataAsync` deletes the `test` folder of its store.
- A query, a purge, and a count read each file of the matching status folders, and skip a file that the code cannot read (D167). They also skip a file that a claim renames during the read, or that another process holds open with no sharing (D-9 of D385). A purge deletes the file and the marker of its key.
- A retry, a cancel, and a purge run while no claim and no other change of the same store instance runs (D-11 of D385). They write the file through a temporary file into the folder of its new status, for example `failed` to `pending` for a retry, or `pending` to `cancelled` for a cancel.

## 2.8 Versioning and limits

- Each message document has `schemaVersion` and `contentVersion`, each subscription file has `schemaVersion` and `settingsVersion`, and each state row file and registry file has `schemaVersion` (D376).
- The folder must allow an atomic rename, and on Linux and macOS also hard links. A network share often does not (section 6 of the design).
- The file stores suit a small volume and one machine. The file subscription store has the comment `ponytail: one file for each subscription and a folder lock suit small subscription sets, use a database store for many owners`.
