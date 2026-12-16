namespace Sample;

public static class Stage1Schema
{
    public const string Create = """
        DROP TABLE IF EXISTS click_events;
        DROP TABLE IF EXISTS links;

        CREATE TABLE links (
            id         bigserial PRIMARY KEY,
            code       text        NOT NULL,
            url        text        NOT NULL,
            clicks     bigint      NOT NULL DEFAULT 0,
            created_at timestamptz NOT NULL DEFAULT now()
        );

        CREATE TABLE click_events (
            id         bigserial PRIMARY KEY,
            link_id    bigint      NOT NULL,
            clicked_at timestamptz NOT NULL DEFAULT now()
        );
        """;

    public const string Seed = """
        INSERT INTO links (code, url)
        SELECT lpad(to_hex(g), 8, '0'), 'https://example.com/page/' || g
        FROM generate_series(1, 1000000) AS g;
        ANALYZE links;
        """;
}
