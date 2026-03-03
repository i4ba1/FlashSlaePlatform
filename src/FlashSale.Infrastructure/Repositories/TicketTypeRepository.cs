using FlashSale.Core.Entities;
using FlashSale.Core.Interfaces;
using FlashSale.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FlashSale.Infrastructure.Repositories;

public class TicketTypeRepository : ITicketTypeRepository
{
    private readonly FlashSaleDbContext _context;

    public TicketTypeRepository(FlashSaleDbContext context) => _context = context;

    public async Task<TicketType?> GetByIdAsync(Guid id)
        => await _context.TicketTypes.FirstOrDefaultAsync(t => t.Id == id);

    public async Task<IReadOnlyList<TicketType>> GetByEventIdAsync(Guid eventId)
        => await _context.TicketTypes
            .Where(t => t.EventId == eventId)
            .AsNoTracking()
            .ToListAsync();
}
