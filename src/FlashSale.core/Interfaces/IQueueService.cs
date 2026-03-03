namespace FlashSale.Core.Interfaces;

public interface IQueueService
{
    Task SendOrderMessageAsync(Guid orderId);
}
