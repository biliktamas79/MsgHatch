# MsgHatch.Templates.Liquid

The Liquid template engine of [MsgHatch](https://github.com/biliktamas79/MsgHatch), on Fluid. The package implements `ITemplateEngine<TPayload>` of `MsgHatch.Templates` with loops, conditions, filters, and nested properties. The engine reads the templates through the template selector of `MsgHatch.Templates`, so the stores and the fallback are the same as for the placeholder engine.

## Install

```shell
dotnet add package MsgHatch.Templates.Liquid
```

## Setup

The package has no setup method. A registration selects the engine with `LiquidTemplates.Engine`, for example on the email channel of `MsgHatch.Channels.Email`:

[//]: # (snippet: email)
```csharp
.WithPayload<OrderEmail, OrderEmailLoader>(p => p.AsEmail("OrderEmail", LiquidTemplates.Engine))
```

The payload type of a Liquid template needs no attribute. A template reads its properties by name, for example `{{ OrderNumber }}`, `{% for line in Lines %}`, and `{% if Total > 100 %}`. An html part encodes each value.

A template reads the members of the types of the assembly of the payload only, also through a property, a collection, or the values of a dictionary of the payload (D385). A type of another assembly, for example of the .NET runtime, of MsgHatch, or of a library, gives `Errors.TemplateInvalid` at render. When the payload has a property with a type of another assembly of the host, for example a contracts assembly, the registration adds that assembly with `LiquidTemplates.EngineWith(typeof(Money).Assembly)` in place of `LiquidTemplates.Engine`. Add only the assemblies of your own types.

## Partials

A template renders a partial of the template store with `render` and a name in quotes, for example `{% render 'footer' %}` (D363, D364). A partial is a template of the message type `Partials` of `MsgHatch.Templates`. Its part is the name of the partial, and its kind is the kind of the part that renders it. So an html body reads `Partials.{language}.footer.html`, and a text body reads `Partials.{language}.footer.txt`. The template selector finds a partial with the same fallback as a part: the store of the tenant and the shared store, the company folder of the request, and the default language. So a company can change only its layout. The name of a partial is ASCII letters, digits, and `_`, and starts with a letter.

The engine has no layout tag and no `include` tag (D390). A layout is a partial that a body renders with its captured text. The layout `Partials.en.layout.html`:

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

A missing partial, a partial that does not parse, and partials that render partials deeper than 100 levels give `Errors.TemplateInvalid` at render. A failed read of a template store gives the error of the store. The steps and the output of the partials count against the limits of the part that renders them. A partial reaches each message type that renders it, so a bad partial breaks more emails than a bad template of one message type. The template commands check a saved partial with this engine.

A render stops after 100,000 steps, or when its output, a captured text, or a value of `assign` is longer than 1,000,000 characters, with `Errors.TemplateInvalid` (D386). An exception of the .NET runtime in a filter, for example the `FormatException` of `{{ 1.5 | format_number: 'X' }}`, also gives `Errors.TemplateInvalid`, with the name of the exception type and no value of the payload (D385). An exception of the payload code or of a template store reaches the caller, also when the .NET runtime throws it for them. A cancelled token of the render stops it with an `OperationCanceledException`. The engine limits no other memory of a render: a template can still make large values in memory, for example with a large range such as `(1..10000000)`, with `capture` or `append` in a loop, or with `replace`. So a template author is trusted as an operator of the host (D361). Give the role that edits templates through the endpoints of `MsgHatch.Templates.AspNetCore`, for example `TemplateAdmin` of the example app, only to such people.

The package has no options.

## Version history

### 0.16.1 (2026-12-03)

- An exception of the .NET runtime in a filter, for example a number format that .NET refuses, gives `Errors.TemplateInvalid` with the name of the exception type (H-6). Before, it reached the caller as an exception of the payload code, so the inbox tried the message again. An exception of the payload code or of a template store still reaches the caller.
- A template reads the members of the value type of a dictionary of the payload, for example `{{ NotesByAuthor.Ann.Text }}` (H-12). Before, the value type was not a member type, so the template gave `Errors.TemplateInvalid`.

### 0.16.0 (2026-12-02)

- Breaking: a template reads the members of the types of the assembly of the payload only. Before, it read the members of each type that the payload reached, except the types of the namespaces `System`, for example a type of MsgHatch or of a library. `LiquidTemplates.EngineWith(assemblies)` adds the assemblies of the host (D385).
- A value of `assign` that is longer than 1,000,000 characters gives `Errors.TemplateInvalid`, also from a filter that Fluid does not limit, for example `escape` or `url_encode` (D386).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.14.0 (2026-12-02)

- Breaking: the engine uses `Fluid.Core` 3 (D362). A template renders a value with no filter as Liquid does: a `DateTimeOffset` as `2030-03-04 18:00:00 +0000` (before: `2030-03-04 18:00:00Z`), a `DateOnly` as `2030-03-04` (before: `03/04/2030`), and `%Z` of the filter `date` as the name of the time zone, for example `UTC` (before: `+00:00`). A template that formats a date with the filter `date` or `format_date` and no `%Z` renders the same text.
- A captured text longer than 1,000,000 characters gives `Errors.TemplateInvalid`, also when the template does not write it (D361).
- A template renders the partials of the template store with `render` (D363, D364). A partial is a template of the message type `Partials` of `MsgHatch.Templates` 0.14.0, with the fallback of the store of the tenant, the company folder, and the default language. A missing partial gives `Errors.TemplateInvalid` at render, and a failed read of a template store gives the error of the store.
- Breaking: a text with an `include` tag gives `Errors.TemplateInvalid` at prepare and an issue at the check (D390). Before, an `include` tag and a `render` tag gave `Errors.TemplateInvalid` at render.

### 0.12.0 (2026-12-01)

- A render whose output is longer than 1,000,000 characters gives `Errors.TemplateInvalid` (D361). The engine limits no other memory of a render, so a template author is trusted as an operator of the host.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Fluid.Core` within the major 2 at the time of the pack, not on 2.41.1. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Liquid template engine on Fluid with `LiquidTemplates.Engine`, with the template check and the render of a draft for the preview.
