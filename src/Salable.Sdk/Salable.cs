using System.Net;
using System.Net.Http;
using System.Reflection;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Microsoft.Kiota.Http.HttpClientLibrary.Middleware.Options;
using Salable.Client;
using Salable.Client.Api;

namespace Salable;

/// <summary>
/// Official .NET client for the Salable API.
/// Resource calls use the Kiota request builders on <see cref="Api"/>. Those methods are asynchronous.
/// The default client calls <c>https://salable.app</c>, times out after 30 seconds, retries 429, 503,
/// and 504, and sends a <c>salable-dotnet/&lt;version&gt;</c> User-Agent.
/// Every request sends the API version on the <c>version</c> header. The default is <c>v1</c>.
/// Pass <c>version</c> to send another version string.
/// A client passed as <c>httpClient</c> replaces the default timeout, retries, and User-Agent.
/// Set those on that client if you still want them. It still sends the version header, and that
/// client is not modified. <c>handler</c> sits under the default middleware and is for tests.
/// Do not pass both.
/// </summary>
public sealed class Salable
{
    /// <summary>Production Salable API origin.</summary>
    public const string DefaultBaseUrl = "https://salable.app";

    /// <summary>Applied when the caller does not pass a custom HTTP client.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>API version sent when the caller does not choose one. Moving this pin is a new release.</summary>
    public const string PinnedApiVersion = "v1";

    private const string ProductName = "salable-dotnet";

    /// <summary>Root request builder for the Salable REST API.</summary>
    public ApiRequestBuilder Api { get; }

    /// <summary>Version string sent on the <c>version</c> header.</summary>
    public string ApiVersion { get; }

    private readonly HttpClient _httpClient;

    /// <summary>
    /// Returns a client that sends <paramref name="apiKey"/> as a Bearer token.
    /// </summary>
    /// <param name="apiKey">Secret API key. Blank values are rejected.</param>
    /// <param name="baseUrl">API origin. The default is <see cref="DefaultBaseUrl"/>.</param>
    /// <param name="httpClient">Replaces the default timeout, retries, and User-Agent. The version header is still sent, and this client is not modified.</param>
    /// <param name="version">Version string sent on the version header. The default is v1.</param>
    public Salable(string apiKey, string? baseUrl = null, HttpClient? httpClient = null, string? version = null)
        : this(apiKey, baseUrl, httpClient, handler: null, version)
    {
    }

    /// <summary>Builds a client whose default middleware sends through <paramref name="handler"/>. Tests use this.</summary>
    internal static Salable WithHandler(string apiKey, HttpMessageHandler handler, string? baseUrl = null, string? version = null)
    {
        return new Salable(apiKey, baseUrl, httpClient: null, handler, version);
    }

    internal Salable(string apiKey, string? baseUrl, HttpClient? httpClient, HttpMessageHandler? handler, string? version)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("salable: api key is required");
        }

        if (httpClient != null && handler != null)
        {
            throw new ArgumentException("salable: pass either an HTTP client or a handler, not both");
        }

        ApiVersion = ResolveApiVersion(version);
        var origin = ValidateBaseUrl(baseUrl ?? DefaultBaseUrl);
        _httpClient = httpClient != null
            ? ClientSendingVersion(httpClient, ApiVersion)
            : DefaultHttpClient(handler, ApiVersion);

        var authentication = new BaseBearerTokenAuthenticationProvider(
            new ApiKeyAccessTokenProvider(apiKey, AllowedHosts(origin)));
        var adapter = new HttpClientRequestAdapter(
            authentication,
            new JsonFallbackParseNodeFactory(),
            null,
            _httpClient);
        adapter.BaseUrl = origin;

        Api = new SalableClient(adapter).Api;
    }

    /// <summary>Package version from the assembly, or <c>0.0.0</c> for a local checkout.</summary>
    public static string Version
    {
        get
        {
            var installed = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(installed) || installed.StartsWith("dev-", StringComparison.Ordinal))
            {
                return "0.0.0";
            }

            var revision = installed.IndexOf('+', StringComparison.Ordinal);
            if (revision >= 0)
            {
                installed = installed[..revision];
            }

            return installed.StartsWith('v') ? installed[1..] : installed;
        }
    }

    /// <summary>The HTTP client used for every request.</summary>
    internal HttpClient HttpClient => _httpClient;

    /// <summary>
    /// Allows another attempt only when the server asked the client to wait.
    /// Successful writes and other client errors stay put.
    /// </summary>
    internal static bool ShouldRetry(HttpResponseMessage? response)
    {
        if (response == null)
        {
            return true;
        }

        var status = (int)response.StatusCode;
        return status is 429 or 503 or 504;
    }

    private static string ResolveApiVersion(string? version)
    {
        if (version == null)
        {
            return PinnedApiVersion;
        }

        var chosen = version.Trim();
        if (chosen.Length == 0)
        {
            throw new ArgumentException("salable: api version is empty");
        }

        return chosen;
    }

    private static HttpClient DefaultHttpClient(HttpMessageHandler? handler, string version)
    {
        var userAgent = new UserAgentHandlerOption
        {
            ProductName = ProductName,
            ProductVersion = Version,
        };
        var retry = new RetryHandlerOption
        {
            MaxRetry = 3,
            Delay = 2,
            ShouldRetry = (_, _, response) => ShouldRetry(response),
        };
        var handlers = KiotaClientFactory.CreateDefaultHandlers([userAgent, retry]);
        // Inside the retry handler, so each attempt sends the header again.
        handlers.Add(new VersionHandler(version));
        var client = KiotaClientFactory.Create(handlers, handler);
        client.Timeout = DefaultTimeout;
        return client;
    }

    /// <summary>Returns a client that sends <paramref name="version"/> without changing <paramref name="client"/>.</summary>
    private static HttpClient ClientSendingVersion(HttpClient client, string version)
    {
        var versionHandler = new VersionHandler(version)
        {
            InnerHandler = new ForwardingHandler(client),
        };
        return new HttpClient(versionHandler)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    private static string ValidateBaseUrl(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
            || string.IsNullOrEmpty(uri.Host)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException($"salable: invalid base URL \"{baseUrl}\"");
        }

        return baseUrl.TrimEnd('/');
    }

    private static IEnumerable<string> AllowedHosts(string baseUrl)
    {
        var hosts = new List<string> { "salable.app" };
        var host = new Uri(baseUrl).Host;
        if (!hosts.Contains(host, StringComparer.OrdinalIgnoreCase))
        {
            hosts.Add(host);
        }

        return hosts;
    }
}
