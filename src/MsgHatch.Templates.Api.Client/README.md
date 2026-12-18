# MsgHatch.Templates.Api.Client

The HTTP client of the template management API of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `ITemplateQueries` and `ITemplateCommands` of `MsgHatch.Templates` over HTTP, against the endpoints of `MsgHatch.Templates.AspNetCore` on another host. The host of the API renders the preview with its engines and its samples, so a client host needs no engine and no payload type.

The client runs the rules of each call first, so an input that breaks a rule gives the error of the rule with no HTTP call.

## Install

```shell
dotnet add package MsgHatch.Templates.Api.Client
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch(o => o.Roles = MsgHatchRoles.None)
    .UseTemplateApiClient(configureHttp: http => http.AddHttpMessageHandler<TokenHandler>());
```

`UseTemplateApiClient` selects the client for both interfaces. `UseTemplateQueriesApiClient` and `UseTemplateCommandsApiClient` select it for one interface. Each interface has its own named HTTP client, and the host adds its handlers with `configureHttp`. The options bind from the section `TemplateApiClient` under the root of `AddMsgHatch`, by default `MsgHatch:TemplateApiClient`, and a value from code wins. `UseTemplateApiClient` keeps one options instance for both clients, and `IOptions<TemplateApiClientOptions>` gives it. A call of `UseTemplateQueriesApiClient` or `UseTemplateCommandsApiClient` keeps its own named options, so the queries and the commands can use two hosts. `services.Configure<TemplateApiClientOptions>` changes only the options of `UseTemplateApiClient`.

`GetTemplateFileAsync`, `SaveTemplateFileAsync`, and `DeleteTemplateFileAsync` send and read the bytes of a static file as `application/octet-stream`, and read the version of a file from its `ETag`. A save of a file that is larger than `MaxFileBytes` of the section `MsgHatch:TemplateFiles` of the client host gives `FailureTypes.ValidationFailed` with no request. A 413 of a server with a smaller limit also gives `FailureTypes.ValidationFailed`.

## Options

[//]: # (options: TemplateApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the API, with `https`, or with `http` only for a loopback address. |
| `Prefix` | `string` | `/templates` | Required. The prefix of `MapMsgHatchTemplates` on the host. |
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `FailureTypes.Unavailable`. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "TemplateApiClient": {
      "BaseAddress": "https://api.example.com/"
    }
  }
}
```

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Templates.Api.Contracts](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Api.Contracts)
- [MsgHatch.Templates.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.AspNetCore)
- [MsgHatch.Templates.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.AdminUI.Blazor)
