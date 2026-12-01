namespace MsgHatch;

/// <summary>
/// The default path of the traffic hub and the names of its methods (D346, D347). <c>MsgHatch.AspNetCore</c> and the client
/// package compile this file, so a change of a name changes both sides in one commit.
/// </summary>
internal static class TrafficHubNames
{
    public const string DefaultPath = "/hubs/traffic";
    public const string GetScopes = "GetScopes";
    public const string Watch = "Watch";
}
