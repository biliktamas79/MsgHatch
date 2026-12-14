# MsgHatch.Templates.Liquid

The Liquid template engine of [MsgHatch](https://github.com/biliktamas79/MsgHatch), on Fluid. The package implements `ITemplateEngine<TPayload>` of `MsgHatch.Templates` with loops, conditions, filters, and nested properties. The engine reads the templates through the template selector of `MsgHatch.Templates`, so the stores and the fallback are the same as for the placeholder engine.

## Install

```shell
dotnet add package MsgHatch.Templates.Liquid
```

## Quick start

The package has no setup method. A registration selects the engine with `LiquidTemplates.Engine`, for example on the email channel of `MsgHatch.Channels.Email`:

[//]: # (snippet: email)
```csharp
.WithPayload<OrderEmail, OrderEmailLoader>(p => p.AsEmail("OrderEmail", LiquidTemplates.Engine))
```

The payload type of a Liquid template needs no attribute. A template reads its properties by name, for example `{{ OrderNumber }}`, `{% for line in Lines %}`, and `{% if Total > 100 %}`. An html part encodes each value.

A template reads the members of the types of the assembly of the payload only, also through a property, a collection, or the values of a dictionary of the payload. A type of another assembly, for example of the .NET runtime, of MsgHatch, or of a library, gives `FailureTypes.TemplateInvalid` at render. When the payload has a property with a type of another assembly of the host, for example a contracts assembly, the registration adds that assembly with `LiquidTemplates.EngineWith(typeof(Money).Assembly)` in place of `LiquidTemplates.Engine`. Add only the assemblies of your own types.

## Partials

A template renders a partial of the template store with `render` and a name in quotes, for example `{% render 'footer' %}`. A partial is a template of the message type `Partials` of `MsgHatch.Templates`. Its part is the name of the partial, and its kind is the kind of the part that renders it. So an html body reads `Partials.{language}.footer.html`, and a text body reads `Partials.{language}.footer.txt`. The template selector finds a partial with the same fallback as a part: the store of the tenant and the shared store, the company folder of the request, and the default language. So a company can change only its layout. The language of a partial is the language where the selector found the body, so a request for a language with no body of its own renders the body of the default language with the partials of the default language. The name of a partial is ASCII letters, digits, and `_`, and starts with a letter.

The engine has no layout tag and no `include` tag. A layout is a partial that a body renders with its captured text. The layout `Partials.en.layout.html`:

[//]: # (snippet: layout)
```liquid
<html>
<body>
{{ content | raw }}
<p>Contoso, 1 Main Street</p>
</body>
</html>
```

The html body that renders it:

[//]: # (snippet: body)
```liquid
{% capture content %}<p>Hello {{ Name }}, your order is on its way.</p>{% endcapture %}{% render 'layout', content: content %}
```

`render` has its own scope, so the body gives the captured text as the parameter `content`. The partial still reads the payload, for example `{{ Name }}`. The body encodes its values when it captures them, so the layout writes the text with `raw`, and each value is encoded one time.

A missing partial, a partial that does not parse, and partials that render partials deeper than 100 levels give `FailureTypes.TemplateInvalid` at render. A failed read of a template store gives the error of the store. The steps and the output of the partials count against the limits of the part that renders them. A partial reaches each message type that renders it, so a bad partial breaks more emails than a bad template of one message type. The template commands check a saved partial with this engine.

A render stops after 100,000 steps, or when its output, a captured text, or a value of `assign` is longer than 1,000,000 characters, with `FailureTypes.TemplateInvalid`. An exception of the .NET runtime in a filter, for example the `FormatException` of `{{ 1.5 | format_number: 'X' }}`, also gives `FailureTypes.TemplateInvalid`, with the name of the exception type and no value of the payload. An exception of the payload code or of a template store reaches the caller, also when the .NET runtime throws it for them. A cancelled token of the render stops it with an `OperationCanceledException`. The engine limits no other memory of a render: a template can still make large values in memory, for example with a large range such as `(1..10000000)`, with `capture` or `append` in a loop, or with `replace`. So a template author is trusted as an operator of the host. Give the role that edits templates through the endpoints of `MsgHatch.Templates.AspNetCore`, for example `TemplateAdmin` of the example app, only to such people.

The package has no options.

## Performance

The benchmark of the repository gives these figures for version 0.28.2, and the figure of a new template version for version 0.28.3. It ran with BenchmarkDotNet 0.15.8 on .NET 10.0.16 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. The subject has two values. The subject with a partial writes the same text, and one of its values is in a `render` partial. The html body has three values, and the email has no text body. The template store and the payload loader give results that they made before the measurement. So the figures show only the cost of MsgHatch and Fluid. A store that reads a file or a database adds the time of that read.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| `PrepareAsync`, with a hit of the parsed template cache | 0.69 µs | 1,500,000 | 136 B |
| `PrepareAsync` for a new template version, with one parse | 8.87 µs | 110,000 | 1,374 B |
| `RenderAsync` of the prepared subject | 1.77 µs | 570,000 | 944 B |
| `RenderAsync` of the prepared subject with a `render` partial | 3.65 µs | 270,000 | 1,568 B |
| The composer of `AsEmail` with `LiquidTemplates.Engine` makes the email of one route, with hits of the parsed template cache | 11.7 µs | 86,000 | 3,784 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations that one thread completes in one second. The figure includes no read of a real template store, no write of the outbox, and no send of the email client. A host with these steps gets fewer operations in one second.

The engine parses each template version of a template store one time, and keeps the parsed template in the cache of that store, which holds about `MaxEntries` of `TemplateCacheOptions` parsed templates, by default 1,024. The parsed partials have a cache with the same limit. Parallel adds can exceed the limit by a few entries. So only the first use of a version has the cost of a parse. A render allocates the context of Fluid and the output of the part. The times of the render with a partial and of the composer have a standard deviation of about 15 %, and the time of a parse of about 25 %. `MsgHatch.Templates` has the figures of the placeholder engine, and `MsgHatch.Channels.Email` has the figure of its composer.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Templates](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates)
- [MsgHatch.Templates.Liquid.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Liquid.AdminUI.Blazor)
- [MsgHatch.Channels.Email](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email)
