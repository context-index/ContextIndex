package order

import (
	"errors"
	"time"
)

// OrderService ships paid orders and records the carrier, the tracking number and the time of the hand-over. Orders that
// are not paid yet are refused; the repository keeps the history of every state change for the customer service.
type OrderService struct {
	repo    Repository
	clock   func() time.Time
	carrier Carrier
}

var errNotPaid = errors.New("only paid orders are shipped")

func (s *OrderService) Ship(id int) error {
	o, err := s.repo.Get(id)
	if err != nil {
		return err
	}
	if !o.Paid {
		return errNotPaid
	}
	tracking, err := s.carrier.HandOver(o)
	if err != nil {
		return err
	}
	return s.repo.MarkShipped(id, tracking, s.clock())
}
