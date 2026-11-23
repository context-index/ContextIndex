from dataclasses import dataclass, field


@dataclass
class ShoppingCart:
    """Items a customer is about to buy, with quantities, a coupon and the delivery country used for the VAT rate."""

    items: list = field(default_factory=list)
    coupon: str | None = None
    country: str = "CH"

    def add(self, sku, quantity=1):
        if quantity <= 0:
            raise ValueError("quantity must be positive")
        self.items.append((sku, quantity))

    def remove(self, sku):
        self.items = [(s, q) for s, q in self.items if s != sku]

    def total_quantity(self):
        return sum(q for _, q in self.items)

    def apply_coupon(self, code):
        self.coupon = code.strip().upper()
