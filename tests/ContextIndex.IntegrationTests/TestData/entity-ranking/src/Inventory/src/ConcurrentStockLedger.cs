namespace Acme.Inventory;

/// <summary>A stock ledger that several threads may reserve from.</summary>
public sealed class ConcurrentStockLedger
{
    private readonly object gate = new();
    private readonly StockLedger inner = new();

    public bool TryReserve(int quantity)
    {
        lock (gate) return inner.TryReserve(quantity);
    }
}
