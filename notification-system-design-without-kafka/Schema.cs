namespace Sample;

public static class Schema
{
    public const string Create = """
        DROP TABLE IF EXISTS sends;
        DROP TABLE IF EXISTS notifications;

        CREATE TABLE notifications (
            id              bigserial PRIMARY KEY,
            user_id         int         NOT NULL,
            kind            text        NOT NULL,
            event_key       text        NOT NULL,
            status          text        NOT NULL DEFAULT 'pending',
            attempts        int         NOT NULL DEFAULT 0,
            next_attempt_at timestamptz NOT NULL DEFAULT now(),
            locked_until    timestamptz,
            sent_at         timestamptz,
            created_at      timestamptz NOT NULL DEFAULT now(),
            UNIQUE (user_id, event_key)
        );

        CREATE INDEX notifications_due ON notifications (status, next_attempt_at);

        CREATE TABLE sends (
            notification_id bigint      NOT NULL,
            worker          int         NOT NULL,
            sent_at         timestamptz NOT NULL DEFAULT now()
        );
        """;

    public const string Reset = "TRUNCATE notifications, sends RESTART IDENTITY";

    public const string Seed = """
        INSERT INTO notifications (user_id, kind, event_key)
        SELECT g, 'welcome', 'signup-' || g FROM generate_series(1, $1) AS g
        """;
}
