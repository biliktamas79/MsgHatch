using MsgHatch.Templates.Api.Contracts;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Templates.Api.Contracts.Tests.Unit;

/// <summary>The enums of the bodies, which the JSON reads only as their names (H-14, D385, D549).</summary>
public sealed partial class TemplateEndpointJsonUnitTests
{
    [Fact]
    public void TemplateResponseJson_EachEnumOfABodyAsAnInteger_Throws_D385()
    {
        // Act
        var enums = ContractBodyTypes.EnumsOf(TemplateResponseJson.Default);

        // Assert
        Assert.Equal(
            ["TemplatePartKind refuses an integer"],
            enums);
    }
}
