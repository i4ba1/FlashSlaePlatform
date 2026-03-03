using FlashSale.Core.Entities;
using FlashSale.Core.Interfaces;
using FlashSale.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FlashSale.Infrastructure.Repositories;

public class OrderRepository : IOrderRepository
{
    private readonly FlashSaleDbContext _context;

    public OrderRepository(FlashSaleDbContext context) => _context = context;

    public async Task<Order?> GetByIdAsync(Guid id)
        => await _context.Orders
            .Include(o => o.TicketType)
            .FirstOrDefaultAsync(o => o.Id == id);

    public async Task AddAsync(Order entity)
        => await _context.Orders.AddAsync(entity);

    public void Update(Order entity)
        => _context.Orders.Update(entity);
}
