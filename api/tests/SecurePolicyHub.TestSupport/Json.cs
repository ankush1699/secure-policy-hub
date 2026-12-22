using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SecurePolicyHub.TestSupport;

/// <summary>JSON calls with the same settings as the API: enums travel as text.</summary>
public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Reads a successful answer, or fails with the body, which says what went wrong.</summary>
    public static async Task<T> ReadAsync<T>(this Task<HttpResponseMessage> call)
    {
        var response = await call;
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        return (await response.Content.ReadFromJsonAsync<T>(Options))!;
    }

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string path, T body) =>
        client.PostAsJsonAsync(path, body, Options);

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string path, T body) =>
        client.PutAsJsonAsync(path, body, Options);

    public static Task<T> GetAsync<T>(this HttpClient client, string path) => client.GetAsync(path).ReadAsync<T>();
}
