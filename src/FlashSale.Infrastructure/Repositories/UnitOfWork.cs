using FlashSale.Core.Interfaces;
using FlashSale.Infrastructure.Data;

namespace FlashSale.Infrastructure.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly FlashSaleDbContext _context;

    public IEventRepository Events { get; }
    public ITicketTypeRepository TicketTypes { get; }
    public IOrderRepository Orders { get; }

    public UnitOfWork(FlashSaleDbContext context)
    {
        _context = context;
        Events = new EventRepository(context);
        TicketTypes = new TicketTypeRepository(context);
        Orders = new OrderRepository(context);
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => _context.SaveChangesAsync(cancellationToken);

    public void Dispose() => _context.Dispose();
}
