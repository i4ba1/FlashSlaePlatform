namespace FlashSale.Core.Interfaces;

public interface IUnitOfWork : IDisposable
{
    IEventRepository Events { get; }
    ITicketTypeRepository TicketTypes { get; }
    IOrderRepository Orders { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
