using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ExampleApp.Tests.Unit.TestTypes;

/// <summary>
/// The tokens of the tests of the web app, in the form of <c>dotnet user-jwts create --name {user} --role {role}
/// --claim {name}={value}</c> (D158, D165), with a fixed signing key of the test.
/// </summary>
public static class ExampleTokens
{
    private const string _issuer = "dotnet-user-jwts";
    private const string _audience = "http://localhost:5080";
    private static readonly byte[] _signingKey = [.. Enumerable.Range(1, 32).Select(static value => (byte)value)];

    /// <summary>Adds the bearer settings of the signing key of the test to the configuration of a web app.</summary>
    public static Dictionary<string, string?> WithBearerSettings(this Dictionary<string, string?> configuration)
    {
        configuration["Authentication:Schemes:Bearer:ValidIssuer"] = _issuer;
        configuration["Authentication:Schemes:Bearer:ValidAudiences:0"] = _audience;
        configuration["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = _issuer;
        configuration["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(_signingKey);
        return configuration;
    }

    public static string TokenOf(string user, params string[] roles) => TokenWithClaims(user, roles, tenant: null, company: null);

    /// <summary>A token with roles and the claims <c>tenant</c> and <c>company</c> of the live traffic (D339).</summary>
    public static string TokenWithClaims(string user, string[] roles, string? tenant, string? company)
    {
        var claims = new Dictionary<string, object> { ["sub"] = user, ["unique_name"] = user, ["role"] = roles };
        AddClaim(claims, "tenant", tenant);
        AddClaim(claims, "company", company);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _issuer,
            Audience = _audience,
            Claims = claims,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(_signingKey), SecurityAlgorithms.HmacSha256),
        });
    }

    private static void AddClaim(Dictionary<string, object> claims, string name, string? value)
    {
        if (value is not null)
        {
            claims[name] = value;
        }
    }
}
