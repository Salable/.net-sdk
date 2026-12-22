using System.Net;
using System.Net.Http;
using System.Reflection;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Microsoft.Kiota.Http.HttpClientLibrary.Middleware.Options;

namespace Salable;

/// <summary>
/// What every API version's client shares: authentication, the default HTTP stack, and the
/// <c>version</c> header. The clients themselves are generated from versions.json:
/// <c>Salable</c> for v1 and <c>SalableV2</c>, <c>SalableV3</c>, and so on for later versions.
/// Each one carries its version's request builders and models on <c>Api</c> and sends the same
/// version on every request, so the two cannot disagree.
/// The default client calls <c>https://salable.app</c>, times out after 30 seconds, retries 429, 503,
/// and 504, and sends a <c>salable-dotnet/&lt;version&gt;</c> User-Agent.
/// A client passed as <c>httpClient</c> replaces the default timeout, retries, and User-Agent.
/// Set those on that client if you still want them. It still sends the version header, and that
/// client is not modified.
/// </summary>
public abstract class SalableBase
{
    /// <summary>Production Salable API origin.</summary>
    public const string DefaultBaseUrl = "https://salable.app";

    /// <summary>Applied when the caller does not pass a custom HTTP client.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private const string ProductName = "salable-dotnet";

    /// <summary>API version this client was built for. Sent on the <c>version</c> header.</summary>
    public string ApiVersion { get; }

    /// <summary>Adapter the generated client for this version sends through.</summary>
    private protected IRequestAdapter Adapter { get; }

    private readonly HttpClient _httpClient;

    /// <summary>
    /// Shared by every version's client. <paramref name="handler"/> sits under the default
    /// middleware and is for tests. Do not pass it together with <paramref name="httpClient"/>.
    /// </summary>
    private protected SalableBase(string apiKey, string? baseUrl, HttpClient? httpClient, HttpMessageHandler? handler, string apiVersion)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("salable: api key is required");
        }

        if (httpClient != null && handler != null)
        {
            throw new ArgumentException("salable: pass either an HTTP client or a handler, not both");
        }

        ApiVersion = apiVersion;
        var origin = ValidateBaseUrl(baseUrl ?? DefaultBaseUrl);
        _httpClient = httpClient != null
            ? ClientSendingVersion(httpClient, ApiVersion)
            : DefaultHttpClient(handler, ApiVersion);

        var authentication = new BaseBearerTokenAuthenticationProvider(
            new ApiKeyAccessTokenProvider(apiKey, AllowedHosts(origin)));
        Adapter = new HttpClientRequestAdapter(
            authentication,
            new JsonFallbackParseNodeFactory(),
            null,
            _httpClient)
        {
            BaseUrl = origin,
        };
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
