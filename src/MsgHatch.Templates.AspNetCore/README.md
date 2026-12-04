# MsgHatch.Templates.AspNetCore

The ASP.NET Core HTTP endpoints of the template management API of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The endpoints call `ITemplateQueries` and `ITemplateCommands` of `MsgHatch.Templates`, as minimal API endpoints with a source-generated request delegate: the list, the read, the write, the delete, and the preview of a template.

A write changes the template store of the host. Protect the endpoints with an authorization policy.

## Install

```shell
dotnet add package MsgHatch.Templates.AspNetCore
```

## Setup

The host selects a template store of `MsgHatch.Templates` that can write, for example `UseFileTemplates`, and then maps the endpoints:

[//]: # (snippet: setup)
```csharp
app.MapMsgHatchTemplates()
    .RequireAuthorization("TemplateAdmin");
```

The default prefix is `/templates`, and `MapMsgHatchTemplates("/admin/templates")` sets another one. The HTTP client of `MsgHatch.Templates.Api.Client` calls the same routes.

## Tenants

A route uses the template store of the tenant of the query value `tenantId` only when the host allows it (D369). `MapMsgHatchTemplates` takes options with `CanAccess`, a function of the caller, the tenant or null, and a cancellation token:

[//]: # (snippet: tenants)
```csharp
app.MapMsgHatchTemplates(configure: o => o.CanAccess = (caller, tenant, ct) =>
        ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
    .RequireAuthorization("TemplateAdmin");
```

With no `CanAccess`, a request with `tenantId` gives 403 `Rejected`, and a request with no `tenantId` runs as before, so a host with no tenants needs no setup. With `CanAccess`, each request asks it, also a request with no tenant, which gives null. A refusal gives 403 `Rejected`, and a `tenantId` that is not valid, or a second `tenantId`, gives 400 before the function. When the host registers `ITenantSource`, a `tenantId` that its `ContainsAsync` does not find gives 404 `NotFound` before the route resolves a service, so an unknown tenant makes no service and no file. The options are code only, with no configuration section:

[//]: # (options: TemplateEndpointOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `CanAccess` | `Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>?` | none | Gives true when the caller may use the data of the tenant, or of no tenant for null. With no function, a `tenantId` gives 403. |

## Version history

### 0.18.0 (2026-12-04)

- An error of the new types `Errors.Unauthenticated` and `Errors.CredentialsUnavailable` of `MsgHatch.Domain` gives the status 503 with its `errorType` (D440). A 401 tells a client that the server refused its own token, so the credential errors of a channel never give 401.

### 0.16.1 (2026-12-03)

- A request body with the content type `application/json` and a charset that .NET does not know, for example `charset=bogus`, gives 415 and calls no service (H-10). Before, it gave 500.

### 0.16.0 (2026-12-02)

- Breaking: the template endpoints write the `version` of a template as a JSON string, and read a string or a number (D374).
- Breaking: A query with two `tenantId` values gives 400 `ValidationFailed` before `CanAccess`. Version 0.15.0 read them as one text with a comma (D385).
- Breaking: A request body has at most 8 MiB, and a larger body gives 413 before the route reads it. Kestrel allowed 30 MB (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.15.0 (2026-12-02)

- Breaking: a route with the query value `tenantId` gives 403 `Rejected` when the host gives no `CanAccess` (D369). `MapMsgHatchTemplates` takes the last parameter `configure` with `TemplateEndpointOptions.CanAccess`, a function of the caller, the tenant or null, and a cancellation token, and a request with no `tenantId` runs as before, so a host with no tenants changes nothing. With a function, each request asks it, also a request with no tenant, and a refusal gives 403. A `tenantId` that is not valid gives 400 before the function.
- The problem details of a server error have one fixed `detail`: for `Unavailable`, `Exception`, and `SerializationFailed`, and for each error with an exception (D367). The message of such an error can have the text of an exception, for example a file path or a value of a key. Each other error keeps its message as the detail.
- When the host registers `ITenantSource`, a route asks its `ContainsAsync` for the query value `tenantId` before it resolves a keyed service (D370). A tenant that the source does not find gives 404 `NotFound`, so it makes no service and no file. An error of the source gives that error.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that gives the HTTP status of an error type, so it has no code that it does not call. The API and the behavior do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the HTTP endpoints of the template management API with the preview of a template, with `MapMsgHatchTemplates`.
