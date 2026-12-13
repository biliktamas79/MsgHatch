using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Caching;
using MsgHatch.Subscriptions.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.Core;

namespace MsgHatch.Subscriptions.Tests.Unit.Caching;

/// <summary>
/// The caching wrapper of the subscription store (section 4.15, D38, D553), with a substitute for the store and a recording
/// cache backend, built with the setup methods.
/// </summary>
public sealed class SubscriptionStoreCachingWrapperUnitTests
{
    private const string _t1 = "msghatch:sub:t:t1";

    private static readonly TenantKey _keyT1 = TenantKey.For(new TenantId("t1"));
    private static readonly MessageType _a = new("A");
    private static readonly CompanyId _acmeId = new("100");
    private static readonly CompanyId _globexId = new("200");
    private static readonly UserId _user1Id = new("1");
    private static readonly UserId _user2Id = new("2");
    private static readonly Subscription _default = TestSubscriptions.A();
    private static readonly Subscription _acme = TestSubscriptions.A(owner: SubscriptionOwner.ForCompany(_acmeId));
    private static readonly Subscription _globex = TestSubscriptions.A(owner: SubscriptionOwner.ForCompany(_globexId));
    private static readonly Subscription _user1 = TestSubscriptions.A(owner: SubscriptionOwner.ForUser(_user1Id));
    private static readonly Subscription _user2 = TestSubscriptions.A(owner: SubscriptionOwner.ForUser(_user2Id));
    private static readonly Dictionary<Guid, string> _names = new()
    {
        [_default.Id] = "default", [_acme.Id] = "acme", [_globex.Id] = "globex", [_user1.Id] = "user1", [_user2.Id] = "user2",
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Changes => ["Add", "Update", "Delete"];

    public static TheoryData<string> Reads => ["Query", "Get"];

    public static TheoryData<string, int> BackendFailureRows => new()
    {
        { nameof(ISubscriptionCacheBackend.TryGetManyAsync), 1 },
        { nameof(ISubscriptionCacheBackend.SetManyAsync), 1 },
        { nameof(ISubscriptionCacheBackend.RemoveByTagAsync), 1 },
    };

    public static TheoryData<string?, string, string> TenantRows => new()
    {
        { null, "msghatch:sub:n:A:c:100", "msghatch:sub:n, msghatch:sub:n:c:100" },
        { "t1", "msghatch:sub:t:t1:A:c:100", "msghatch:sub:t:t1, msghatch:sub:t:t1:c:100" },
        { "t2", "msghatch:sub:t:t2:A:c:100", "msghatch:sub:t:t2, msghatch:sub:t:t2:c:100" },
    };

    [Fact]
    public async Task FindForDeliveryAsync_MissForAllOwners_CallsTheStoreOneTimeWithAllCompaniesAndUsers()
    {
        // Arrange
        var store = AStore(_default, _acme, _user1);
        await using var provider = BuildWith(store, ABackend());

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId, _globexId], [_user1Id, _user2Id], Ct);

