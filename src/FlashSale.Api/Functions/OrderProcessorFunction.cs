using System.Text;
using System.Text.Json;
using FlashSale.Core.Enums;
using FlashSale.Core.Interfaces;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace FlashSale.Api.Functions;

public class OrderProcessorFunction
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<OrderProcessorFunction> _logger;

    public OrderProcessorFunction(IUnitOfWork unitOfWork, ILogger<OrderProcessorFunction> logger)
    {
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    [Function("ProcessOrder")]
    public async Task ProcessOrder(
        [QueueTrigger("order-processing", Connection = "AzureWebJobsStorage")] string queueMessage)
    {
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(queueMessage));
        var message = JsonSerializer.Deserialize<OrderQueueMessage>(decoded,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        if (message is null)
        {
            _logger.LogWarning("Invalid queue message received.");
            return;
        }

        var order = await _unitOfWork.Orders.GetByIdAsync(message.OrderId);
        if (order is null)
        {
            _logger.LogWarning("Order {OrderId} not found.", message.OrderId);
            return;
        }

        order.Status = OrderStatus.Processing;
        await _unitOfWork.SaveChangesAsync();

        // Simulate payment processing
        var paymentSuccess = SimulatePayment();

        if (paymentSuccess)
        {
            order.Status = OrderStatus.Confirmed;
            order.ProcessedAt = DateTime.UtcNow;
            _logger.LogInformation("Order {OrderId} confirmed.", order.Id);
        }
        else
        {
            order.Status = OrderStatus.Failed;
            order.ProcessedAt = DateTime.UtcNow;

            // Restore ticket availability
            var ticketType = await _unitOfWork.TicketTypes.GetByIdAsync(order.TicketTypeId);
            if (ticketType is not null)
            {
                ticketType.AvailableQuantity += order.Quantity;
            }

            _logger.LogWarning("Order {OrderId} payment failed. Tickets restored.", order.Id);
        }

        await _unitOfWork.SaveChangesAsync();
    }

    private static bool SimulatePayment()
    {
        // 90% success rate simulation
        return Random.Shared.Next(1, 11) <= 9;
    }

    private record OrderQueueMessage(Guid OrderId);
}
