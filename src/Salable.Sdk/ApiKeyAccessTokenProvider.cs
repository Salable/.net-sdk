using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Kiota.Abstractions.Authentication;

namespace Salable;

/// <summary>Sends the API key as a bearer token when the request host is allowed.</summary>
sealed class ApiKeyAccessTokenProvider : IAccessTokenProvider
{
    private readonly string _apiKey;

    public ApiKeyAccessTokenProvider(string apiKey, IEnumerable<string> allowedHosts)
    {
        _apiKey = apiKey;
        AllowedHostsValidator = new AllowedHostsValidator(allowedHosts);
    }

    public AllowedHostsValidator AllowedHostsValidator { get; }

    public Task<string> GetAuthorizationTokenAsync(
        Uri uri,
        Dictionary<string, object>? additionalAuthenticationContext = null,
        CancellationToken cancellationToken = default)
    {
        if (!AllowedHostsValidator.IsUrlHostValid(uri))
        {
            return Task.FromResult(string.Empty);
        }

        return Task.FromResult(_apiKey);
    }
}
