# System design for small teams

A link shortener built in the order a small team would grow it. Running `dotnet run` rebuilds the tables, loads 1,000,000 links and prints four stages:

1. Look up a link by code with no index.
2. The same lookup with a unique index.
3. 32 workers count clicks on one popular link: update the counter row in place, or append an event row.
4. A background step adds the appended events to the counter.

See the article for what each stage means. Set `SAMPLE_DB` to use your own PostgreSQL connection string; the sample drops its own `links` and `click_events` tables.
