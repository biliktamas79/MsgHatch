# MsgHatch.SourceGeneration.Http

The HTTP API client generator of [MsgHatch](https://github.com/biliktamas79/MsgHatch). This project is not a NuGet package, and no package carries its assembly.

The generator writes the HTTP calls of an internal interface with the attribute `[HttpApi]`, which names a request context and a response context: the client writes each request body with the request context, and reads each response with the response context. The client packages `MsgHatch.Api.Client`, `MsgHatch.Subscriptions.Api.Client`, and `MsgHatch.Templates.Api.Client` reference it as an analyzer at their own build, so their packages hold the generated code and carry no generator. The rules `MSGHATCH002` to `MSGHATCH010` report an interface that the generator cannot write.

The generator adds its internal attributes of the namespace `MsgHatch.Http` to each compilation that runs it. Before version 0.16.0, the generator was in `MsgHatch.SourceGeneration`, so each project that referenced `MsgHatch.Templates` also got these attributes (D385).

`AnalyzerReleases.Unshipped.md` lists the rules of the next release.
