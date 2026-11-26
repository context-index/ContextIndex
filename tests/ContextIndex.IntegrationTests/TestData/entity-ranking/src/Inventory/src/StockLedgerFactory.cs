namespace Acme.Inventory;

/// <summary>Creates stock ledgers for new articles.</summary>
public static class StockLedgerFactory
{
    public static StockLedger Create() => new StockLedger();
}
