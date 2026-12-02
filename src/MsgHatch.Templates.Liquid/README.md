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

The payload type of a Liquid template needs no attribute. A template reads its properties by name, for example `{{ OrderNumber }}`, `{% for line in Lines %}`, and `{% if Total > 100 %}`. An html part encodes each value. A template renders a partial of the template store with `render` and a name in quotes, for example `{% render 'footer' %}`: an html part reads `Partials.{language}.footer.html`, and a text part `Partials.{language}.footer.txt`. The engine has no `include` tag (D390).

A render stops after 100,000 steps, or when its output or a captured text is longer than 1,000,000 characters, with `Errors.TemplateInvalid`. The engine limits no other memory of a render: a template can still make large values in memory, for example with a large range such as `(1..10000000)`, with `capture` or `append` in a loop, or with `replace`. So a template author is trusted as an operator of the host (D361). Give the role that edits templates through the endpoints of `MsgHatch.Templates.AspNetCore`, for example `TemplateAdmin` of the example app, only to such people.

The package has no options.

## Version history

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
