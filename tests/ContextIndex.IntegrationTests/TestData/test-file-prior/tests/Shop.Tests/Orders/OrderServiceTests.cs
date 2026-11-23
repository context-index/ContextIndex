namespace Shop.Tests.Orders;

public sealed class OrderServiceTests
{
    private static OrderService NewOrderService() => new OrderService(new FakeRepo(), new FakeStock(), new FakePay(), new FixedClock());

    [Fact] public void OrderService_places() => Assert.NotNull(NewOrderService().Place(Carts.One()));
    [Fact] public void OrderService_pays() => NewOrderService().Pay(1, Auth.Ok());
    [Fact] public void OrderService_ships() => NewOrderService().Ship(1, "post");
    [Fact] public void OrderService_closes() => NewOrderService().Close(1);
    [Fact] public void OrderService_rejects_empty_carts() => Assert.Throws<InvalidOperationException>(() => NewOrderService().Place(Carts.Empty()));
}
