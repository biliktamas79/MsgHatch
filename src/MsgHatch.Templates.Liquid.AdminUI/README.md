# MsgHatch.Templates.Liquid.AdminUI

The Liquid template editor of the template admin pages of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The editor highlights the Liquid syntax, and shows the problems of the template check of the API host at their line and column.

The editor runs in the render mode of the template pages, so the host sets an interactive render mode for the whole app, as the README of `MsgHatch.Templates.AdminUI` describes (I-10).

## Install

```shell
dotnet add package MsgHatch.Templates.Liquid.AdminUI
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchTemplatesAdminUI()
    .AddLiquidTemplateEditor();
```

`AddLiquidTemplateEditor` registers the editor for the engine `liquid` of `MsgHatch.Templates.Liquid`, and `TimeProvider.System` when the host has no time provider. The host loads the bundle of the scoped styles `{assembly}.styles.css`. The package has no options.

## Version history

### 0.16.1 (2026-12-03)

- The Liquid editor tokenizes a text one time, merges the text spans and the HTML spans in one pass, and finds the issues of a text one time until the text changes (I-5). One keystroke in a Liquid email of 2,000 lines takes about 0.17 s, and no longer about 21 s.
- The Liquid editor shows the delimiters and the filter names in the colors `--bs-info-text-emphasis` and `--bs-success-text-emphasis` of Bootstrap, in place of `--bs-purple` and `--bs-teal`, which had a contrast of about 2.1:1 to 2.4:1. The new colors have enough contrast in the light and the dark mode (I-15, D266).
- The README says that the host sets an interactive render mode for the whole app, because a page sets no render mode (I-10).

### 0.16.0 (2026-12-02)

- Breaking: each component is sealed (D380). A host uses the pages and does not derive from them.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the Liquid template editor with `AddLiquidTemplateEditor`.
