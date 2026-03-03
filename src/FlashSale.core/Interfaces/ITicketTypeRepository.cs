using FlashSale.Core.Entities;

namespace FlashSale.Core.Interfaces;

public interface ITicketTypeRepository
{
    Task<TicketType?> GetByIdAsync(Guid id);
    Task<IReadOnlyList<TicketType>> GetByEventIdAsync(Guid eventId);
}
