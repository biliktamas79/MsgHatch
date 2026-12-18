# MsgHatch.Templates.AdminUI.Blazor

The Blazor admin pages of the templates of [MsgHatch](https://github.com/biliktamas79/MsgHatch): the list, the view, and the edit page of a template, with the preview of a draft with the sample payload of its registration, and the page "Template files" of the static attachment files. The edit page has an extension point for the editor of each engine, and a plain text editor for the others.

A Razor class library: your Blazor host maps its pages.

The pages call `ITemplateQueries` and `ITemplateCommands` of the host, usually the HTTP client of `MsgHatch.Templates.Api.Client`. The pages use the layout of `MsgHatch.AdminUI.Blazor`. A page sets no render mode, so the host sets Interactive Server or Interactive WebAssembly for the whole app, for example `<Routes @rendermode="InteractiveServer" />` in `App.razor`. When the host sets a render mode only on its own pages, the admin pages render as static HTML, and their buttons do nothing. A page loads its data only in an interactive render: a prerender makes no API call, and a host with no interactive render mode shows no data.

## Install

```shell
dotnet add package MsgHatch.Templates.AdminUI.Blazor
```

## Quick start

The host selects the API client, for example `UseTemplateApiClient` of `MsgHatch.Templates.Api.Client` with `MsgHatchRoles.None`, and adds the pages:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchTemplatesAdminUI();
```

The host maps the pages with the assembly of `TemplateAdminRoutes` as an additional assembly of its router, and registers the policy `AdminUIPolicy.Name` of each page, as `MsgHatch.AdminUI.Blazor` describes. `AddTemplateEditor<TEditor>(engine)` registers the editor of one engine, for example `AddLiquidTemplateEditor` of `MsgHatch.Templates.Liquid.AdminUI.Blazor`. An editor derives from `TemplateEditorBase`. The package has no options.

The editor sends the whole text to the host with each key, and the message holds the text two times: as the value of the event and as the value of the field. In Interactive Server, the hub of the circuit ends the circuit for a message above its default limit of 32 KB, so the first key in a text above about 16 KB closes the page. A host with larger texts sets the limit with `AddInteractiveServerComponents().AddHubOptions(o => o.MaximumReceiveMessageSize = 4 * 1024 * 1024)`. The limit must be more than two times the size of the text in UTF-8 with its JSON escapes, so 4 MiB holds an ASCII text of about 1,000,000 characters, or a text of about 650,000 characters with 3 bytes each in UTF-8, for example Chinese. The limit applies to each circuit of the host, so a host raises it only when its admin pages require the page policy.

The page "Template files" at `TemplateAdminRoutes.Files`, `/msghatch/template-files`, lists the static files of the folders `Attachments` with filters for the language and the company. It uploads a file with `InputFile`, downloads a file through the connection of the page with `AdminDownloads` of `MsgHatch.AdminUI.Blazor`, so no address with the token of the API reaches the browser, and asks before a delete. An upload with the name, the language, and the company of a stored file replaces it. The page reads at most `MaxFileBytes` of the section `MsgHatch:TemplateFiles` of its host, by default 10 MiB, so a host of the pages sets the same value as the host of the API. The browser sends the file in messages within the limit of the hub of the circuit.

When another person saved the template first, a save keeps your text in the editor and offers "Load the stored version" and "Save my text over it". The second button saves your text over the stored version, or as a new template when the other person deleted it.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Templates.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Api.Client)
- [MsgHatch.Templates.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.AspNetCore)
- [MsgHatch.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.AdminUI.Blazor)
- [MsgHatch.Templates.Liquid.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Liquid.AdminUI.Blazor)
