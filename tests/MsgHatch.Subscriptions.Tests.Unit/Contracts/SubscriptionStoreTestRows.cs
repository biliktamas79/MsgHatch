namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

/// <summary>The data rows of <see cref="SubscriptionStoreTestsBase{TStore}"/>, apart from the generic class.</summary>
public static class SubscriptionStoreTestRows
{
    public static TheoryData<string, int, int> ManyOwnersRows => new()
    {
        { "998 more companies and users", 998, 998 },
        { "999 more companies and users", 999, 999 },
        { "1000 more companies and users", 1_000, 1_000 },
        { "40000 more companies", 40_000, 0 },
        { "40000 more users", 0, 40_000 },
    };

    public static TheoryData<string, string?, string?, string?, SubscriptionLevel?, string> QueryRows => new()
    {
        { "S7: message type B", "B", null, null, null, "#10, #2, #4, #6" },
        { "S7: company Acme", null, "100", null, null, "#10, #11, #4, #5" },
        { "S7: user 1", null, null, "1", null, "#6, #7" },
        { "S7: level User", null, null, null, SubscriptionLevel.User, "#12, #6, #7" },
        { "S7: company Acme and level Company", null, "100", null, SubscriptionLevel.Company, "#10, #11, #4, #5" },
        { "S7: no filter", null, null, null, null, "#1, #10, #11, #12, #2, #3, #4, #5, #6, #7, #8, #9" },
        { "message type A and level User", "A", null, null, SubscriptionLevel.User, "" },
    };

    public static TheoryData<string, int, string> LimitRows => new()
    {
        { "S14: limit 5", 5, "[#1 #2 #3 #4 #5] next #5" },
        { "S14: limit 12", 12, "[#1 #2 #3 #4 #5 #6 #7 #8 #9 #10 #11 #12] next #12" },
        { "S14: limit 13", 13, "[#1 #2 #3 #4 #5 #6 #7 #8 #9 #10 #11 #12] next none" },
    };

    public static TheoryData<string, string?, int, int, string> AfterRows => new()
    {
        { "S15: cursor #5 and limit 3", null, 5, 3, "[#6 #7 #8] next #8" },
        { "S15: cursor #12", null, 12, 100, "[] next none" },
        { "S15: message type B and cursor #4", "B", 4, 100, "[#6 #10] next none" },
    };

    public static TheoryData<string, string?, string?, SubscriptionLevel?, int, int?, string> CountRows => new()
    {
        {
            "S17: no filter", null, null, null, 100, null,
            "A Default 1, B Company 2, B Default 1, B User 1, C Default 1, D Company 3, D User 1, E Company 1, E User 1"
        },
        { "S17: message type D", "D", null, null, 100, null, "D Company 3, D User 1" },
        { "S17: company Acme", null, "100", null, 100, null, "B Company 2, D Company 1, E Company 1" },
        { "S17: level User", null, null, SubscriptionLevel.User, 100, null, "B User 1, D User 1, E User 1" },
        {
            "S17: limit 1 and cursor #5", null, null, null, 1, 5,
            "A Default 1, B Company 2, B Default 1, B User 1, C Default 1, D Company 3, D User 1, E Company 1, E User 1"
        },
    };
}
