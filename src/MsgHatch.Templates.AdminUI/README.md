# MsgHatch.Templates.AdminUI

The Blazor admin pages of the templates of [MsgHatch](https://github.com/biliktamas79/MsgHatch): the list, the view, and the edit page of a template, with the preview of a draft with the sample payload of its registration. The edit page has an extension point for the editor of each engine, and a plain text editor for the others.

The pages call `ITemplateQueries` and `ITemplateCommands` of the host, usually the HTTP client of `MsgHatch.Templates.Api.Client`. The pages use the layout of `MsgHatch.AdminUI`. A page sets no render mode (D239), so the host sets Interactive Server or Interactive WebAssembly for the whole app, for example `<Routes @rendermode="InteractiveServer" />` in `App.razor`. When the host sets a render mode only on its own pages, the admin pages render as static HTML, and their buttons do nothing. A page loads its data only in an interactive render: a prerender makes no API call, and a host with no interactive render mode shows no data (I-9, I-10).

## Install

```shell
dotnet add package MsgHatch.Templates.AdminUI
```

## Setup

The host selects the API client, for example `UseTemplateApiClient` of `MsgHatch.Templates.Api.Client` with `MsgHatchRoles.None`, and adds the pages:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchTemplatesAdminUI();
```

The host maps the pages with the assembly of `TemplateAdminRoutes` as an additional assembly of its router, and registers the policy `AdminUIPolicy.Name` of each page, as `MsgHatch.AdminUI` describes. `AddTemplateEditor<TEditor>(engine)` registers the editor of one engine, for example `AddLiquidTemplateEditor` of `MsgHatch.Templates.Liquid.AdminUI`. An editor derives from `TemplateEditorBase`. The package has no options.

## Version history

### 0.16.1 (2026-12-03)

- Each page cancels its calls when it closes, and makes no navigation after a call that its close cancelled (D384).
- A page loads its data only when `RendererInfo.IsInteractive` is true, so a prerender makes no API call, and the page loads its data one time (I-9).
- `HighlightedTextArea` catches a failed import of its JavaScript module, and works with no sync of the scroll, so the failed import does not end the circuit (I-14).
- The pages check a message type with `MessageType.Create`, so the error text of a name that breaks the rule is the text of the domain (I-19).
- The edit page of a template has a `NavigationLock`: before a navigation that loses the changes that are not saved, the page asks with the `confirm` function of the browser, and the browser asks before a reload or a close of the tab. A confirmed delete opens the list with no second question (I-21).
- The README says that the host sets an interactive render mode for the whole app, because a page sets no render mode (I-10).
- `HighlightedTextArea` keeps the scroll of the highlighted layer in step after each render, and both layers keep the space of a scrollbar (I-6). Before, the layer synced only on a scroll, and the scrollbar of the text area made its lines wrap at another width, so the caret was on another letter of the highlighted text.

### 0.16.0 (2026-12-02)

- Breaking: each component is sealed, also `TemplateEditPage` (D380). A host uses the pages and does not derive from them. A template editor still derives from the abstract `TemplateEditorBase`.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.12.0 (2026-12-01)

- Breaking: each page has `[Authorize(Policy = AdminUIPolicy.Name)]` of `MsgHatch.AdminUI` (D358). The host registers the policy, and its router uses `AuthorizeRouteView`.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the template list, view, and edit pages with the preview, and the editor extension point, with `AddMsgHatchTemplatesAdminUI`.
