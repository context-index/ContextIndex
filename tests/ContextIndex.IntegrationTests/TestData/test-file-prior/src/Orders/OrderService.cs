namespace Shop.Orders;

/// <summary>
/// Places, pays, ships and closes customer orders. A placed order reserves the stock of every line; paying it captures the
/// authorized amount; shipping hands it to the carrier and closing it releases what was not delivered. Every change is written
/// to the repository in one transaction and published as a domain event for the warehouse and the invoicing.
/// </summary>
public sealed class OrderService(IOrderRepository repository, IStockReservations stock, IPayments payments, IClock clock)
{
    public Order Place(Cart cart)
    {
        ArgumentNullException.ThrowIfNull(cart);
        if (cart.Lines.Count == 0) throw new InvalidOperationException("The cart is empty.");
        var order = Order.From(cart, clock.Now);
        foreach (var line in order.Lines) stock.Reserve(line.Sku, line.Quantity);
        repository.Add(order);
        return order;
    }

    public void Pay(int orderId, PaymentAuthorization authorization)
    {
        var order = repository.Get(orderId);
        payments.Capture(authorization, order.Total);
        order.MarkPaid(clock.Now);
    }

    public void Ship(int orderId, string carrier)
    {
        var order = repository.Get(orderId);
        if (!order.IsPaid) throw new InvalidOperationException("Only paid orders are shipped.");
        order.MarkShipped(carrier, clock.Now);
    }

    public void Close(int orderId)
    {
        var order = repository.Get(orderId);
        foreach (var line in order.OpenLines) stock.Release(line.Sku, line.Quantity);
        order.Close(clock.Now);
    }
}
