// The one place that binds the hand-written tests to an API version. To move them to
// another version, change the namespace and the three members below.
global using Salable.Client.Models;

namespace Salable.Sdk.Tests;

static class TestClient
{
    public const string ApiVersion = "v1";

    public static Salable Create(string apiKey, string? baseUrl = null, HttpClient? httpClient = null)
        => new(apiKey, baseUrl, httpClient);

    public static Salable WithHandler(string apiKey, HttpMessageHandler handler, string? baseUrl = null)
        => new(apiKey, baseUrl, httpClient: null, handler);
}
