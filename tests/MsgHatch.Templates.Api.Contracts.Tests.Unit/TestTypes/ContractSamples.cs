namespace MsgHatch.Templates.Api.Contracts.Tests.Unit.TestTypes;

/// <summary>
/// One record of each body of the package with its literal JSON (D549). A test writes the record and reads the JSON, so a
/// rename of a member or a change of its JSON name fails a test.
/// </summary>
public static class ContractSamples
{
    private const long _version = 638_000_000_000_000_001;

    public static (TemplateSaveRequest Record, string Json) TemplateSaveRequest() =>
        (new TemplateSaveRequest("Hello {{ name }}", _version), """{"text":"Hello {{ name }}","version":"638000000000000001"}""");

    public static (TemplateCheckRequest Record, string Json) TemplateCheckRequest() =>
        (new TemplateCheckRequest("Hello {{ name }}"), """{"text":"Hello {{ name }}"}""");

    public static (TemplatePreviewRequest Record, string Json) TemplatePreviewRequest() =>
        (new TemplatePreviewRequest("Hello {{ name }}"), """{"text":"Hello {{ name }}"}""");

    public static (TemplateEntryResponse Record, string Json) TemplateEntryResponse() =>
        (new TemplateEntryResponse { MessageType = "OrderShipped", Language = "hu", CompanyId = "acme-1", Part = "body", Kind = TemplatePartKind.Html, Version = _version, VersionText = "v3" },
            """{"messageType":"OrderShipped","language":"hu","companyId":"acme-1","part":"body","kind":"Html","version":"638000000000000001","versionText":"v3"}""");

    public static (TemplateResponse Record, string Json) TemplateResponse() =>
        (new TemplateResponse
        {
            MessageType = "OrderShipped",
            Language = "hu",
            CompanyId = null,
            Part = "subject",
            Kind = TemplatePartKind.PlainText,
            Version = _version,
            Text = "Hello {{ name }}",
            VersionText = null,
        },
            """{"messageType":"OrderShipped","language":"hu","companyId":null,"part":"subject","kind":"PlainText","version":"638000000000000001","text":"Hello {{ name }}","versionText":null}""");

    public static (TemplateIssueResponse Record, string Json) TemplateIssueResponse() =>
        (new TemplateIssueResponse { Message = "Unknown filter", Line = 2, Column = null }, """{"message":"Unknown filter","line":2,"column":null}""");

    public static (TemplatePartResponse Record, string Json) TemplatePartResponse() =>
        (new TemplatePartResponse { MessageType = "OrderShipped", Part = "body", Kind = TemplatePartKind.Html, Engines = ["liquid", "plain"], HasSample = true },
            """{"messageType":"OrderShipped","part":"body","kind":"Html","engines":["liquid","plain"],"hasSample":true}""");

    public static (TemplatePreviewResponse Record, string Json) TemplatePreviewResponse() =>
        (new TemplatePreviewResponse { Registration = "Email:OrderShipped", Text = "Hello Anna" }, """{"registration":"Email:OrderShipped","text":"Hello Anna"}""");
}
