# MsgHatch.SourceGeneration

The source generator of [MsgHatch](https://github.com/biliktamas79/MsgHatch) for the placeholder payloads. This project is not a NuGet package. The package `MsgHatch.Templates` carries its assembly in `analyzers/dotnet/cs`, so each project that references `MsgHatch.Templates` runs the generator.

The placeholder payload generator adds `IPlaceholderPayload<TSelf>` and a placeholder writer to each `partial` type with the attribute `[PlaceholderPayload]` of `MsgHatch.Templates`, so the placeholder engine reads the properties with no boxing and no reflection. A type that is not `partial` gives the error `MSGHATCH001`.

The HTTP API client generator is in its own assembly, `MsgHatch.SourceGeneration.Http`, so a project that references `MsgHatch.Templates` gets no attribute of the namespace `MsgHatch.Http` (D385).

`AnalyzerReleases.Shipped.md` lists the rules of each release.

## Version history

### 0.16.0 (2026-12-02)

- Breaking: the HTTP API client generator and the rules `MSGHATCH002` to `MSGHATCH010` move to the assembly `MsgHatch.SourceGeneration.Http` (D385). `MsgHatch.Templates` carries only the placeholder payload generator.
- The titles and the messages of the diagnostics state the rule that the code breaks, and the fix (D397). The ids of the diagnostics do not change.

### 0.1.0 (2026-11-22)

- The first version: the placeholder payload generator with the rule `MSGHATCH001`, and the HTTP API client generator with the rules `MSGHATCH002` to `MSGHATCH010`.
