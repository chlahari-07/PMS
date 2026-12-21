using Common;
using Microsoft.EntityFrameworkCore;
using OrderService.Data;
using OrderService.Models;

namespace OrderService.Repositories;

public interface IOrderRepository
{
    Task<Order?> GetCartByDoctorIdAsync(int doctorId);
    Task<OrderItem?> GetCartItemByIdAsync(int itemId);
    Task DeleteOrderItemsAsync(IEnumerable<OrderItem> items);

    Task<IEnumerable<Order>> GetAllOrdersAsync();
    Task<IEnumerable<Order>> GetOrdersByDoctorIdAsync(int doctorId);
    Task<Order?> GetCurrentPendingOrderByDoctorIdAsync(int doctorId);
    Task<IEnumerable<Order>> GetOrdersByStatusAsync(string orderStatus);
    Task<Order?> GetOrderByIdAsync(int orderId);
    Task<Order> CreateOrderAsync(Order order);
    Task UpdateOrderAsync(Order order);
    Task<bool> ExistsAsync(int orderId);
    Task ExecuteInTransactionAsync(Func<Task> action);
    Task SaveChangesAsync();
}

public class OrderRepository : IOrderRepository
{
    private readonly OrderDbContext _context;

    public OrderRepository(OrderDbContext context)
    {
        _context = context;
    }

    public async Task<Order?> GetCartByDoctorIdAsync(int doctorId)
    {
        return await _context.Orders
            .Include(o => o.OrderItems)
            .FirstOrDefaultAsync(o => o.DoctorID == doctorId && o.OrderStatus == OrderStatuses.Cart);
    }

    public async Task<OrderItem?> GetCartItemByIdAsync(int itemId)
    {
        return await _context.OrderItems
            .Include(oi => oi.Order)
            .ThenInclude(o => o!.OrderItems)
            .FirstOrDefaultAsync(oi => oi.OrderItemId == itemId && oi.Order != null && oi.Order.OrderStatus == OrderStatuses.Cart);
    }

    public async Task DeleteOrderItemsAsync(IEnumerable<OrderItem> items)
    {
        _context.OrderItems.RemoveRange(items);
        await _context.SaveChangesAsync();
    }

    public async Task<IEnumerable<Order>> GetAllOrdersAsync()
    {
        return await _context.Orders
            .Include(o => o.OrderItems)
            .AsNoTracking()
            .Where(o => o.OrderStatus != OrderStatuses.Cart)
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();
    }

    public async Task<IEnumerable<Order>> GetOrdersByDoctorIdAsync(int doctorId)
    {
        return await _context.Orders
            .Include(o => o.OrderItems)
            .AsNoTracking()
            .Where(o => o.DoctorID == doctorId && o.OrderStatus != OrderStatuses.Cart)
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();
    }

    public async Task<Order?> GetCurrentPendingOrderByDoctorIdAsync(int doctorId)
    {
        return await _context.Orders
            .Include(o => o.OrderItems)
            .Where(o => o.DoctorID == doctorId &&
                        o.OrderStatus == OrderStatuses.Pending &&
                        o.PaymentStatus != PaymentStatuses.Successful)
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.OrderId)
            .FirstOrDefaultAsync();
    }

    public async Task<IEnumerable<Order>> GetOrdersByStatusAsync(string orderStatus)
    {
        return await _context.Orders
            .Include(o => o.OrderItems)
            .AsNoTracking()
            .Where(o => o.OrderStatus != OrderStatuses.Cart &&
                        o.OrderStatus.ToLower() == orderStatus.Trim().ToLower())
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();
    }

    public async Task<Order?> GetOrderByIdAsync(int orderId)
    {
        return await _context.Orders
            .Include(o => o.OrderItems)
            .FirstOrDefaultAsync(o => o.OrderId == orderId && o.OrderStatus != OrderStatuses.Cart);
    }

    public async Task<Order> CreateOrderAsync(Order order)
    {
        await _context.Orders.AddAsync(order);
        await _context.SaveChangesAsync();
        return order;
    }

    public async Task UpdateOrderAsync(Order order)
    {
        _context.Orders.Update(order);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> ExistsAsync(int orderId)
    {
        return await _context.Orders.AnyAsync(o => o.OrderId == orderId && o.OrderStatus != OrderStatuses.Cart);
    }

    public async Task ExecuteInTransactionAsync(Func<Task> action)
    {
        if (!_context.Database.IsRelational())
        {
            await action();
            return;
        }

        var strategy = _context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            await action();
            await transaction.CommitAsync();
        });
    }

    public async Task SaveChangesAsync()
    {
        await _context.SaveChangesAsync();
    }
}