        // Assert
        Assert.Equal([("100, 200", "1, 2")], FindCalls(store));
    }

    [Fact]
    public async Task FindForDeliveryAsync_MissForAllOwners_SetsTheSubscriptionsOfEachOwnerAlsoAnEmptyList()
    {
        // Arrange
        var backend = ABackend();
        await using var provider = BuildWith(AStore(_default, _acme, _user1), backend);

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId, _globexId], [_user1Id, _user2Id], Ct);

        // Assert
        Assert.Equal(
            [($"{_t1}:A:d", "default"), ($"{_t1}:A:c:100", "acme"), ($"{_t1}:A:c:200", ""), ($"{_t1}:A:u:1", "user1"), ($"{_t1}:A:u:2", "")],
            SetCalls(backend).Select(static call => (call.Key, call.Names)));
    }

    [Fact]
    public async Task FindForDeliveryAsync_MissForAllOwners_ReturnsTheSubscriptionsOfTheStore()
    {
        // Arrange
        var store = AStore(_default, _acme, _user1);
        await using var provider = BuildWith(store, ABackend());

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId, _globexId], [_user1Id, _user2Id], Ct);

        // Assert
        Assert.Equal("acme, default, user1", Names(result.Value));
        await store.Received(1).FindForDeliveryAsync(_a, CompaniesAre(_acmeId, _globexId), UsersAre(_user1Id, _user2Id), Ct);
    }

    [Fact]
    public async Task FindForDeliveryAsync_HitForSomeOwners_CallsTheStoreWithOnlyTheMissingOwners()
    {
        // Arrange
        var store = AStore(_default, _globex, _user2);
        await using var provider = BuildWith(store, ABackend(($"{_t1}:A:d", [_default]), ($"{_t1}:A:c:100", [_acme]), ($"{_t1}:A:u:1", [_user1])));

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId, _globexId], [_user1Id, _user2Id], Ct);

        // Assert
        Assert.Equal([("200", "2")], FindCalls(store));
    }

    [Fact]
    public async Task FindForDeliveryAsync_HitForSomeOwners_ReturnsAllSubscriptionsWholeAndTheDefaultsOneTime()
    {
        // Arrange
        var store = AStore(_default, _globex, _user2);
        await using var provider = BuildWith(
            store, ABackend(($"{_t1}:A:d", [_default]), ($"{_t1}:A:c:100", [_acme]), ($"{_t1}:A:u:1", [_user1])));

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId, _globexId], [_user1Id, _user2Id], Ct);

        // Assert
        Assert.Equal("acme, default, globex, user1, user2", Names(result.Value));
        await store.Received(1).FindForDeliveryAsync(_a, CompaniesAre(_globexId), UsersAre(_user2Id), Ct);
    }

    [Fact]
    public async Task FindForDeliveryAsync_HitForAllOwners_CallsNoStore()
    {
        // Arrange
        var store = AStore();
        var backend = ABackend(($"{_t1}:A:d", [_default]), ($"{_t1}:A:c:100", [_acme]), ($"{_t1}:A:u:1", []));
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId], [_user1Id], Ct);

        // Assert
        Assert.Equal(("acme, default", 0), (Names(result.Value), store.ReceivedCalls().Count()));
        Assert.Equal([(nameof(ISubscriptionCacheBackend.TryGetManyAsync), 3)], KeyCounts(backend));
    }

    [Fact]
    public async Task FindForDeliveryAsync_DefaultsCachedAndOneUserMissing_SetsOnlyTheUser()
    {
        // Arrange
        var backend = ABackend(($"{_t1}:A:d", [_default]));
        await using var provider = BuildWith(AStore(_default, _user1), backend);

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, [], [_user1Id], Ct);

        // Assert
        Assert.Equal([($"{_t1}:A:u:1", "user1")], SetCalls(backend).Select(static call => (call.Key, call.Names)));
    }

    [Theory]
    [MemberData(nameof(TenantRows))]
    public async Task FindForDeliveryAsync_TenantOfTheKey_GivesTheKeyAndTheTagsOfItsTenant(string? tenant, string expectedKey, string expectedTags)
    {
        // Arrange
        var backend = ABackend(("msghatch:sub:n:A:d", []), ($"{_t1}:A:d", []), ("msghatch:sub:t:t2:A:d", []));
        await using var provider = BuildWith(AStore(_acme), backend);

        // Act
        await provider.GetRequiredKeyedService<ISubscriptionStore>(TenantKey.For(tenant is null ? null : new TenantId(tenant)))
            .FindForDeliveryAsync(_a, [_acmeId], [], Ct);

        // Assert
        var call = Assert.Single(SetCalls(backend));
        Assert.Equal((expectedKey, expectedTags), (call.Key, string.Join(", ", call.Tags)));
    }

    [Fact]
    public async Task FindForDeliveryAsync_MissForADefaultACompanyWithAColonAndAUser_SetsTheKeyAndTheTagsOfEachOwnerWithTheirText()
    {
        // Arrange
        var backend = ABackend();
        await using var provider = BuildWith(AStore(), backend);

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, [new CompanyId("a:1")], [new UserId("1")], Ct);

        // Assert
        Assert.Equal(
            [($"{_t1}:A:d", $"{_t1}, {_t1}:d"), ($"{_t1}:A:c:a%3A1", $"{_t1}, {_t1}:c:a%3A1"), ($"{_t1}:A:u:1", $"{_t1}, {_t1}:u:1")],
            SetCalls(backend).Select(static call => (call.Key, string.Join(", ", call.Tags))));
    }

    [Fact]
    public async Task FindForDeliveryAsync_IdsWithColons_PercentEncodesThemInEachKeyAndTag()
    {
        // Arrange
        var key = TenantKey.For(new TenantId("a:X"));
        var backend = ABackend(("msghatch:sub:t:a%3AX:A:d", []));
        await using var provider = BuildWith(AStore(), backend);

        // Act
        await provider.GetRequiredKeyedService<ISubscriptionStore>(key).FindForDeliveryAsync(_a, [new CompanyId("u:5")], [new UserId("x:1%")], Ct);

        // Assert
        Assert.Equal(
            [
                ("msghatch:sub:t:a%3AX:A:c:u%3A5", "msghatch:sub:t:a%3AX, msghatch:sub:t:a%3AX:c:u%3A5"),
                ("msghatch:sub:t:a%3AX:A:u:x%3A1%25", "msghatch:sub:t:a%3AX, msghatch:sub:t:a%3AX:u:x%3A1%25"),
            ],
            SetCalls(backend).Select(static call => (call.Key, string.Join(", ", call.Tags))));
    }

    [Fact]
    public async Task FindForDeliveryAsync_OptionsInCode_SetsWithTheExpirationAndTheKeyPrefixOfTheOptions()
    {
        // Arrange
        var expiration = TimeSpan.FromMinutes(5);
        var backend = ABackend(("app:subs:t:t1:A:d", []));
        await using var provider = BuildWith(AStore(_user1), backend, o => { o.Expiration = expiration; o.KeyPrefix = "app:subs"; });

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, [], [_user1Id], Ct);

        // Assert
        var call = Assert.Single(SetCalls(backend));
        Assert.Equal(
            ("app:subs:t:t1:A:u:1", "app:subs:t:t1, app:subs:t:t1:u:1", expiration),
            (call.Key, string.Join(", ", call.Tags), call.Expiration));
    }

    [Fact]
    public async Task FindForDeliveryAsync_InnerError_ReturnsTheSameErrorAndSetsNothing()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        var store = AStoreThatFailsToFind(error);
        var backend = ABackend();
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId], [_user1Id], Ct);

        // Assert
        Assert.Equal((true, 0), (ReferenceEquals(error, result.Failure), SetCalls(backend).Length));
        await store.Received(1).FindForDeliveryAsync(_a, CompaniesAre(_acmeId), UsersAre(_user1Id), Ct);
    }

    [Fact]
    public async Task FindForDeliveryAsync_BackendTryGetError_CountsAsAMissAndReadsTheStore()
    {
        // Arrange
        var store = AStore(_default, _user1);
        var backend = ABackendThatFailsIn(nameof(ISubscriptionCacheBackend.TryGetManyAsync)).With($"{_t1}:A:d", _default);
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [], [_user1Id], Ct);

        // Assert
        Assert.Equal(("default, user1", $"TryGetManyAsync {_t1}:A:d {_t1}:A:u:1, SetManyAsync {_t1}:A:d {_t1}:A:u:1"), (Names(result.Value), backend.CallText));
        await store.Received(1).FindForDeliveryAsync(_a, CompaniesAre(), UsersAre(_user1Id), Ct);
    }

    [Fact]
    public async Task FindForDeliveryAsync_BackendSetError_ReturnsTheSubscriptionsOfTheStore()
    {
        // Arrange
        var store = AStore(_default, _user1);
        var backend = ABackendThatFailsIn(nameof(ISubscriptionCacheBackend.SetManyAsync));
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [], [_user1Id], Ct);

        // Assert
        Assert.Equal((false, "default, user1"), (result.IsFailure, Names(result.Value)));
        await store.Received(1).FindForDeliveryAsync(_a, CompaniesAre(), UsersAre(_user1Id), Ct);
        Assert.Equal(
            [($"{_t1}:A:d", "default", $"{_t1}, {_t1}:d", TimeSpan.FromMinutes(1)), ($"{_t1}:A:u:1", "user1", $"{_t1}, {_t1}:u:1", TimeSpan.FromMinutes(1))],
            SetCalls(backend).Select(static call => (call.Key, call.Names, string.Join(", ", call.Tags), call.Expiration)));
    }

    [Fact]
    public async Task FindForDeliveryAsync_ScopeOf100Owners_MakesOneBackendRead()
    {
        // Arrange
        var store = AStore();
        CompanyId[] companies = [.. Enumerable.Range(1, 49).Select(static company => new CompanyId($"{company}"))];
        UserId[] users = [.. Enumerable.Range(1, 50).Select(static user => new UserId($"{user}"))];
        var backend = ABackend(
        [
            ($"{_t1}:A:d", []),
            .. companies.Select(static company => ($"{_t1}:A:c:{company.Value}", Array.Empty<Subscription>())),
            .. users.Select(static user => ($"{_t1}:A:u:{user.Value}", Array.Empty<Subscription>())),
        ]);
        await using var provider = BuildWith(store, backend);

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, companies, users, Ct);

        // Assert
        Assert.Equal([(nameof(ISubscriptionCacheBackend.TryGetManyAsync), 100)], KeyCounts(backend));
        Assert.Empty(store.ReceivedCalls());
    }

    [Fact]
    public async Task FindForDeliveryAsync_MissOf100Owners_MakesOneStoreReadAndOneBackendSet()
    {
        // Arrange
        var store = AStore();
        CompanyId[] companies = [.. Enumerable.Range(1, 49).Select(static company => new CompanyId($"{company}"))];
        UserId[] users = [.. Enumerable.Range(1, 50).Select(static user => new UserId($"{user}"))];
        var backend = ABackend();
        await using var provider = BuildWith(store, backend);

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, companies, users, Ct);

        // Assert
        Assert.Equal([(nameof(ISubscriptionCacheBackend.TryGetManyAsync), 100), (nameof(ISubscriptionCacheBackend.SetManyAsync), 100)], KeyCounts(backend));
        await store.Received(1).FindForDeliveryAsync(_a, CompaniesAre(companies), UsersAre(users), Ct);
    }

    [Fact]
    public async Task FindForDeliveryAsync_FailureOfTheBatchRead_ReadsTheStoreAndLogsOneWarning()
    {
        // Arrange
        var store = AStore(_default, _acme, _user1);
        var backend = ABackendThatFailsIn(nameof(ISubscriptionCacheBackend.TryGetManyAsync))
            .With($"{_t1}:A:d", _default).With($"{_t1}:A:c:100", _acme).With($"{_t1}:A:u:1", _user1);
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId], [_user1Id], Ct);

        // Assert
        Assert.Equal("acme, default, user1", Names(result.Value));
        Assert.Equal([(LogLevel.Warning, (string?)nameof(ISubscriptionCacheBackend.TryGetManyAsync))], WarningsOf(provider));
        await store.Received(1).FindForDeliveryAsync(_a, CompaniesAre(_acmeId), UsersAre(_user1Id), Ct);
    }

    [Theory]
    [MemberData(nameof(BackendFailureRows))]
    public async Task Operation_BackendError_LogsAWarningForEachFailedCallWithTheTenant(string operation, int expectedCount)
    {
        // Arrange
        await using var provider = BuildWith(AStore(_default, _user1), ABackendThatFailsIn(operation));
        var store = StoreOf(provider);

        // Act
        await store.FindForDeliveryAsync(_a, [_acmeId], [_user1Id], Ct);
        await store.AddAsync(_user1, Ct);

        // Assert
        Assert.Equal(
            Enumerable.Repeat((LogLevel.Warning, (string?)operation, (string?)"t1"), expectedCount),
            provider.LogRecords().Where(static record => record.Id.Id == 1135)
                .Select(static record => (record.Level, record.GetStructuredStateValue("Operation"), record.GetStructuredStateValue("Tenant"))));
    }

    [Theory]
    [InlineData(nameof(ISubscriptionCacheBackend.TryGetManyAsync), "A/-/-")]
    [InlineData(nameof(ISubscriptionCacheBackend.SetManyAsync), "A/-/-")]
    [InlineData(nameof(ISubscriptionCacheBackend.RemoveByTagAsync), "-/-/1")]
    public async Task Operation_BackendError_LogsTheTypeAndTheOwnerOfEachFailedCall_D37(string operation, string expected)
    {
        // Arrange
        await using var provider = BuildWith(AStore(_default, _user1), ABackendThatFailsIn(operation));
        var store = StoreOf(provider);

        // Act
        await store.FindForDeliveryAsync(_a, [_acmeId], [_user1Id], Ct);
        await store.AddAsync(_user1, Ct);

        // Assert
        Assert.Equal(
            expected,
            string.Join(", ", provider.LogRecords().Where(static record => record.Id.Id == 1135).Select(static record =>
                $"{record.GetStructuredStateValue("MessageType") ?? "-"}/{record.GetStructuredStateValue("CompanyId") ?? "-"}/{record.GetStructuredStateValue("UserId") ?? "-"}")));
    }

    [Fact]
    public async Task FindForDeliveryAsync_TwoHitsAndOneMiss_LogsTheCountsAtTheDebugLevel()
    {
        // Arrange
        await using var provider = BuildWith(AStore(_user1), ABackend(($"{_t1}:A:d", []), ($"{_t1}:A:c:100", [])));

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, [_acmeId], [_user1Id], Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static record => record.Id.Id == 1134);
        Assert.Equal(
            (LogLevel.Debug, "2", "1", "A", "t1"),
            (record.Level, record.GetStructuredStateValue("HitCount"), record.GetStructuredStateValue("MissCount"),
                record.GetStructuredStateValue("MessageType"), record.GetStructuredStateValue("Tenant")));
    }

    [Fact]
    public async Task FindForDeliveryAsync_ChangeOfTheOwnerDuringTheStoreRead_RemovesTheOldListAfterItsSet_C4()
    {
        // Arrange
        var store = AStore(_user1);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<FailureOr<IReadOnlyList<Subscription>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.FindForDeliveryAsync(default, default!, default!, Ct).ReturnsForAnyArgs(_ =>
        {
            started.SetResult();
            return new ValueTask<FailureOr<IReadOnlyList<Subscription>>>(release.Task);
        });
        var backend = ABackend(($"{_t1}:A:d", []));
        await using var provider = BuildWith(store, backend);
        var wrapper = StoreOf(provider);
        var read = wrapper.FindForDeliveryAsync(_a, [], [_user1Id], Ct).AsTask();
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await wrapper.AddAsync(_user1, Ct);
        release.SetResult(FailureOr<IReadOnlyList<Subscription>>.ForValue([]));
        await read.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(
            $"TryGetManyAsync {_t1}:A:d {_t1}:A:u:1, RemoveByTagAsync {_t1}:u:1, SetManyAsync {_t1}:A:u:1, RemoveByTagAsync {_t1}:u:1",
            backend.CallText);
    }

    [Fact]
    public async Task FindForDeliveryAsync_NoChangeDuringTheStoreRead_RemovesNothing_C4()
    {
        // Arrange
        var backend = ABackend(($"{_t1}:A:d", []));
        await using var provider = BuildWith(AStore(_user1), backend);

        // Act
        await StoreOf(provider).FindForDeliveryAsync(_a, [], [_user1Id], Ct);

        // Assert
        Assert.Equal($"TryGetManyAsync {_t1}:A:d {_t1}:A:u:1, SetManyAsync {_t1}:A:u:1", backend.CallText);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Change_InnerSuccess_RemovesTheOwnerTagOfTheSubscription(string operation)
    {
        // Arrange
        var store = AStore(_user1);
        var backend = ABackend();
        await using var provider = BuildWith(store, backend);

        // Act
        var error = await ChangeAsync(StoreOf(provider), operation);

        // Assert
        Assert.Equal((operation, (Failure?)null, $"{_t1}:u:1"), (operation, error, string.Join(", ", RemovedTags(backend))));
        await ReceivedOneChangeOfUser1Async(store, operation);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Change_InnerError_RemovesTheOwnerTagAndReturnsTheSameError(string operation)
    {
        // Arrange
        var error = new Failure(FailureTypes.Conflict);
        var store = AStoreThatFailsToChange(error);
        var backend = ABackend();
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await ChangeAsync(StoreOf(provider), operation);

        // Assert
        Assert.Equal((operation, true, $"{_t1}:u:1"), (operation, ReferenceEquals(error, result), string.Join(", ", RemovedTags(backend))));
        await ReceivedOneChangeOfUser1Async(store, operation);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Change_InnerThrows_RemovesTheOwnerTagAndThrows(string operation)
    {
        // Arrange
        var store = AStoreThatThrowsToChange();
        var backend = ABackend();
        await using var provider = BuildWith(store, backend);

        // Act
        var exception = await Record.ExceptionAsync(() => ChangeAsync(StoreOf(provider), operation));

        // Assert
        Assert.Equal((operation, typeof(InvalidOperationException), $"{_t1}:u:1"), (operation, exception?.GetType(), string.Join(", ", RemovedTags(backend))));
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Change_CancelOfTheCallerDuringTheStoreCall_RemovesTheOwnerTagWithATokenThatCannotBeCancelled(string operation)
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var store = AStoreThatCancelsDuringChange(cancel);
        var backend = ABackend();
        await using var provider = BuildWith(store, backend);

        // Act
        var error = await ChangeAsync(StoreOf(provider), operation, cancel.Token);

        // Assert
        Assert.Equal((operation, (Failure?)null), (operation, error));
        Assert.Equal([false], backend.RemoveTokens.Select(static token => token.CanBeCanceled));
        Assert.Equal([$"{_t1}:u:1"], RemovedTags(backend));
    }

    [Fact]
    public async Task FindForDeliveryAsync_ChangeDuringTheStoreReadAndACancel_RemovesTheOldListWithATokenThatCannotBeCancelled()
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var store = AStore(_user1);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<FailureOr<IReadOnlyList<Subscription>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        store.FindForDeliveryAsync(default, default!, default!, default).ReturnsForAnyArgs(_ =>
        {
            started.SetResult();
            return new ValueTask<FailureOr<IReadOnlyList<Subscription>>>(release.Task);
        });
        var backend = ABackend(($"{_t1}:A:d", []));
        await using var provider = BuildWith(store, backend);
        var wrapper = StoreOf(provider);
        var read = wrapper.FindForDeliveryAsync(_a, [], [_user1Id], cancel.Token).AsTask();
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        await wrapper.AddAsync(_user1, Ct);

        // Act
        await cancel.CancelAsync();
        release.SetResult(FailureOr<IReadOnlyList<Subscription>>.ForValue([]));
        await read.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal([false, false], backend.RemoveTokens.Select(static token => token.CanBeCanceled));
    }

    [Fact]
    public async Task FindForDeliveryAsync_CancelledBackendRead_GivesOperationCancelledWithNoStoreReadAndNoWarning()
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancel.CancelAsync();
        var store = AStore(_user1);
        var backend = new RecordingCacheBackend(nameof(ISubscriptionCacheBackend.TryGetManyAsync), FailureTypes.OperationCancelled);
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [], [_user1Id], cancel.Token);

        // Assert
        Assert.Equal((FailureTypes.OperationCancelled, 0, 0), (result.Failure?.Type, store.ReceivedCalls().Count(), WarningsOf(provider).Length));
    }

    [Fact]
    public async Task FindForDeliveryAsync_BackendGivesOperationCancelledWithNoCancel_ReadsTheStoreAndLogsTheWarning()
    {
        // Arrange
        var store = AStore(_default, _user1);
        var backend = new RecordingCacheBackend(nameof(ISubscriptionCacheBackend.TryGetManyAsync), FailureTypes.OperationCancelled);
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [], [_user1Id], Ct);

        // Assert
        Assert.Equal("default, user1", Names(result.Value));
        Assert.Equal([(LogLevel.Warning, (string?)nameof(ISubscriptionCacheBackend.TryGetManyAsync))], WarningsOf(provider));
        await store.Received(1).FindForDeliveryAsync(_a, CompaniesAre(), UsersAre(_user1Id), Ct);
    }

    [Fact]
    public async Task FindForDeliveryAsync_CancelledBackendSet_LogsNoWarning()
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancel.CancelAsync();
        var backend = new RecordingCacheBackend(nameof(ISubscriptionCacheBackend.SetManyAsync), FailureTypes.OperationCancelled);
        await using var provider = BuildWith(AStore(_default, _user1), backend);

        // Act
        var result = await StoreOf(provider).FindForDeliveryAsync(_a, [], [_user1Id], cancel.Token);

        // Assert
        Assert.Equal((false, 0), (result.IsFailure, WarningsOf(provider).Length));
    }

    [Fact]
    public async Task DeleteAsync_ReadError_ReturnsTheSameErrorAndDeletesNothing()
    {
        // Arrange
        var error = new Failure(FailureTypes.Unavailable);
        var store = AStoreThatFailsToRead(error);
        var backend = ABackend();
        await using var provider = BuildWith(store, backend);

        // Act
        var result = await StoreOf(provider).DeleteAsync(_user1.Id, Ct);

        // Assert
        Assert.Equal(
            (true, 0, 0),
            (ReferenceEquals(error, result), store.ReceivedCalls().Count(static call => call.GetMethodInfo().Name == nameof(ISubscriptionStore.DeleteAsync)),
                RemovedTags(backend).Length));
        await store.Received(1).GetAsync(_user1.Id, Ct);
    }

    [Fact]
    public async Task DeleteAsync_UnknownId_DeletesAndRemovesNoTag()
    {
        // Arrange
        var id = Guid.NewGuid();
        var store = AStore();
        var backend = ABackend();
        await using var provider = BuildWith(store, backend);

        // Act
        var error = await StoreOf(provider).DeleteAsync(id, Ct);

        // Assert
        Assert.Null(error);
        await store.Received(1).GetAsync(id, Ct);
        await store.Received(1).DeleteAsync(id, Ct);
        Assert.Empty(RemovedTags(backend));
    }

    [Fact]
    public async Task AddAsync_BackendRemoveError_Succeeds()
    {
        // Arrange
        var store = AStore(_user1);
        var backend = ABackendThatFailsIn(nameof(ISubscriptionCacheBackend.RemoveByTagAsync));
        await using var provider = BuildWith(store, backend);

        // Act
        var error = await StoreOf(provider).AddAsync(_user1, Ct);

        // Assert
        Assert.Null(error);
        await store.Received(1).AddAsync(_user1, Ct);
        Assert.Equal([$"{_t1}:u:1"], RemovedTags(backend));
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Read_AnyQuery_ReturnsTheResultOfTheStoreAndUsesNoCache(string operation)
    {
        // Arrange
        var inner = AStore(_user1);
        var backend = ABackend();
        await using var provider = BuildWith(inner, backend);
        var store = StoreOf(provider);

        // Act
        var names = await ReadNamesAsync(store, operation);

        // Assert
        Assert.Equal((operation, "user1", 0), (operation, names, backend.Calls.Count));
        await ReceivedOneReadOfUser1Async(inner, operation);
    }

    [Fact]
    public async Task CountAsync_AnyQuery_ReturnsTheCountsOfTheStoreAndUsesNoCache()
    {
        // Arrange
        var inner = AStore(_user1);
        var backend = ABackend();
        await using var provider = BuildWith(inner, backend);
        var store = StoreOf(provider);

        // Act
        var counts = await store.CountAsync(new SubscriptionQuery(), Ct);

        // Assert
        Assert.Equal(
            ($"{_user1.Type.Name} {_user1.Owner.Level} 1", 0),
            (string.Join(", ", counts.Value.Select(static count => $"{count.Type.Name} {count.Level} {count.Count}")), backend.Calls.Count));
        await inner.Received(1).CountAsync(new SubscriptionQuery(), Ct);
    }

    private static ISubscriptionStore StoreOf(IServiceProvider provider) => provider.GetRequiredKeyedService<ISubscriptionStore>(_keyT1);

    private static ServiceProvider BuildWith(ISubscriptionStore store, ISubscriptionCacheBackend backend, Action<SubscriptionCacheOptions>? configure = null)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseSubscriptionStore((_, _) => store).UseSubscriptionCache(_ => backend, configure);
        return services.Build();
    }

    private static ISubscriptionStore AStore(params Subscription[] subscriptions)
    {
        var store = Substitute.For<ISubscriptionStore>();
        store.FindForDeliveryAsync(default, default!, default!, default).ReturnsForAnyArgs(FailureOr<IReadOnlyList<Subscription>>.ForValue(subscriptions));
        store.QueryAsync(default!, default).ReturnsForAnyArgs(FailureOr<SubscriptionPage>.ForValue(new SubscriptionPage(subscriptions, Next: null)));
        store.CountAsync(default!, default).ReturnsForAnyArgs(FailureOr<IReadOnlyList<SubscriptionCount>>.ForValue(SubscriptionCount.Of(subscriptions)));
        store.GetAsync(default, default).ReturnsForAnyArgs(FailureOr<Subscription?>.ForValue(subscriptions.FirstOrDefault()));
        return store;
    }

    private static ISubscriptionStore AStoreThatFailsToFind(Failure error)
    {
        var store = AStore();
        store.FindForDeliveryAsync(default, default!, default!, default).ReturnsForAnyArgs(error);
        return store;
    }

    private static ISubscriptionStore AStoreThatFailsToRead(Failure error)
    {
        var store = AStore(_user1);
        store.GetAsync(default, default).ReturnsForAnyArgs(error);
        return store;
    }

    private static ISubscriptionStore AStoreThatThrowsToChange()
    {
        var store = AStore(_user1);
        store.AddAsync(default!, default).ReturnsForAnyArgs(_ => Thrown());
        store.UpdateAsync(default!, default, default).ReturnsForAnyArgs(_ => Thrown());
        store.DeleteAsync(default, default).ReturnsForAnyArgs(_ => Thrown());
        return store;
    }

    private static ISubscriptionStore AStoreThatCancelsDuringChange(CancellationTokenSource cancel)
    {
        var store = AStore(_user1);
        store.AddAsync(default!, default).ReturnsForAnyArgs(_ => CancelAndGive(cancel));
        store.UpdateAsync(default!, default, default).ReturnsForAnyArgs(_ => CancelAndGive(cancel));
        store.DeleteAsync(default, default).ReturnsForAnyArgs(_ => CancelAndGive(cancel));
        return store;
    }

    private static ValueTask<Failure?> Thrown() => new(Task.FromException<Failure?>(new InvalidOperationException()));

    private static ValueTask<Failure?> CancelAndGive(CancellationTokenSource cancel)
    {
        cancel.Cancel();
        return new ValueTask<Failure?>((Failure?)null);
    }

    private static ISubscriptionStore AStoreThatFailsToChange(Failure error)
    {
        var store = AStore(_user1);
        store.AddAsync(default!, default).ReturnsForAnyArgs(error);
        store.UpdateAsync(default!, default, default).ReturnsForAnyArgs(error);
        store.DeleteAsync(default, default).ReturnsForAnyArgs(error);
        return store;
    }

    private static RecordingCacheBackend ABackend(params (string Key, Subscription[] Subscriptions)[] cached)
    {
        var backend = new RecordingCacheBackend();
        foreach (var (key, subscriptions) in cached)
        {
            backend.With(key, subscriptions);
        }

        return backend;
    }

    private static RecordingCacheBackend ABackendThatFailsIn(string operation) => new(operation);

    private static async Task<string> ReadNamesAsync(ISubscriptionStore store, string operation) => operation switch
    {
        "Query" => Names((await store.QueryAsync(new SubscriptionQuery(), Ct)).Value.Items),
        _ => Names([(await store.GetAsync(_user1.Id, Ct)).Value!]),
    };

    private static Task<Failure?> ChangeAsync(ISubscriptionStore store, string operation) => ChangeAsync(store, operation, Ct);

    private static async Task<Failure?> ChangeAsync(ISubscriptionStore store, string operation, CancellationToken ct) => operation switch
    {
        "Add" => await store.AddAsync(_user1, ct),
        "Update" => await store.UpdateAsync(_user1 with { Revision = 2 }, 1, ct),
        _ => await store.DeleteAsync(_user1.Id, ct),
    };

    private static async Task ReceivedOneChangeOfUser1Async(ISubscriptionStore store, string operation)
    {
        switch (operation)
        {
            case "Add":
                await store.Received(1).AddAsync(_user1, Ct);
                break;
            case "Update":
                await store.Received(1).UpdateAsync(_user1 with { Revision = 2 }, 1, Ct);
                break;
            default:
                await store.Received(1).GetAsync(_user1.Id, Ct);
                await store.Received(1).DeleteAsync(_user1.Id, Ct);
                break;
        }
    }

    private static async Task ReceivedOneReadOfUser1Async(ISubscriptionStore store, string operation)
    {
        if (operation == "Query")
        {
            await store.Received(1).QueryAsync(new SubscriptionQuery(), Ct);
        }
        else
        {
            await store.Received(1).GetAsync(_user1.Id, Ct);
        }
    }

    private static IReadOnlyList<CompanyId> CompaniesAre(params CompanyId[] expected) =>
        Arg.Is<IReadOnlyList<CompanyId>>(actual => actual.SequenceEqual(expected));

    private static IReadOnlyList<UserId> UsersAre(params UserId[] expected) =>
        Arg.Is<IReadOnlyList<UserId>>(actual => actual.SequenceEqual(expected));

    private static string Names(IEnumerable<Subscription> subscriptions) =>
        string.Join(", ", subscriptions.Select(static subscription => _names[subscription.Id]).Order(StringComparer.Ordinal));

    private static (string Companies, string Users)[] FindCalls(ISubscriptionStore store) =>
    [
        .. CallsOf(store, nameof(ISubscriptionStore.FindForDeliveryAsync)).Select(static arguments => (
            string.Join(", ", ((IReadOnlyList<CompanyId>)arguments[1]!).Select(static company => company.Value)),
            string.Join(", ", ((IReadOnlyList<UserId>)arguments[2]!).Select(static user => user.Value)))),
    ];

    private static (string Key, string Names, string[] Tags, TimeSpan Expiration)[] SetCalls(RecordingCacheBackend backend) =>
    [
        .. backend.Sets.Select(static set => (set.Entry.Key, Names(set.Entry.Subscriptions), (string[])[.. set.Entry.Tags], set.Expiration)),
    ];

    private static string[] RemovedTags(RecordingCacheBackend backend) =>
        [.. backend.Calls.Where(static call => call.Operation == nameof(ISubscriptionCacheBackend.RemoveByTagAsync)).Select(static call => call.Keys[0])];

    /// <summary>The operation and the count of the keys of each call of the backend.</summary>
    private static (string Operation, int KeyCount)[] KeyCounts(RecordingCacheBackend backend) =>
        [.. backend.Calls.Select(static call => (call.Operation, call.Keys.Length))];

    private static (LogLevel Level, string? Operation)[] WarningsOf(ServiceProvider provider) =>
        [.. provider.LogRecords().Where(static record => record.Id.Id == 1135).Select(static record => (record.Level, record.GetStructuredStateValue("Operation")))];

    private static IEnumerable<object?[]> CallsOf(object substitute, string method) =>
        substitute.ReceivedCalls().Where(call => call.GetMethodInfo().Name == method).Select(static call => call.GetArguments());
}
