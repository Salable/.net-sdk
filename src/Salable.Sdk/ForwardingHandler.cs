using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Salable;

/// <summary>
/// Sends through a caller-supplied <see cref="HttpClient"/> without disposing it or changing it.
/// The incoming request was already handed to this pipeline, so it is copied before the forward.
/// </summary>
sealed class ForwardingHandler : HttpMessageHandler
{
    private readonly HttpClient _client;

    public ForwardingHandler(HttpClient client)
    {
        _client = client;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var forward = await Copy(request, cancellationToken).ConfigureAwait(false);
        try
        {
            return await _client.SendAsync(forward, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            forward.Dispose();
        }
    }

    private static async Task<HttpRequestMessage> Copy(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var copy = new HttpRequestMessage(request.Method, request.RequestUri)
        {
            Version = request.Version,
            VersionPolicy = request.VersionPolicy,
        };
        foreach (var header in request.Headers)
        {
            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (request.Content != null)
        {
            var bytes = await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var content = new ByteArrayContent(bytes);
            foreach (var header in request.Content.Headers)
            {
                content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            copy.Content = content;
        }

        return copy;
    }

    protected override void Dispose(bool disposing)
    {
        // The caller owns the HttpClient.
    }
}
