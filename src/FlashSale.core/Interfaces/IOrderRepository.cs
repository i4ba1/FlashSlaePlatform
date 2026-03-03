using FlashSale.Core.Entities;

namespace FlashSale.Core.Interfaces;

public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(Guid id);
    Task AddAsync(Order entity);
    void Update(Order entity);
}
