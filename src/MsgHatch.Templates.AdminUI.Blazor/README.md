# MsgHatch.Templates.AdminUI.Blazor

The Blazor admin pages of the templates of [MsgHatch](https://github.com/biliktamas79/MsgHatch): the list, the view, and the edit page of a template, with the preview of a draft with the sample payload of its registration. The edit page has an extension point for the editor of each engine, and a plain text editor for the others.

A Razor class library: your Blazor host maps its pages.

The pages call `ITemplateQueries` and `ITemplateCommands` of the host, usually the HTTP client of `MsgHatch.Templates.Api.Client`. The pages use the layout of `MsgHatch.AdminUI.Blazor`. A page sets no render mode (D239), so the host sets Interactive Server or Interactive WebAssembly for the whole app, for example `<Routes @rendermode="InteractiveServer" />` in `App.razor`. When the host sets a render mode only on its own pages, the admin pages render as static HTML, and their buttons do nothing. A page loads its data only in an interactive render: a prerender makes no API call, and a host with no interactive render mode shows no data (I-9, I-10).

## Install

```shell
dotnet add package MsgHatch.Templates.AdminUI.Blazor
```

## Setup

The host selects the API client, for example `UseTemplateApiClient` of `MsgHatch.Templates.Api.Client` with `MsgHatchRoles.None`, and adds the pages:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchTemplatesAdminUI();
```

The host maps the pages with the assembly of `TemplateAdminRoutes` as an additional assembly of its router, and registers the policy `AdminUIPolicy.Name` of each page, as `MsgHatch.AdminUI.Blazor` describes. `AddTemplateEditor<TEditor>(engine)` registers the editor of one engine, for example `AddLiquidTemplateEditor` of `MsgHatch.Templates.Liquid.AdminUI.Blazor`. An editor derives from `TemplateEditorBase`. The package has no options.
