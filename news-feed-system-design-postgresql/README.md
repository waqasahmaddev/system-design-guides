# News feed system design with PostgreSQL

A news feed built in three stages on one PostgreSQL database. Running `dotnet run` rebuilds the tables, loads 50,000 users, about 1,050,000 follows and 500,000 posts, and prints the timings for each stage:

1. Build the feed when the reader asks (fan-out on read), without and with an index.
2. Write each post into every follower's feed (fan-out on write): read time, table size and publish time.
3. Skip the fan-out for one celebrity account and merge its posts when reading (hybrid).

See the article for what each number means. Set `SAMPLE_DB` to use your own PostgreSQL connection string; the sample drops its own `users`, `follows`, `posts` and `feed_items` tables and takes about a minute.
