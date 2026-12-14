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

The editor sends the whole text to the host with each key. In Interactive Server, the hub of the circuit ends the circuit for a message above its default limit of 32 KB, so the first key in a larger text closes the page. A host with larger texts sets the limit with `AddInteractiveServerComponents().AddHubOptions(o => o.MaximumReceiveMessageSize = 4 * 1024 * 1024)`, which holds a text of 1,000,000 characters in UTF-8. The limit applies to each circuit of the host, so a host raises it only when its admin pages require the page policy (D358, D585).

When another person saved the template first, a save keeps your text in the editor and offers "Load the stored version" and "Save my text over it". The second button saves your text over the stored version, or as a new template when the other person deleted it (D584).
