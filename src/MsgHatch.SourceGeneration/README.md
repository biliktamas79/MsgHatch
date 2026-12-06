# MsgHatch.SourceGeneration

The source generator of [MsgHatch](https://github.com/biliktamas79/MsgHatch) for the placeholder payloads. This project is not a NuGet package. The package `MsgHatch.Templates` carries its assembly in `analyzers/dotnet/cs`, so each project that references `MsgHatch.Templates` runs the generator.

The placeholder payload generator adds `IPlaceholderPayload<TSelf>` and a placeholder writer to each `partial` type with the attribute `[PlaceholderPayload]` of `MsgHatch.Templates`, so the placeholder engine reads the properties with no boxing and no reflection. A type that is not `partial`, or a type that a type that is not `partial` contains, gives the error `MSGHATCH001`.

The HTTP API client generator is in its own assembly, `MsgHatch.SourceGeneration.Http`, so a project that references `MsgHatch.Templates` gets no attribute of the namespace `MsgHatch.Http` (D385).

`AnalyzerReleases.Shipped.md` lists the rules of each release.
