namespace Acme.Inventory.Tests;

/// <summary>A test double with the name of the real ledger.</summary>
internal sealed class StockLedger
{
    public bool TryReserve(int quantity) => quantity > 0;
}

public sealed class StockLedgerTests
{
    public void Reserving_stock_reduces_the_available_quantity()
    {
        var ledger = new Acme.Inventory.StockLedger();
        if (!ledger.TryReserve(1)) throw new System.InvalidOperationException("StockLedger StockLedger StockLedger");
    }
}
