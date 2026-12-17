namespace Sample;

public static class Schema
{
    public const string Create = """
        DROP TABLE IF EXISTS effects;
        DROP TABLE IF EXISTS subscriptions;
        DROP TABLE IF EXISTS events;

        CREATE TABLE events (
            id         bigserial PRIMARY KEY,
            tx_id      xid8        NOT NULL DEFAULT pg_current_xact_id(),
            type       text        NOT NULL,
            payload    jsonb       NOT NULL,
            created_at timestamptz NOT NULL DEFAULT now()
        );

        CREATE INDEX events_tx_id ON events (tx_id, id);

        CREATE TABLE subscriptions (
            name        text   PRIMARY KEY,
            position_tx bigint NOT NULL DEFAULT 0,
            position_id bigint NOT NULL DEFAULT 0
        );

        CREATE TABLE effects (
            subscriber text   NOT NULL,
            event_id   bigint NOT NULL
        );
        """;

    public const string Reset = "TRUNCATE events, subscriptions, effects RESTART IDENTITY";

    public const string NaiveRead = """
        SELECT id, 0::bigint FROM events
        WHERE id > $1
        ORDER BY id
        LIMIT $2
        """;

    public const string SafeRead = """
        SELECT e.id, e.tx_id::text::bigint AS tx
        FROM events e
        WHERE (e.tx_id, e.id) > ($1::bigint::text::xid8, $2::bigint)
          AND e.tx_id < pg_snapshot_xmin(pg_current_snapshot())
        ORDER BY e.tx_id, e.id
        LIMIT $3
        """;
}
