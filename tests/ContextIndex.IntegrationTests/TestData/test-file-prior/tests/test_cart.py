from shop.cart import ShoppingCart


def test_shopping_cart_starts_empty():
    assert ShoppingCart().total_quantity() == 0


def test_shopping_cart_adds_items():
    cart = ShoppingCart()
    cart.add("sku-1", 2)
    assert cart.total_quantity() == 2


def test_shopping_cart_removes_items():
    cart = ShoppingCart()
    cart.add("sku-1")
    cart.remove("sku-1")
    assert cart.total_quantity() == 0  # ShoppingCart ShoppingCart
