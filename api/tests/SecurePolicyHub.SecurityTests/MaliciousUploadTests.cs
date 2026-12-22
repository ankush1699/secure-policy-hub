using System.Net;
using SecurePolicyHub.Api.Controllers;
using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Domain.Claims;
using SecurePolicyHub.TestSupport;

namespace SecurePolicyHub.SecurityTests;

public class MaliciousUploadTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("invoice.pdf", "MZ this is a Windows program")]
    [InlineData("invoice.pdf", "<html><script>alert(1)</script></html>")]
    [InlineData("invoice.html", "%PDF-1.7 with the wrong ending")]
    [InlineData("invoice.pdf", "")]
    public async Task A_disguised_file_is_refused_and_not_stored(string name, string content)
    {
        var (scenario, claim) = await ClaimAsync();
        var before = StoredFiles();

        var response = await scenario.Customer.UploadAsync(claim.Id, name, System.Text.Encoding.UTF8.GetBytes(content));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(before, StoredFiles());
    }

    [Fact]
    public async Task A_path_in_the_name_does_not_leave_the_directory()
    {
        var (scenario, claim) = await ClaimAsync();
        var before = StoredFiles();

        var updated = await scenario.Customer.UploadAsync(claim.Id, "../../../tmp/evil.pdf", ClaimCalls.Pdf).ReadAsync<ClaimResponse>();
        var added = Assert.Single(StoredFiles().Except(before));

        Assert.Equal("evil.pdf", Assert.Single(updated.Documents).FileName);
        Assert.True(Guid.TryParseExact(added, "N", out _));
    }

    [Fact]
    public async Task An_oversized_file_is_refused()
    {
        var (scenario, claim) = await ClaimAsync();
        var large = new byte[DocumentCheck.MaxBytes + 1];
        ClaimCalls.Pdf.CopyTo(large, 0);

        var response = await scenario.Customer.UploadAsync(claim.Id, "large.pdf", large);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Parallel_uploads_cannot_exceed_the_number_of_documents_and_leave_no_orphans()
    {
        var (scenario, claim) = await ClaimAsync();
        var before = StoredFiles();
        for (var i = 0; i < Claim.MaxDocuments - 1; i++)
        {
            await scenario.Customer.UploadAsync(claim.Id, $"{i}.pdf", ClaimCalls.Pdf).ReadAsync<ClaimResponse>();
        }

        var responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(i => scenario.Customer.UploadAsync(claim.Id, $"last-{i}.pdf", ClaimCalls.Pdf)));
        var after = await scenario.Customer.GetAsync<ClaimResponse>($"/api/v1/claims/{claim.Id}");

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(Claim.MaxDocuments, after.Documents.Count);
        Assert.Equal(Claim.MaxDocuments, StoredFiles().Except(before).Count());
    }

    private string[] StoredFiles() => Directory.Exists(api.DocumentsDirectory)
        ? [.. Directory.GetFiles(api.DocumentsDirectory).Select(file => Path.GetFileName(file)).Order()]
        : [];

    private async Task<(PolicyScenario Scenario, ClaimResponse Claim)> ClaimAsync()
    {
        var scenario = await PolicyScenario.CreateAsync(api);
        var policy = await scenario.PolicyAsync();
        return (scenario, await scenario.Customer.SubmitClaimAsync(policy.Id, 100m).ReadAsync<ClaimResponse>());
    }
}
