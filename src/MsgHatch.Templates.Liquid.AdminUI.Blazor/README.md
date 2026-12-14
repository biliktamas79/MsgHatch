# MsgHatch.Templates.Liquid.AdminUI.Blazor

The Liquid template editor of the template admin pages of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The editor highlights the Liquid syntax, and shows the problems of the template check of the API host at their line and column.

A Razor class library: your Blazor host renders its editor in the template pages of `MsgHatch.Templates.AdminUI.Blazor`.

The editor runs in the render mode of the template pages, so the host sets an interactive render mode for the whole app, as the README of `MsgHatch.Templates.AdminUI.Blazor` describes (I-10).

## Install

```shell
dotnet add package MsgHatch.Templates.Liquid.AdminUI.Blazor
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchTemplatesAdminUI()
    .AddLiquidTemplateEditor();
```

`AddLiquidTemplateEditor` registers the editor for the engine `liquid` of `MsgHatch.Templates.Liquid`, and `TimeProvider.System` when the host has no time provider. The host loads the bundle of the scoped styles `{assembly}.styles.css`. The package has no options.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Templates.Liquid](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Liquid)
- [MsgHatch.Templates.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.AdminUI.Blazor)
