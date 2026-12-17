# Chat app system design with SignalR and PostgreSQL

A chat built in stages with ASP.NET Core SignalR and one PostgreSQL table. Running `dotnet run` starts SignalR servers inside the program, connects real SignalR clients to them and prints five tests:

1. One server, 200 clients in 20 chats of 10, each sending 10 messages: how many arrive and how long they take.
2. One chat, 20 senders sending as fast as they can: how many messages arrive after a newer one.
3. A user who comes back after 10,000 missed messages: catching up by last seen id.
4. Two servers with 50 clients each: deliveries without a backplane, and with a PostgreSQL `LISTEN` and `NOTIFY` backplane.
5. History of a chat with 2,000,000 messages: paging by `OFFSET` against paging by id.

See the article for what each number means. Set `SAMPLE_DB` to use your own PostgreSQL connection string; the sample drops its own `messages` table and takes about a minute. The servers use local ports 5101 to 5106.
