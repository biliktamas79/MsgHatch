using Microsoft.Extensions.Logging;

namespace MsgHatch.Templates.Management;

/// <summary>
/// The log events of the template queries and commands, with event ids of the email area 2000 to 2099 (section 4.16). An
/// event holds the meaningless ids of its fact (D37): the tenant, the message type, and the company id of the template scope.
/// No event holds a template text or the message of an issue.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 2017, Level = LogLevel.Debug,
        Message = "Template queries of tenant {Tenant} listed {Count} templates of {MessageType} for the company {CompanyId} in {ElapsedMs} ms")]
    public static partial void GetTemplatesSucceeded(this ILogger logger, int count, string? messageType, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2018,
        Message = "Template queries of tenant {Tenant} failed to list the templates of {MessageType} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetTemplatesFailed(
        this ILogger logger, LogLevel level, string? messageType, string? companyId, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2019, Level = LogLevel.Debug,
        Message = "Template queries of tenant {Tenant} read the {Language} {Part} template of {MessageType} for the company {CompanyId} in {ElapsedMs} ms")]
    public static partial void GetTemplateSucceeded(this ILogger logger, string messageType, string language, string part, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2020,
        Message = "Template queries of tenant {Tenant} failed to read the {Language} {Part} template of {MessageType} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetTemplateFailed(
        this ILogger logger, LogLevel level, string messageType, string language, string part, string? companyId, string? tenant, double elapsedMs, int errorCode,
        string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2021, Level = LogLevel.Debug,
        Message = "Template queries of tenant {Tenant} listed {Count} declared parts of {MessageType} in {ElapsedMs} ms")]
    public static partial void GetTemplatePartsSucceeded(this ILogger logger, int count, string? messageType, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2022,
        Message = "Template queries of tenant {Tenant} failed to list the declared parts of {MessageType} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetTemplatePartsFailed(
        this ILogger logger, LogLevel level, string? messageType, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2023, Level = LogLevel.Debug,
        Message = "Template queries of tenant {Tenant} checked a {Language} {Part} draft of {MessageType} for the company {CompanyId} with {IssueCount} issues in {ElapsedMs} ms")]
    public static partial void CheckTemplateSucceeded(
        this ILogger logger, string messageType, string language, string part, int issueCount, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2024,
        Message = "Template queries of tenant {Tenant} failed to check a {Language} {Part} draft of {MessageType} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void CheckTemplateFailed(
        this ILogger logger, LogLevel level, string messageType, string language, string part, string? companyId, string? tenant, double elapsedMs, int errorCode,
        string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2029, Level = LogLevel.Debug,
        Message = "Template queries of tenant {Tenant} rendered {PreviewCount} previews of a {Language} {Part} draft of {MessageType} for the company {CompanyId} in {ElapsedMs} ms")]
    public static partial void PreviewTemplateSucceeded(
        this ILogger logger, string messageType, string language, string part, int previewCount, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2030,
        Message = "Template queries of tenant {Tenant} failed to preview a {Language} {Part} draft of {MessageType} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void PreviewTemplateFailed(
        this ILogger logger, LogLevel level, string messageType, string language, string part, string? companyId, string? tenant, double elapsedMs, int errorCode,
        string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2025, Level = LogLevel.Debug,
        Message = "Template commands of tenant {Tenant} saved the {Language} {Part} template of {MessageType} for the company {CompanyId} as version {Version} in {ElapsedMs} ms")]
    public static partial void SaveTemplateSucceeded(
        this ILogger logger, string messageType, string language, string part, long version, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2026,
        Message = "Template commands of tenant {Tenant} failed to save the {Language} {Part} template of {MessageType} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void SaveTemplateFailed(
        this ILogger logger, LogLevel level, string messageType, string language, string part, string? companyId, string? tenant, double elapsedMs, int errorCode,
        string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2027, Level = LogLevel.Debug,
        Message = "Template commands of tenant {Tenant} deleted the {Language} {Part} template of {MessageType} for the company {CompanyId} in {ElapsedMs} ms")]
    public static partial void DeleteTemplateSucceeded(this ILogger logger, string messageType, string language, string part, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2028,
        Message = "Template commands of tenant {Tenant} failed to delete the {Language} {Part} template of {MessageType} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void DeleteTemplateFailed(
        this ILogger logger, LogLevel level, string messageType, string language, string part, string? companyId, string? tenant, double elapsedMs, int errorCode,
        string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2039, Level = LogLevel.Debug,
        Message = "Template queries of tenant {Tenant} read the {Language} static file {Name} with {Bytes} bytes for the company {CompanyId} in {ElapsedMs} ms")]
    public static partial void GetTemplateFileSucceeded(this ILogger logger, string language, string name, int bytes, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2040,
        Message = "Template queries of tenant {Tenant} failed to read the {Language} static file {Name} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetTemplateFileFailed(
        this ILogger logger, LogLevel level, string language, string name, string? companyId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);

    [LoggerMessage(
        EventId = 2041, Level = LogLevel.Debug,
        Message = "Template commands of tenant {Tenant} saved the {Language} static file {Name} with {Bytes} bytes for the company {CompanyId} as version {Version} in {ElapsedMs} ms")]
    public static partial void SaveTemplateFileSucceeded(
        this ILogger logger, string language, string name, int bytes, long version, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2042,
        Message = "Template commands of tenant {Tenant} failed to save the {Language} static file {Name} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void SaveTemplateFileFailed(
        this ILogger logger, LogLevel level, string language, string name, string? companyId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);

    [LoggerMessage(
        EventId = 2043, Level = LogLevel.Debug,
        Message = "Template commands of tenant {Tenant} deleted the {Language} static file {Name} for the company {CompanyId} in {ElapsedMs} ms")]
    public static partial void DeleteTemplateFileSucceeded(this ILogger logger, string language, string name, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2044,
        Message = "Template commands of tenant {Tenant} failed to delete the {Language} static file {Name} for the company {CompanyId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void DeleteTemplateFileFailed(
        this ILogger logger, LogLevel level, string language, string name, string? companyId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);
}
