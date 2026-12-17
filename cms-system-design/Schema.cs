namespace Sample;

public static class Schema
{
    public const int Posts = 50000;

    public const string Create = """
        DROP TABLE IF EXISTS published_versions;
        DROP TABLE IF EXISTS content_list_items;
        DROP TABLE IF EXISTS content;

        CREATE TABLE content (
            id           bigserial PRIMARY KEY,
            slug         text        NOT NULL UNIQUE,
            title        text        NOT NULL,
            excerpt      text        NOT NULL,
            body         text        NOT NULL,
            status       text        NOT NULL,
            published_at timestamptz,
            updated_at   timestamptz NOT NULL DEFAULT now()
        );

        CREATE INDEX content_status_published ON content (status, published_at DESC);

        CREATE TABLE content_list_items (
            id           bigint      PRIMARY KEY,
            slug         text        NOT NULL UNIQUE,
            title        text        NOT NULL,
            excerpt      text        NOT NULL,
            published_at timestamptz NOT NULL
        );

        CREATE INDEX content_list_items_published ON content_list_items (published_at DESC);

        CREATE TABLE published_versions (
            content_id bigint PRIMARY KEY,
            body       text   NOT NULL
        );
        """;

    public const string Seed = """
        INSERT INTO content (slug, title, excerpt, body, status, published_at)
        SELECT 'post-' || g, 'Post number ' || g, 'Excerpt of post ' || g,
               repeat(md5(g::text), 200), 'published', now() - (g || ' minutes')::interval
        FROM generate_series(1, 50000) AS g;

        INSERT INTO content_list_items (id, slug, title, excerpt, published_at)
        SELECT id, slug, title, excerpt, published_at FROM content;

        INSERT INTO published_versions (content_id, body)
        SELECT id, body FROM content;

        ANALYZE content;
        ANALYZE content_list_items;
        ANALYZE published_versions;
        """;
}
