# MsgHatch.Templates.Api.Contracts

The HTTP contracts of the template management API of [MsgHatch](https://github.com/biliktamas79/MsgHatch): the request and response bodies, their mappings to the types of `MsgHatch.Templates`, and their source-generated JSON context.

The endpoints of `MsgHatch.Templates.AspNetCore` and the client of `MsgHatch.Templates.Api.Client` share these bodies. The package has no HTTP concern, no setup method, and no options.

## Install

```shell
dotnet add package MsgHatch.Templates.Api.Contracts
```

## Version history

### 0.16.0 (2026-12-02)

- Breaking: the `version` of `TemplateSaveRequest`, `TemplateEntryResponse`, and `TemplateResponse` is a JSON string, for example `"638000000000000001"`, because a JavaScript client rounds a number above 2^53 (D374). A request can also give it as a number. The C# type stays `long`.
- Breaking: `TemplateEndpointJson` reads an enum value only as its name, so an integer, also an integer in a string, is invalid JSON and gives 400 (D385).
- `TemplatePartResponse` compares the items of its list in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, it compared the list by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the bodies of the template management API with their JSON context.
