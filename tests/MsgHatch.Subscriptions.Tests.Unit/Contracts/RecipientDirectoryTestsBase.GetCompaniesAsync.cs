using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

public abstract partial class RecipientDirectoryTestsBase<TDirectory>
{
    [Fact]
    public async Task GetCompaniesAsync_AcmeAndGlobex_GivesTheDefaultLanguageAndTheAddressOfEach_U4()
    {
        // Act
        var companies = await Directory.GetCompaniesAsync([Scenario.Acme, Scenario.Globex], Ct);

        // Assert
        Assert.Equal(["100 hu admin@acme.example", "200 en -"], companies.Value.Select(Describe).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task GetCompaniesAsync_UnknownCompanyAndAcme_GivesOnlyAcmeAndNoFailure_U4()
    {
        // Act
        var companies = await Directory.GetCompaniesAsync([new CompanyId("999"), Scenario.Acme], Ct);

        // Assert
        Assert.False(companies.IsFailure);
        Assert.Equal(["100 hu admin@acme.example"], companies.Value.Select(Describe));
    }
}
