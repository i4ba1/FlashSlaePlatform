using FlashSale.Core.Enums;

namespace FlashSale.Core.DTOs;

public record OrderResponse(
    Guid Id,
    Guid TicketTypeId,
    string CustomerEmail,
    int Quantity,
    decimal TotalPrice,
    OrderStatus Status,
    DateTime CreatedAt,
    DateTime? ProcessedAt);
