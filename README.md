# System design guides

Small, working samples for a series of guides on system design for small teams: build each system with one app and one database, then see what breaks first as it grows. Each folder is one complete sample that matches one article, so you can run the code you read.

Tested on .NET 10 and PostgreSQL 17.

## Samples

| Folder | What it shows | Article |
|---|---|---|
| [`system-design-small-teams`](system-design-small-teams) | A link shortener grown in stages: index, hot row, event table, roll-up | https://saganote.com/system-design-for-small-teams |
| [`news-feed-system-design-postgresql`](news-feed-system-design-postgresql) | A news feed in three stages: fan-out on read, fan-out on write, a hybrid for celebrities | https://saganote.com/news-feed-system-design-postgresql |
| [`notification-system-design-without-kafka`](notification-system-design-without-kafka) | A notification queue on one PostgreSQL table: SKIP LOCKED workers, retries, crash recovery, LISTEN and NOTIFY | https://saganote.com/notification-system-design-without-kafka |
| [`chat-app-system-design-signalr`](chat-app-system-design-signalr) | A chat in stages: SignalR hub, message order, offline catch-up, two servers with a PostgreSQL backplane, paging | https://saganote.com/chat-app-system-design-signalr |
| [`image-upload-system-design-cloudflare-r2`](image-upload-system-design-cloudflare-r2) | The upload side of an image pipeline: content checks, thumbnails, hash-based object keys | https://saganote.com/image-upload-system-design-cloudflare-r2 |
| [`event-store-background-jobs-postgresql`](event-store-background-jobs-postgresql) | An event table with checkpoints per subscriber: missed events, crash safety, replay | https://saganote.com/event-store-background-jobs-postgresql |
| [`cms-system-design`](cms-system-design) | The read side of a publishing platform: draft and published copies, rebuilds after bursts, streaming a sitemap | https://saganote.com/cms-system-design |

## Run a sample

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). Most samples also need a PostgreSQL server; the image upload sample does not. The quickest way is Docker:

```powershell
docker run -d --name sd-guides-pg -e POSTGRES_PASSWORD=sample -e POSTGRES_DB=sample -p 5544:5432 postgres:17
cd system-design-small-teams
dotnet run
```

The sample reads its connection string from the `SAMPLE_DB` environment variable. Without it, it uses the Docker command above. It drops and recreates its own tables, so use a throwaway database.

## Notes

- Every sample is small on purpose. Names are neutral and there are no secrets.
- Timings come from one laptop and one run. Your numbers will differ; the size of the gap between the stages is the point.
- The samples are teaching code, not a production template.

## Licence

MIT. See [LICENSE](LICENSE).
