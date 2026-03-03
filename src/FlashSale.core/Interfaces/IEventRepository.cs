using FlashSale.Core.Entities;

namespace FlashSale.Core.Interfaces;

public interface IEventRepository
{
    Task<Event?> GetByIdAsync(Guid id);
    Task<IReadOnlyList<Event>> GetAllAsync();
    Task AddAsync(Event entity);
    void Update(Event entity);
    void Delete(Event entity);
}
