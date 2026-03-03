namespace FlashSale.Core.DTOs;

public record CreateEventRequest(
    string Name,
    string Description,
    string Venue,
    DateTime EventDate,
    List<CreateTicketTypeRequest> TicketTypes);

public record CreateTicketTypeRequest(
    string Name,
    decimal Price,
    int TotalQuantity,
    DateTime SaleStartsAt,
    DateTime SaleEndsAt);
