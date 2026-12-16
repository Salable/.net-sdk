using System.Net;
using System.Text;
using Salable.Client.Models;
using Xunit;

namespace Salable.Sdk.Tests;

public class SalableTests
{
    [Fact]
    public void RejectsEmptyApiKey()
    {
        foreach (var apiKey in new[] { "", "   " })
        {
            var exception = Assert.Throws<ArgumentException>(() => new Salable(apiKey));
            Assert.Contains("api key is required", exception.Message);
        }
    }

    [Fact]
    public void RejectsInvalidBaseUrl()
    {
        foreach (var baseUrl in new[] { "not a url", "ftp://example.com" })
        {
            var exception = Assert.Throws<ArgumentException>(() => new Salable("key", baseUrl: baseUrl));
            Assert.Contains("invalid base URL", exception.Message);
        }
    }

    [Fact]
    public void RejectsHandlerAndHttpClientTogether()
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            new Salable("key", null, new HttpClient(), new RecordingHandler(), null));
        Assert.Contains("not both", exception.Message);
    }

    [Fact]
    public void DefaultClientHasTimeout()
    {
        var salable = new Salable("key");
        Assert.Equal(Salable.DefaultTimeout, salable.HttpClient.Timeout);
    }

    [Fact]
    public void CustomHttpClientReplacesDefaultStack()
    {
        var custom = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var headers = custom.DefaultRequestHeaders;
        var salable = new Salable("key", httpClient: custom);

        Assert.Same(headers, custom.DefaultRequestHeaders);
        Assert.NotSame(custom, salable.HttpClient);
        Assert.Equal(TimeSpan.FromSeconds(5), custom.Timeout);
    }

    [Fact]
    public void RejectsEmptyApiVersion()
    {
        var exception = Assert.Throws<ArgumentException>(() => new Salable("key", version: "  "));
        Assert.Contains("api version is empty", exception.Message);
    }

    [Fact]
    public async Task DefaultClientSendsPinnedVersion()
    {
        var handler = new RecordingHandler();
        var salable = Salable.WithHandler("secret-key", handler);

        await salable.Api.Products.GetAsync();

        Assert.Equal(Salable.PinnedApiVersion, salable.ApiVersion);
        Assert.Equal(Salable.PinnedApiVersion, Header(handler, "version"));
        Assert.Equal("Bearer secret-key", Header(handler, "Authorization"));
    }

    [Fact]
    public async Task VersionSendsChosenString()
    {
        var handler = new RecordingHandler();
        var salable = Salable.WithHandler("secret-key", handler, version: "v2");

        await salable.Api.Products.GetAsync();

        Assert.Equal("v2", salable.ApiVersion);
        Assert.Equal("v2", Header(handler, "version"));
        Assert.Equal("Bearer secret-key", Header(handler, "Authorization"));
    }

    [Fact]
    public async Task TwoClientsSendTheirOwnVersions()
    {
        var firstHandler = new RecordingHandler();
        var secondHandler = new RecordingHandler();
        var first = Salable.WithHandler("first-key", firstHandler);
        var second = Salable.WithHandler("second-key", secondHandler, version: "v2");

        await first.Api.Products.GetAsync();
        await second.Api.Products.GetAsync();

        Assert.Equal("v1", Header(firstHandler, "version"));
        Assert.Equal("Bearer first-key", Header(firstHandler, "Authorization"));
        Assert.Equal("v2", Header(secondHandler, "version"));
        Assert.Equal("Bearer second-key", Header(secondHandler, "Authorization"));
    }

    [Fact]
    public async Task CustomHttpClientSendsVersionHeader()
    {
        var handler = new RecordingHandler();
        var custom = new HttpClient(handler);
        var headers = custom.DefaultRequestHeaders;
        var salable = new Salable("secret-key", httpClient: custom, version: "v2");

        await salable.Api.Products.GetAsync();

        Assert.Same(headers, custom.DefaultRequestHeaders);
        Assert.Equal("v2", Header(handler, "version"));
        Assert.Equal("Bearer secret-key", Header(handler, "Authorization"));
    }

    [Fact]
    public void VersionReadsPackageVersion()
    {
        Assert.Equal(ReadPackageVersion(), Salable.Version);
    }

    private static string ReadPackageVersion()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var project = Path.Combine(directory.FullName, "src", "Salable.Sdk", "Salable.Sdk.csproj");
            if (File.Exists(project))
            {
                foreach (var line in File.ReadLines(project))
                {
                    var trimmed = line.Trim();
                    const string open = "<Version>";
                    const string close = "</Version>";
                    if (trimmed.StartsWith(open, StringComparison.Ordinal) && trimmed.EndsWith(close, StringComparison.Ordinal))
                    {
                        return trimmed[open.Length..^close.Length];
                    }
                }
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Package version was not found in Salable.Sdk.csproj.");
    }

    [Fact]
    public async Task ProductsListSendsBearerTokenUserAgentAndQuery()
    {
        var handler = new RecordingHandler();
        handler.Responder = _ => RecordingHandler.Json(
            200,
            "{\"data\":[],\"hasMore\":false,\"nextCursor\":\"cursor-1\",\"previousCursor\":null}");
        var salable = Salable.WithHandler("secret-key", handler);

        var products = await salable.Api.Products.GetAsync(config =>
        {
            config.QueryParameters.Limit = 20;
            config.QueryParameters.After = "cursor-from-previous-page";
        });

        Assert.NotNull(products);
        Assert.Equal("cursor-1", products.NextCursor);
        Assert.Equal("Bearer secret-key", Header(handler, "Authorization"));
        Assert.Contains("salable-dotnet/", Header(handler, "User-Agent"));
        var path = handler.LastRequest!.RequestUri!.PathAndQuery;
        Assert.StartsWith("/api/products?", path);
        Assert.Contains("limit=20", path);
        Assert.Contains("after=cursor-from-previous-page", path);
    }

    [Fact]
    public async Task CustomBaseUrlReceivesBearerToken()
    {
        var handler = new RecordingHandler();
        var salable = Salable.WithHandler("secret-key", handler, baseUrl: "https://staging.example.com/");

        await salable.Api.Products.GetAsync();

        Assert.Equal("Bearer secret-key", Header(handler, "Authorization"));
        Assert.Equal("staging.example.com", handler.LastRequest!.RequestUri!.Host);
        Assert.Equal("/api/products", handler.LastRequest.RequestUri.AbsolutePath);
    }

    [Fact]
    public async Task ProductsCreateSendsJsonBody()
    {
        var handler = new RecordingHandler();
        handler.Responder = _ => RecordingHandler.Json(
            201,
            "{\"data\":{\"id\":\"prod_123\",\"name\":\"Demo Product\",\"isActive\":true}}");
        var salable = Salable.WithHandler("secret-key", handler);
        var body = new CreateProductRequestSchema
        {
            Name = "Demo Product",
            IsActive = true,
        };

        var created = await salable.Api.Products.PostAsync(body);

        Assert.NotNull(created);
        Assert.NotNull(created.Data);
        Assert.Equal("prod_123", created.Data.Id);
        Assert.StartsWith("application/json", Header(handler, "Content-Type"));
        Assert.Null(handler.LastRequest!.Content!.Headers.ContentEncoding.FirstOrDefault());
        Assert.NotNull(handler.LastBody);
        Assert.Contains("Demo Product", handler.LastBody);
        Assert.Contains("isActive", handler.LastBody);
    }

    [Fact]
    public async Task ProductsCreateReadsJsonLabeledTextPlain()
    {
        var handler = new RecordingHandler();
        handler.Responder = _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Created);
            response.Content = new StringContent(
                "{\"data\":{\"id\":\"prod_text\",\"name\":\"Demo Product\",\"isActive\":true}}",
                Encoding.UTF8,
                "text/plain");
            return response;
        };
        var salable = Salable.WithHandler("secret-key", handler);
        var body = new CreateProductRequestSchema
        {
            Name = "Demo Product",
            IsActive = true,
        };

        var created = await salable.Api.Products.PostAsync(body);

        Assert.NotNull(created?.Data);
        Assert.Equal("prod_text", created.Data.Id);
    }

    [Fact]
    public async Task ApiErrorIsErrorResponseBody()
    {
        var handler = new RecordingHandler();
        handler.Responder = _ => RecordingHandler.Json(404, "{\"title\":\"Not found\",\"detail\":\"missing product\"}");
        var salable = Salable.WithHandler("secret-key", handler);

        var error = await Assert.ThrowsAsync<ErrorResponseBody>(() => salable.Api.Products["missing"].GetAsync());

        Assert.Equal(404, error.ResponseStatusCode);
        Assert.Equal("Not found", error.Title);
        Assert.Equal("missing product", error.Detail);
    }

    [Fact]
    public void ShouldRetry()
    {
        Assert.True(Salable.ShouldRetry(null));
        foreach (var status in new[] { 429, 503, 504 })
        {
            Assert.True(Salable.ShouldRetry(RecordingHandler.Json(status, "{}")));
        }

        foreach (var status in new[] { 200, 201, 400, 404 })
        {
            Assert.False(Salable.ShouldRetry(RecordingHandler.Json(status, "{}")));
        }
    }

    private static string? Header(RecordingHandler handler, string name)
    {
        if (handler.LastRequest!.Content?.Headers.TryGetValues(name, out var contentValues) == true)
        {
            return string.Join(", ", contentValues);
        }

        return handler.LastRequest.Headers.TryGetValues(name, out var values)
            ? string.Join(", ", values)
            : null;
    }
}

sealed class RecordingHandler : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }

    public string? LastBody { get; private set; }

    public Func<HttpRequestMessage, HttpResponseMessage>? Responder { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        if (request.Content != null)
        {
            LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
        }

        return Responder?.Invoke(request) ?? Json(200, "{\"data\":[],\"hasMore\":false}");
    }

    public static HttpResponseMessage Json(int status, string body)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status);
        response.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return response;
    }
}
