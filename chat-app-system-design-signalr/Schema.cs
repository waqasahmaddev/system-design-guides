namespace Sample;

public static class Schema
{
    public const string Create = """
        DROP TABLE IF EXISTS messages;

        CREATE TABLE messages (
            id              bigserial PRIMARY KEY,
            conversation_id int         NOT NULL,
            sender_id       int         NOT NULL,
            body            text        NOT NULL,
            created_at      timestamptz NOT NULL DEFAULT now()
        );

        CREATE INDEX messages_conversation_id ON messages (conversation_id, id);
        """;

    public const string SeedConversation = """
        INSERT INTO messages (conversation_id, sender_id, body)
        SELECT $1, 1 + (g % 50), 'message ' || g FROM generate_series(1, $2) AS g
        """;
}
