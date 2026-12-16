# Notification system design without Kafka

A notification queue built on one PostgreSQL table. Running `dotnet run` rebuilds the tables and prints six tests:

1. Four workers that read pending rows and then mark them sent, against four workers that claim rows with `FOR UPDATE SKIP LOCKED`.
2. The speed of four workers sending 20,000 notifications.
3. A producer that retries the same event three times (a unique key keeps one row).
4. A worker that sends 100 notifications and crashes before marking them (the lease runs out and another worker sends them again).
5. Sends that fail 30% of the time, with up to five attempts and a short back-off.
6. The time from insert to pickup with polling every 500 ms, against `LISTEN` and `NOTIFY`.

See the article for what each number means. Set `SAMPLE_DB` to use your own PostgreSQL connection string; the sample drops its own `notifications` and `sends` tables and takes about a minute.
