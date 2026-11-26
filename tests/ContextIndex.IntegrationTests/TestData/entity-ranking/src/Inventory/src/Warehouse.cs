namespace Acme.Inventory;

/// <summary>A warehouse with one ledger.</summary>
public sealed class Warehouse
{
    private readonly StockLedger stockLedger = StockLedgerFactory.Create();

    public bool Reserve(int quantity) => stockLedger.TryReserve(quantity);
}
