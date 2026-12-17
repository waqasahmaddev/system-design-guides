# Background jobs and an event store in .NET and PostgreSQL

An append-only event table with one checkpoint per subscriber. Running `dotnet run` rebuilds the tables and prints three tests:

1. Eight writers append 2,000 events each in their own transactions while a subscriber reads. Reading by id alone misses events that commit late; reading by transaction id, then id, only rows older than the oldest open transaction, misses none. Needs PostgreSQL 13 or newer.
2. 10,000 events handled in batches of 100 with a crash after the handler in 10% of batches. The effect and the checkpoint saved separately handle some events twice; saved in one transaction, none.
3. A new subscriber replays 1,000,000 events from the start: table size and events per second for three batch sizes.

See the article for what each number means. Set `SAMPLE_DB` to use your own PostgreSQL connection string; the sample drops its own `events`, `subscriptions` and `effects` tables and takes about two minutes.
