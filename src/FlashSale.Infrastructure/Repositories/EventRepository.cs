using FlashSale.Core.Entities;
using FlashSale.Core.Interfaces;
using FlashSale.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FlashSale.Infrastructure.Repositories;

public class EventRepository : IEventRepository
{
    private readonly FlashSaleDbContext _context;

    public EventRepository(FlashSaleDbContext context) => _context = context;

    public async Task<Event?> GetByIdAsync(Guid id)
        => await _context.Events
            .Include(e => e.TicketTypes)
            .FirstOrDefaultAsync(e => e.Id == id);

    public async Task<IReadOnlyList<Event>> GetAllAsync()
        => await _context.Events
            .Include(e => e.TicketTypes)
            .AsNoTracking()
            .ToListAsync();

    public async Task AddAsync(Event entity)
        => await _context.Events.AddAsync(entity);

    public void Update(Event entity)
        => _context.Events.Update(entity);

    public void Delete(Event entity)
        => _context.Events.Remove(entity);
}
