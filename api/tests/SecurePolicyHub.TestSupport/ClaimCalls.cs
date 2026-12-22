using System.Net.Http.Headers;
using System.Net.Http.Json;
using SecurePolicyHub.Api.Controllers;

namespace SecurePolicyHub.TestSupport;

public static class ClaimCalls
{
    public static readonly byte[] Pdf = "%PDF-1.7 a small test document"u8.ToArray();

    public static Task<HttpResponseMessage> SubmitClaimAsync(
        this HttpClient customer, Guid policyId, decimal amount, string? key = null, string description = "Broken window",
        DateOnly? incidentDate = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/policies/{policyId}/claims")
        {
            Content = JsonContent.Create(
                new SubmitClaimRequest(amount, incidentDate ?? PolicyScenario.Today, description), options: Json.Options),
        };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return customer.SendAsync(request);
    }

    public static Task<HttpResponseMessage> TakeStepAsync(this HttpClient adjuster, ClaimResponse claim, string step) =>
        step == "reject"
            ? adjuster.PostJsonAsync($"/api/v1/claims/{claim.Id}/reject", new RejectClaimRequest(claim.Version, "Not covered."))
            : adjuster.PostJsonAsync($"/api/v1/claims/{claim.Id}/{step}", new VersionRequest(claim.Version));

    public static Task<HttpResponseMessage> UploadAsync(this HttpClient customer, Guid claimId, string fileName, byte[] content)
    {
        var file = new ByteArrayContent(content);

        // Always claims to be a PDF, as an attacker would.
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var form = new MultipartFormDataContent { { file, "file", fileName } };
        return customer.PostAsync($"/api/v1/claims/{claimId}/documents", form);
    }
}
