# MsgHatch.SourceGeneration.Http

The HTTP API client generator of [MsgHatch](https://github.com/biliktamas79/MsgHatch). This project is not a NuGet package, and no package carries its assembly.

The generator writes the HTTP calls of an internal interface with the attribute `[HttpApi]`. The client packages `MsgHatch.Api.Client`, `MsgHatch.Subscriptions.Api.Client`, and `MsgHatch.Templates.Api.Client` reference it as an analyzer at their own build, so their packages hold the generated code and carry no generator. The rules `MSGHATCH002` to `MSGHATCH010` report an interface that the generator cannot write.

The generator adds its internal attributes of the namespace `MsgHatch.Http` to each compilation that runs it. Before version 0.16.0, the generator was in `MsgHatch.SourceGeneration`, so each project that referenced `MsgHatch.Templates` also got these attributes (D385).

`AnalyzerReleases.Unshipped.md` lists the rules of the next release.

## Version history

### 0.16.1 (2026-12-03)

- The generated client gives `Errors.Unavailable` when the connection ends during the read of a response body, also of an error response (G-4). Before, the `IOException` came out of the client, against D236.
- The model of the pipeline holds the diagnostics as plain values, so an edit that does not change the interface takes the output from the cache, also in an error state (G-14). An `[HttpApi]` or an `[HttpCall]` with no arguments gives `MSGHATCH003` or `MSGHATCH004`. Before, the generator failed with an exception.
- The generated client uses `ConfigureAwait(false)` on each await, so a caller with a synchronization context, for example a desktop app, gets no continuation on that context (X-3).

### 0.16.0 (2026-12-02)

- The first version of this assembly: the HTTP API client generator with the rules `MSGHATCH002` to `MSGHATCH010`, from `MsgHatch.SourceGeneration` (D385).
- The titles and the messages of the diagnostics, and the texts of the errors of the generated clients, state the rule that the code or the response breaks, and the fix (D397). The ids of the diagnostics and the error codes do not change.
