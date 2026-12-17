# CMS system design: how a publishing platform is built

A neutral sample of the read side of a publishing platform. It is not code from any real site. Running `dotnet run` loads 50,000 published posts of about 6 KB and prints three tests:

1. Public pages read from the content table or from a read model that holds only what is live. Speed, and what happens to 100 live posts that get an unpublished edit.
2. 200 publish events one every 10 ms: rebuilding the home page on every event against rebuilding once after a quiet gap. The rebuild step is a stand-in (one query plus a 40 ms delay), so read the number of rebuilds, not the milliseconds.
3. A sitemap of 50,000 posts loaded into a list first or streamed row by row.

See the article for what each number means. Set `SAMPLE_DB` to use your own PostgreSQL connection string; the sample drops its own `content`, `content_list_items` and `published_versions` tables and takes about a minute.
