using FlashSale.Core.Enums;

namespace FlashSale.Core.DTOs;

public record UpdateEventRequest(
    string Name,
    string Description,
    string Venue,
    DateTime EventDate,
    EventStatus Status);
