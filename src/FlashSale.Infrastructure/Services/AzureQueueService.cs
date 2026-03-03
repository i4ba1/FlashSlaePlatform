using System.Text.Json;
using Azure.Storage.Queues;
using FlashSale.Core.Interfaces;

namespace FlashSale.Infrastructure.Services;

public class AzureQueueService : IQueueService
{
    private const string QueueName = "order-processing";
    private readonly QueueServiceClient _queueServiceClient;

    public AzureQueueService(QueueServiceClient queueServiceClient)
    {
        _queueServiceClient = queueServiceClient;
    }

    public async Task SendOrderMessageAsync(Guid orderId)
    {
        var queueClient = _queueServiceClient.GetQueueClient(QueueName);
        await queueClient.CreateIfNotExistsAsync();

        var message = JsonSerializer.Serialize(new { OrderId = orderId });
        await queueClient.SendMessageAsync(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(message)));
    }
}
