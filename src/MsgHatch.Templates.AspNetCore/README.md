# MsgHatch.Templates.AspNetCore

The ASP.NET Core HTTP endpoints of the template management API of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The endpoints call `ITemplateQueries` and `ITemplateCommands` of `MsgHatch.Templates`, as minimal API endpoints with a source-generated request delegate: the list, the read, the write, the delete, and the preview of a template, and the read, the write, and the delete of a static file.

A write changes the template store of the host. Protect the endpoints with an authorization policy.

## Install

```shell
dotnet add package MsgHatch.Templates.AspNetCore
```

## Quick start

The host selects a template store of `MsgHatch.Templates` that can write, for example `UseFileTemplates`, and then maps the endpoints:

[//]: # (snippet: setup)
```csharp
app.MapMsgHatchTemplates()
    .RequireAuthorization("TemplateAdmin");
```

The default prefix is `/templates`, and `MapMsgHatchTemplates("/admin/templates")` sets another one. The HTTP client of `MsgHatch.Templates.Api.Client` calls the same routes.

The group requires authorization, also when the host does not call `RequireAuthorization`, so the default policy of the host applies. The policy that the host adds on the returned group also applies. A host with no authorization services serves no route of the group. A host that wants anonymous routes, for example a test host, calls `.AllowAnonymous()` on the returned group.

## Static files

The routes `{prefix}/files/{language}/{name}` read, save, and delete the bytes of one static file of the template folders, for example `Attachments/en.terms.pdf`. They take the query values `companyId` and `tenantId` as the other routes do. A `GET` gives the bytes as `application/octet-stream`, with the version of the file as its `ETag`. A `PUT` takes the bytes as `application/octet-stream` and the expected version in the query value `version`, 0 for a new file, and gives the saved entry as JSON. Another content type gives 415. A body has at most `MaxFileBytes` of `TemplateFileOptions` of `MsgHatch.Templates`, by default 10 MiB, and a larger body gives 413. A `DELETE` gives 204. The list route gives each static file with the message type `Attachments` and the kind `File`. The other routes keep a body limit of 8 MiB, and take only JSON.

## Tenants

A route uses the template store of the tenant of the query value `tenantId` only when the host allows it. `MapMsgHatchTemplates` takes options with `CanAccess`, a function of the caller, the tenant or null, and a cancellation token:

[//]: # (snippet: tenants)
```csharp
app.MapMsgHatchTemplates(configure: o => o.CanAccess = (caller, tenant, ct) =>
        ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
    .RequireAuthorization("TemplateAdmin");
```

With no `CanAccess`, a request with `tenantId` gives 403 `Rejected`, and a request with no `tenantId` runs as before, so a host with no tenants needs no setup. With `CanAccess`, each request asks it, also a request with no tenant, which gives null. A refusal gives 403 `Rejected`, and a `tenantId` that is not valid, or a second `tenantId`, gives 400 before the function. When the host registers `ITenantSource`, a `tenantId` that its `ContainsAsync` does not find gives 404 `NotFound` before the route resolves a service, so an unknown tenant makes no service and no file. The options are code only, with no configuration section:

## Options

The options of `MapMsgHatchTemplates` are code only, with no configuration section. The snippet of the section Tenants sets `CanAccess`:

[//]: # (options: TemplateEndpointOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `CanAccess` | `Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>?` | none | Gives true when the caller may use the data of the tenant, or of no tenant for null. With no function, a `tenantId` gives 403. |

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Templates.Api.Contracts](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Api.Contracts)
- [MsgHatch.Templates.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.Api.Client)
- [MsgHatch.Templates](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates)
