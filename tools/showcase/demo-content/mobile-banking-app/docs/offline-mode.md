# Offline mode

The app caches the last 90 days of transactions and the account list in an encrypted local database. Without a connection it
shows cached data with a "last updated" time; transfers and card actions are disabled and explain why. Biometric sign-in still
works offline because the key never leaves the secure enclave.
