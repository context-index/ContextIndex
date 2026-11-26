namespace Acme.Inventory;

/// <summary>Keeps the reserved and available quantity of one article.</summary>
public partial class StockLedger
{
    private int available = 100;
    private int reserved;

    public StockLedger()
    {
    }

    /// <summary>Reserves stock with the two-phase reservation protocol described in docs/design/stock-ledger.md.</summary>
    public bool TryReserve(int quantity)
    {
        if (quantity <= 0 || quantity > available) return false;
        return TryInsertEntry(quantity);
    }

    private bool TryInsertEntry(int quantity)
    {
        available -= quantity;
        reserved += quantity;
        return true;
    }
}
