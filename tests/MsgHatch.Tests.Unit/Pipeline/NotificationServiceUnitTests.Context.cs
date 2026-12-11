using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Pipeline;

public sealed partial class NotificationServiceUnitTests
{
    public static TheoryData<string, MessageContext> InvalidContextRows => new()
    {
        { "the message id Guid.Empty (A-4)", new MessageContext(Guid.Empty) },
        { "the tenant default(TenantId) (B-13)", new MessageContext(Guid.NewGuid(), default(TenantId)) },
    };

    [Theory]
    [MemberData(nameof(InvalidContextRows))]
    public async Task AcceptAsync_InvalidContext_GivesValidationFailedAndStoresNothing(string row, MessageContext context)
    {
        // Arrange
        await using var provider = _doubles.Build(_time);

        // Act
        var accepted = await AcceptAsync(provider, new TestEvent("text"), context);

        // Assert
        Assert.Equal((row, FailureTypes.ValidationFailed), (row, accepted.Failure?.Type));
        _ = _doubles.Inbox(TenantKey.None).DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Theory]
    [MemberData(nameof(InvalidContextRows))]
    public async Task ProcessAsync_InvalidContext_GivesValidationFailedAndRoutesNothing(string row, MessageContext context)
    {
        // Arrange
        await using var provider = _doubles.Build(_time);

        // Act
        var result = await ProcessAsync(provider, context);

        // Assert
        Assert.Equal((row, FailureTypes.ValidationFailed), (row, result.Failure?.Type));
        _ = _doubles.Router(TenantKey.None).DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
        _ = _doubles.Store(TenantKey.None).DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Theory]
    [MemberData(nameof(InvalidContextRows))]
    public async Task PreviewAsync_InvalidContext_GivesValidationFailedAndRoutesNothing(string row, MessageContext context)
    {
        // Arrange
        await using var provider = _doubles.Build(_time);
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<INotificationService>();

        // Act
        var results = await service.PreviewAsync(new TestEvent("text"), context, routes: null, Ct);

        // Assert
        Assert.Equal((row, FailureTypes.ValidationFailed), (row, results.Failure?.Type));
        _ = _doubles.Router(TenantKey.None).DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
    }
}
