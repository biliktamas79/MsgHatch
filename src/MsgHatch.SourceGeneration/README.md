# MsgHatch.SourceGeneration

The source generator of [MsgHatch](https://github.com/biliktamas79/MsgHatch) for the placeholder payloads. This project is not a NuGet package. The package `MsgHatch.Templates` carries its assembly in `analyzers/dotnet/cs`, so each project that references `MsgHatch.Templates` runs the generator.

The placeholder payload generator adds `IPlaceholderPayload<TSelf>` and a placeholder writer to each `partial` type with the attribute `[PlaceholderPayload]` of `MsgHatch.Templates`, so the placeholder engine reads the properties with no boxing and no reflection. A type that is not `partial`, or a type that a type that is not `partial` contains, gives the error `MSGHATCH001`.

The HTTP API client generator is in its own assembly, `MsgHatch.SourceGeneration.Http`, so a project that references `MsgHatch.Templates` gets no attribute of the namespace `MsgHatch.Http` (D385).

`AnalyzerReleases.Shipped.md` lists the rules of each release.

## Version history

### 0.16.1 (2026-12-03)

- A placeholder payload type in a containing type that is not `partial` gives `MSGHATCH001` for the containing type, and gets no writer (G-13). Before, the generator wrote the writer, and the compile failed with CS0260. The message of `MSGHATCH001` now names the type that must be `partial` and the payload type.
- The generated writer reads an `[Obsolete]` property with no warning CS0612 or CS0618 (G-13).
- The model of the pipeline holds the diagnostic as plain values and no `Location`, so an edit that does not change the payload type takes the output from the cache, also in an error state (G-14).

### 0.16.0 (2026-12-02)

- Breaking: the HTTP API client generator and the rules `MSGHATCH002` to `MSGHATCH010` move to the assembly `MsgHatch.SourceGeneration.Http` (D385). `MsgHatch.Templates` carries only the placeholder payload generator.
- The titles and the messages of the diagnostics state the rule that the code breaks, and the fix (D397). The ids of the diagnostics do not change.

### 0.1.0 (2026-11-22)

- The first version: the placeholder payload generator with the rule `MSGHATCH001`, and the HTTP API client generator with the rules `MSGHATCH002` to `MSGHATCH010`.
