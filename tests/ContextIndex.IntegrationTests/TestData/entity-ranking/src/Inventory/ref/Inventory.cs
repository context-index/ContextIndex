// Reference-assembly source: the public surface of Acme.Inventory, compiled into the reference assembly. Bodies only throw.
namespace Acme.Inventory
{
    public partial class StockLedger
    {
        public StockLedger() { throw null; }
        public bool TryReserve(int quantity) { throw null; }
    }

    public readonly partial struct StockSpan
    {
        public int Length { get { throw null; } }
    }
}
