using System.Threading.Tasks;
using Xunit;
using Zer0Talk.Services;

namespace Zer0Talk.Tests;

public class ContactRequestAdmissionTests
{
    [Fact]
    public async Task OnInboundRequest_DropsRequestsWhenPendingQueueIsFull()
    {
        var service = new ContactRequestsService(null!, null!, null!, new ContactManager(), null!);

        for (var index = 0; index < ContactRequestsService.MaxPendingInboundRequests + 10; index++)
        {
            await service.OnInboundRequestAsync($"peer-{index}", $"nonce-{index}", $"Peer {index}");
        }

        Assert.Equal(ContactRequestsService.MaxPendingInboundRequests, service.PendingInboundRequests.Count);
    }

    [Fact]
    public async Task OnInboundRequest_DeduplicatesPendingUidAndAppliesCooldownAfterClear()
    {
        var service = new ContactRequestsService(null!, null!, null!, new ContactManager(), null!);

        await service.OnInboundRequestAsync("peer-repeat", "nonce-first", "Peer");
        await service.OnInboundRequestAsync("peer-repeat", "nonce-second", "Peer");
        Assert.Single(service.PendingInboundRequests);

        service.ClearAllPendingInbound();
        await service.OnInboundRequestAsync("peer-repeat", "nonce-third", "Peer");

        Assert.Empty(service.PendingInboundRequests);
    }
}
