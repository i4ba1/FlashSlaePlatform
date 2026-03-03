namespace FlashSale.Core.DTOs;

public record ReserveTicketRequest(
    Guid TicketTypeId,
    string CustomerEmail,
    int Quantity);
