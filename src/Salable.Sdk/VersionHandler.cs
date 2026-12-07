using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Salable;

/// <summary>
/// Sends the API version on every request from this client.
/// Registered inside the retry handler, so each attempt sends the same header.
/// </summary>
sealed class VersionHandler : DelegatingHandler
{
    private readonly string _version;

    public VersionHandler(string version)
    {
        _version = version;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Remove("version");
        request.Headers.TryAddWithoutValidation("version", _version);
        return base.SendAsync(request, cancellationToken);
    }
}
