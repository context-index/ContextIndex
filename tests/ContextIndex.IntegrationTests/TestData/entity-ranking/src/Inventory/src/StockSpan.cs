namespace Acme.Inventory;

/// <summary>A range of stock positions.</summary>
public readonly partial struct StockSpan
{
    private readonly int start;
    private readonly int end;

    public StockSpan(int start, int end)
    {
        this.start = start;
        this.end = end;
    }

    public int Length => end - start;
}
