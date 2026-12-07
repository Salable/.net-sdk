using System.Text;
using Microsoft.Kiota.Abstractions.Serialization;
using Microsoft.Kiota.Serialization.Json;

namespace Salable;

/// <summary>
/// Reads a JSON body when a response is labeled text/plain.
/// Kiota's text parser rejects objects, which surfaces as a parse error on create and update
/// calls that return JSON with a text/plain content type.
/// </summary>
sealed class JsonFallbackParseNodeFactory : IParseNodeFactory
{
    private readonly JsonParseNodeFactory _json = new();

    public string ValidContentType => throw new NotSupportedException("the factory supports multiple content types");

    public async Task<IParseNode> GetRootParseNodeAsync(string contentType, Stream content, CancellationToken cancellationToken = default)
    {
        var mediaType = contentType.Split(';', 2)[0].Trim();
        if (mediaType.Equals("text/plain", StringComparison.OrdinalIgnoreCase))
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            var bytes = buffer.ToArray();
            if (LooksLikeJson(bytes))
            {
                return await _json.GetRootParseNodeAsync("application/json", new MemoryStream(bytes), cancellationToken).ConfigureAwait(false);
            }

            var snippet = Encoding.UTF8.GetString(bytes).Trim();
            if (snippet.Length > 200)
            {
                snippet = snippet[..200];
            }

            throw new ArgumentException("salable: server returned text/plain instead of JSON: " + snippet);
        }

        return await ParseNodeFactoryRegistry.DefaultInstance.GetRootParseNodeAsync(contentType, content, cancellationToken).ConfigureAwait(false);
    }

    private static bool LooksLikeJson(byte[] content)
    {
        var index = 0;
        while (index < content.Length && IsAsciiWhitespace(content[index]))
        {
            index++;
        }

        return index < content.Length && (content[index] == '{' || content[index] == '[');
    }

    private static bool IsAsciiWhitespace(byte value)
    {
        return value is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t';
    }
}
