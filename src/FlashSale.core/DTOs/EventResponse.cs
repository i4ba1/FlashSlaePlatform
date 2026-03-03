using FlashSale.Core.Enums;

namespace FlashSale.Core.DTOs;

public record EventResponse(
    Guid Id,
    string Name,
    string Description,
    string Venue,
    DateTime EventDate,
    EventStatus Status,
    DateTime CreatedAt,
    List<TicketTypeResponse> TicketTypes);

public record TicketTypeResponse(
    Guid Id,
    string Name,
    decimal Price,
    int TotalQuantity,
    int AvailableQuantity,
    DateTime SaleStartsAt,
    DateTime SaleEndsAt);
