# Stock ledger design

The stock ledger reserves articles with a two-phase reservation protocol: the first phase checks the available
quantity, the second phase moves the quantity from available to reserved. A failed second phase releases the
reservation again, so no article is ever reserved twice.

## Concurrency

Concurrent reservations go through the concurrent ledger, which serializes the two phases with a lock.
