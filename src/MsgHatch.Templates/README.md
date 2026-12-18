# MsgHatch.Templates

The template library of [MsgHatch](https://github.com/biliktamas79/MsgHatch), which knows no channel. The package has the template engine contract `ITemplateEngine<TPayload>`, the template stores, the template selector with its fallback, the placeholder engine, and the template management API (`ITemplateQueries` and `ITemplateCommands`). The email channel of `MsgHatch.Channels.Email` renders its parts through it.

The package carries the source generator of MsgHatch. It writes the placeholder writer of each payload type with the attribute `[PlaceholderPayload]`, so the placeholder engine reads the properties with no reflection.

## Install

```shell
dotnet add package MsgHatch.Templates
```

## Quick start

A host that renders templates selects one shared template store. The file store reads a folder:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseFileTemplates();
```

`UseFileTemplates` binds `FileTemplateOptions` from the section `FileTemplates` under the root of `AddMsgHatch`, by default `MsgHatch:FileTemplates`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseFileTemplates("Templates");
```

The file of a template is `{MessageType}.{Language}.{Part}.txt` or `.html`, for example `OrderShipped.en.subject.txt` and `OrderShipped.en.body.html`. The template of a scope, for example of one company, is in the folder of the scope: `acme/OrderShipped.en.subject.txt`.

Create the root folder before the start of the host. The file store never creates its root folder, because a missing root folder is often a volume that is not mounted. Each operation on a missing root folder gives `Unavailable`, and a retry succeeds after the mount. The store creates the folder of a company at its first save.

The selector tries the template store of the tenant first, then the shared store, each with the scope and then with no scope, and then the same lookups with the default language. Each part falls back on its own.

Other stores:
- `UseEmbeddedTemplates(assembly, prefix)` reads the embedded resources of an assembly.
- `UseTemplateStore<TStore>()` selects a store of the host.
- `UseTenantTemplateStore<TStore>()` selects a template store for each tenant.
- `UseTenantFileTemplates(rootPath)` selects a file store for each tenant, on the folder of the escaped tenant id under the root, for example `^north` for the tenant `North`. No tenant id leads out of the root, also `..` or `/var/www/site`. A name that Windows reads as a device, `con`, `prn`, `aux`, `nul`, `com0` to `com9`, or `lpt0` to `lpt9`, gets its first letter as the percent escape of the scheme: for example `%63on` for `con`, `%6^eul` for `nul`, and `%6^cpt1` for `lpt1`. The folder of a company gets the same escape. Only the root must exist: the store of a tenant creates the folder of the tenant at its first save, and a tenant with no folder gives a miss, so the selector goes on to the shared store. A store of `UseTenantTemplateStore` on a folder of the host needs its folder before its first operation.

A store of the host implements `ITemplateStore`, with `FindAsync` for a template part and `FindFileAsync` for a static file. A store with no static files gives null from `FindFileAsync`. When it also implements `ITemplateWriter`, the template commands can list, save, and delete its templates. The container disposes a store of the host with a dispose at the stop of the host, also through the logging wrapper. A read-only store, for example the embedded store, needs no change. A save gives a new version, so the engines parse the new text.

## Placeholder templates

A placeholder is `{{PropertyName}}` of a top-level property of the payload. An html part encodes each value. The payload type has the attribute and is `partial`:

[//]: # (snippet: payload)
```csharp
[PlaceholderPayload]
public sealed partial record OrderShippedEmail(string OrderNumber, decimal Total);
```

A subject template is then, for example, `Your order {{OrderNumber}} is on its way`.

## Template engines

A channel package registers the template engine of each payload type with `AddTemplateEngine` in the payload builder of a message type, for example through `AsEmail(name)` of `MsgHatch.Channels.Email`. The default engine is the placeholder engine. An engine package gives an `ITemplateEngineFactory`, for example `LiquidTemplates.Engine` of `MsgHatch.Templates.Liquid`, and the host gives it to the channel, for example `AsEmail(name, LiquidTemplates.Engine)`. All registrations of one payload type use the same engine.

`WithTemplateSample(sample)` in the payload builder gives the templates of a payload type and a message type a sample payload, for the preview of a template in an admin UI. Use no real data in a sample, because each operator of the admin UI sees it.

An engine with partials, for example the Liquid engine, reads each partial as a template of the reserved message type `TemplatePartials.Type`, `Partials`. The part is the name of the partial, and the kind is the kind of the part that renders it, so a layout of html bodies is the file `Partials.en.layout.html`. The template selector finds a partial with the same fallback as a part: the store of the tenant and the shared store, the company folder, and the default language. A registration of a template engine for a message type with the name `Partials` fails at startup.

## Static files

A template folder can hold static files, for example terms of use, that a channel attaches to a message, for example with `WithStaticAttachments()` of `MsgHatch.Channels.Email`. A static file is in the folder `Attachments` of the root folder, of a company folder, or of the folder of a tenant, with the file name `{language}.{name}`, for example `Attachments/en.terms.pdf` and `acme/Attachments/hu-HU.terms.pdf`. A name has small ASCII letters, digits, `-`, and `_`, and one `.` before an extension of small ASCII letters and digits. A capital letter is not valid, because Windows ignores the case of a file name and Linux does not. `TemplateAttachments.IsValidName` checks the rule.

`ITemplateStore.FindFileAsync` reads one file, and `TemplateSelector.FindFileAsync` finds it with the same fallback as a part: the store of the tenant and the shared store, the company folder, and the default language. Each file falls back on its own, and the match tells whether the store of the tenant gave it. The stores keep no bytes of a file. A static file is a template of the reserved message type `TemplateAttachments.Type`, `Attachments`, with the kind `TemplatePartKind.File`, so a registration of a template engine for a message type with the name `Attachments` fails at startup.

The embedded store reads the resource `{prefix}.Attachments.{language}.{name}`, and `{prefix}.{segment}.Attachments.{language}.{name}` for a company. Set `WithCulture="false"` on the item of the embedded files, for example `<EmbeddedResource Include="Templates\**\*" WithCulture="false" />`. Without it, MSBuild moves a file whose name ends with a culture name before the extension, for example `hu-HU.de.pdf`, into a satellite assembly, and the store does not find it. The same holds for a template part with such a name.

## Management API

The template setup methods register the template management API in the process: `ITemplateQueries` reads the templates and their parts, checks a template, and renders a preview. `ITemplateCommands` saves and deletes the templates. `GetTemplateFileAsync`, `SaveTemplateFileAsync`, and `DeleteTemplateFileAsync` read, save, and delete the bytes of one static file, and the list of the templates also gives each static file, with the message type `Attachments` and the kind `File`. A save of a file checks the expected version and the size limit of `TemplateFileOptions`, and no engine checks the bytes. Each is a scoped tenant service with a logging wrapper. The commands check a written text of a declared part with the engine of its payload type. A partial of `TemplatePartials.Type` has a free name, so the parts of a message type do not list it. The commands check a partial with the Liquid engine, and a host with no Liquid registration gets `FailureTypes.NotFound` for it. A partial has no preview of its own, because no registration renders it alone. `UseTemplateQueries` and `UseTemplateCommands` select another implementation, for example the HTTP client of `MsgHatch.Templates.Api.Client` with `UseTemplateApiClient`. `MsgHatch.Templates.AspNetCore` maps the HTTP endpoints with `MapMsgHatchTemplates`, and `MsgHatch.Templates.AdminUI.Blazor` has the admin pages.

## Performance

The benchmarks of the repository give these figures for version 0.28.2, and the figure of a new template version for version 0.28.3. They ran with BenchmarkDotNet 0.15.8 on .NET 10.0.16 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. The template is a subject with two placeholders, and the store of the engine gives a template that it made before the measurement. So the figures show only the cost of MsgHatch. A store that reads a file or a database adds the time of that read.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| `PrepareAsync` of the placeholder engine, with a hit of the parsed template cache | 0.63 µs | 1,600,000 | 0 B |
| `PrepareAsync` of the placeholder engine for a new template version, with one parse | 1.63 µs | 610,000 | 760 B |
| `RenderAsync` of the prepared subject | 0.29 µs | 3,500,000 | 144 B |
| `FindAsync` of `EmbeddedResourceTemplateStore`, with a hit of its source cache | 0.03 µs | 38,000,000 | 0 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations that one thread completes in one second. The figure includes no read of a real template store. A host with a real template store gets fewer operations in one second.

The engine parses each template version of a template store one time, and keeps the parsed template in the cache of that store, which holds about `MaxEntries` of `TemplateCacheOptions` parsed templates, by default 1,024. So only the first use of a version has the cost of a parse.

## Options

[//]: # (options: FileTemplateOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `RootPath` | `string` | none | Required. The folder of the template files. |

[//]: # (snippet: file-template-options)
```json
{
  "MsgHatch": {
    "FileTemplates": {
      "RootPath": "Content/Templates"
    }
  }
}
```

The first registration of a template engine binds `TemplateCacheOptions` from the section `TemplateCache` under the root of `AddMsgHatch`, by default `MsgHatch:TemplateCache`. A cache reads the value one time, so a change needs a restart of the host.

[//]: # (options: TemplateCacheOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `MaxEntries` | `int` | `1024` | From 1 to 1,000,000. The limit of each parse cache: the parsed templates of one template store for each engine, and the parsed partials of the Liquid engine. An add at the limit clears the cache first. The limit is not exact: parallel adds can exceed it by a few entries, so a cache holds about this count. |

[//]: # (snippet: template-cache-options)
```json
{
  "MsgHatch": {
    "TemplateCache": {
      "MaxEntries": 2048
    }
  }
}
```

Each template setup method and `UseTemplateCommands` bind `TemplateFileOptions` from the section `TemplateFiles` under the root of `AddMsgHatch`, by default `MsgHatch:TemplateFiles`. The template commands and an HTTP client of the commands refuse a larger static file, and the file routes of `MsgHatch.Templates.AspNetCore` take the value as the limit of a request body.

[//]: # (options: TemplateFileOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `MaxFileBytes` | `int` | `10485760` | From 1 to 1,073,741,824. The limit of the bytes of one static file of a save. |

[//]: # (snippet: template-file-options)
```json
{
  "MsgHatch": {
    "TemplateFiles": {
      "MaxFileBytes": 2097152
    }
  }
}
```

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Templates.Liquid](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Liquid)
- [MsgHatch.Templates.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.AspNetCore)
- [MsgHatch.Templates.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Api.Client)
- [MsgHatch.Channels.Email](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email)
