# Replenishment

A SKU is replenished when `OnHand - Reserved` drops below its reorder point. The reorder quantity covers the supplier's lead time
plus seven days of average demand. Replenishment orders start as `Draft`; buyers confirm them in the back office, the service
sends them to the supplier and marks them `Received` when the goods-in scan is complete.
