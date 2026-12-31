using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Zer0Talk.Services;

namespace Zer0Talk.Tests;

public sealed class LinkPreviewSafetyTests
{
    [Theory]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://[::]/")]
    public async Task GetPreviewAsync_RejectsLocalTargetsBeforeSendingRequest(string url)
    {
        var handler = new CountingHandler();
        using var client = new HttpClient(handler);
        using var service = new LinkPreviewService(client);

        var preview = await service.GetPreviewAsync(url, CancellationToken.None);

        Assert.Null(preview);
        Assert.Equal(0, handler.RequestCount);
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
