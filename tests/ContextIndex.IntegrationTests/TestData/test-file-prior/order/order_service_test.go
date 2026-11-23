package order

import "testing"

func newOrderService() *OrderService { return &OrderService{repo: newFakeRepo(), carrier: fakeCarrier{}} }

func TestOrderServiceShip(t *testing.T) {
	if err := newOrderService().Ship(1); err != nil {
		t.Fatal(err)
	}
}

func TestOrderServiceShipUnpaid(t *testing.T) {
	if newOrderService().Ship(2) == nil {
		t.Fatal("OrderService shipped an unpaid order")
	}
}

func TestOrderServiceShipUnknown(t *testing.T) {
	if newOrderService().Ship(42) == nil {
		t.Fatal("OrderService shipped an unknown order")
	}
}
