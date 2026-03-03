using FlashSale.Core.Enums;

namespace FlashSale.Core.Entities;

public class Order
{
    public Guid Id { get; set; }
    public Guid TicketTypeId { get; set; }
    public string CustomerEmail { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal TotalPrice { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAt { get; set; }

    public TicketType TicketType { get; set; } = null!;
}
