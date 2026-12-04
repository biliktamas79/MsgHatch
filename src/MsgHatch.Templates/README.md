# MsgHatch.Templates

The template library of [MsgHatch](https://github.com/biliktamas79/MsgHatch), which knows no channel. The package has the template engine contract `ITemplateEngine<TPayload>`, the template stores, the template selector with its fallback, the placeholder engine, and the template management API (`ITemplateQueries` and `ITemplateCommands`). The email channel of `MsgHatch.Channels.Email` renders its parts through it.

The package carries the source generator of MsgHatch. It writes the placeholder writer of each payload type with the attribute `[PlaceholderPayload]`, so the placeholder engine reads the properties with no reflection.

## Install

```shell
dotnet add package MsgHatch.Templates
```

## Setup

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

The selector tries the template store of the tenant first, then the shared store, each with the scope and then with no scope, and then the same lookups with the default language. Each part falls back on its own.

Other stores:
- `UseEmbeddedTemplates(assembly, prefix)` reads the embedded resources of an assembly.
- `UseTemplateStore<TStore>()` selects a store of the host.
- `UseTenantTemplateStore<TStore>()` selects a template store for each tenant.
- `UseTenantFileTemplates(rootPath)` selects a file store for each tenant, on the folder of the escaped tenant id under the root, for example `^north` for the tenant `North`. No tenant id leads out of the root, also `..` or `/var/www/site`.

A store of the host implements `ITemplateStore`. When it also implements `ITemplateWriter`, the template commands can list, save, and delete its templates. A read-only store, for example the embedded store, needs no change. A save gives a new version, so the engines parse the new text.

## Options

[//]: # (options: FileTemplateOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `RootPath` | `string` | none | Required. The folder of the template files. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "FileTemplates": {
      "RootPath": "Templates"
    }
  }
}
```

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

## Management API

The template setup methods register the template management API in the process: `ITemplateQueries` reads the templates and their parts, checks a template, and renders a preview. `ITemplateCommands` saves and deletes the templates. Each is a scoped tenant service with a logging wrapper. The commands check a written text of a declared part with the engine of its payload type. A partial of `TemplatePartials.Type` has a free name, so the parts of a message type do not list it. The commands check a partial with the Liquid engine, and a host with no Liquid registration gets `Errors.NotFound` for it. A partial has no preview of its own, because no registration renders it alone. `UseTemplateQueries` and `UseTemplateCommands` select another implementation, for example the HTTP client of `MsgHatch.Templates.Api.Client` with `UseTemplateApiClient`. `MsgHatch.Templates.AspNetCore` maps the HTTP endpoints with `MapMsgHatchTemplates`, and `MsgHatch.Templates.AdminUI` has the admin pages.

## Performance

The benchmarks of the repository give these figures for version 0.16.1. They ran with BenchmarkDotNet 0.15.8 on .NET 10.0.15 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. The template is a subject with two placeholders, and the store of the engine gives a template that it made before the measurement. So the figures show only the cost of MsgHatch. A store that reads a file or a database adds the time of that read.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| `PrepareAsync` of the placeholder engine, with a hit of the parsed template cache | 0.69 µs | 1,400,000 | 0 B |
| `PrepareAsync` of the placeholder engine for a new template version, with one parse | 1.52 µs | 660,000 | 648 B |
| `RenderAsync` of the prepared subject | 0.28 µs | 3,600,000 | 144 B |
| `FindAsync` of `EmbeddedResourceTemplateStore`, with a hit of its source cache | 0.03 µs | 33,000,000 | 0 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations that one thread completes in one second. The figure includes no read of a real template store. A host with a real template store gets fewer operations in one second.

The engine parses each template version one time, and keeps the parsed template in its cache. So only the first use of a version has the cost of a parse.

## Version history

### 0.17.1 (2026-12-04)

- The log events hold the meaningless ids of their fact (D37). Each event of a template engine, a template store, the template queries, and the template commands (2000 to 2003, 2008 to 2020, 2023 to 2032) holds the `CompanyId` of the template scope, which is null for a template with no scope. A list of the store and of the queries (2014, 2015, 2017, 2018) holds the `MessageType` and the `CompanyId` of its filter. A list of the declared parts (2021, 2022) has no scope, and holds the `MessageType` of its filter. No event holds a template text or the message of an issue.

### 0.16.1 (2026-12-03)

- The placeholder generator reports `MSGHATCH001` for a containing type that is not `partial`, and its writer reads an `[Obsolete]` property with no warning (G-13). An edit that does not change a payload type takes the output of the generator from the cache, also in an error state (G-14).
- `EmbeddedResourceTemplateStore` keeps the names of its resources, and caches only the templates that it finds (H-7). Before, it cached each lookup of a missing template for the life of the process, so the cache grew with each company and language.
- The template selector compares the default language ordinally, as the stores do, so a request in `EN` with the default language `en` falls back to the templates in `en` (H-8). Before, it found no template on a store that is case-sensitive.
- The folder names of a tenant id and of a company id come from one string, with no string for each character (H-16). The names do not change.

### 0.16.0 (2026-12-02)

- Breaking: `FileTemplateOptionsValidator` is internal, because only `UseFileTemplates` builds it (D380). The setup validates the options at the start, as before.
- `UseTenantFileTemplates(rootPath)` selects a file store for each tenant on the escaped folder of the tenant id under the root (D385).
- `TemplatePartInfo` compares the items of its list in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, it compared the list by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.14.0 (2026-12-02)

- Breaking: the message type `Partials` is reserved for the partials of the template engines (D363). A registration of a template engine for a message type with this name fails at startup. `TemplatePartials` gives the type and the rule of the name of a partial.
- The template queries and commands accept the message type `Partials` with each valid part name (D365). A save or a check of a partial uses the check of the Liquid engine, and a host with no Liquid registration gets `Errors.NotFound`.

### 0.12.0 (2026-12-01)

- The scope folders take the escape of `.` as `%2E` from the shared escape of file names (D359). The folder names do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `FileTemplateOptions.SectionName` is removed. `FileTemplateOptions.SectionKey` is `FileTemplates`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:FileTemplates`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the template engine contract, the file, embedded, and tenant template stores, the template selector, the placeholder engine with its source generator, the template management API, and the sample payloads of the preview.
