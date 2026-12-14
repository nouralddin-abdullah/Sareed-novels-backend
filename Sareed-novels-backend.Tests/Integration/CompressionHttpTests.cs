using System.IO.Compression;
using System.Net;
using System.Text.Json;

namespace Sareed_novels_backend.Tests.Integration;

/// <summary>
/// Responses leave compressed (Brotli or gzip) when the client accepts it, and plain when it doesn't: the host doesn't
/// compress the API's JSON itself.
/// </summary>
[Collection(ReaderApiCollection.Name)]
public class CompressionHttpTests(SardApiFactory api)
{
    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    public async Task Json_leaves_compressed_when_the_client_accepts_it(string encoding)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/seo/sitemap");
        request.Headers.AcceptEncoding.ParseAdd(encoding);

        using var response = await api.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([encoding], response.Content.Headers.ContentEncoding);
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
        await using var compressed = await response.Content.ReadAsStreamAsync();
        await using Stream plain = encoding == "br"
            ? new BrotliStream(compressed, CompressionMode.Decompress)
            : new GZipStream(compressed, CompressionMode.Decompress);
        using var json = await JsonDocument.ParseAsync(plain);
        Assert.Equal(JsonValueKind.Array, json.RootElement.ValueKind);
    }

    [Fact]
    public async Task Without_accept_encoding_it_stays_plain()
    {
        using var response = await api.CreateClient().GetAsync("/api/seo/sitemap");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(response.Content.Headers.ContentEncoding);
        Assert.Equal(JsonValueKind.Array, (await response.OkJson()).ValueKind);
    }
}
