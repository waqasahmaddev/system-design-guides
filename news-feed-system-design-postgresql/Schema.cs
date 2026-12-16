namespace Sample;

public static class Schema
{
    public const int Users = 50_000;
    public const int FollowsPerUser = 20;
    public const int Posts = 500_000;
    public const int CelebrityId = 1;

    public const string Create = """
        DROP TABLE IF EXISTS feed_items;
        DROP TABLE IF EXISTS posts;
        DROP TABLE IF EXISTS follows;
        DROP TABLE IF EXISTS users;

        CREATE TABLE users (
            id           int PRIMARY KEY,
            is_celebrity boolean NOT NULL DEFAULT false
        );

        CREATE TABLE follows (
            follower_id int NOT NULL,
            followee_id int NOT NULL,
            PRIMARY KEY (follower_id, followee_id)
        );

        CREATE TABLE posts (
            id         bigserial PRIMARY KEY,
            author_id  int         NOT NULL,
            body       text        NOT NULL,
            created_at timestamptz NOT NULL DEFAULT now()
        );

        CREATE TABLE feed_items (
            user_id    int         NOT NULL,
            created_at timestamptz NOT NULL,
            post_id    bigint      NOT NULL
        );
        """;

    public const string Seed = """
        INSERT INTO users (id, is_celebrity)
        SELECT g, g = 1 FROM generate_series(1, 50000) AS g;

        INSERT INTO follows (follower_id, followee_id)
        SELECT u, 1 + floor(random() * 50000)::int
        FROM generate_series(1, 50000) AS u, generate_series(1, 20) AS k
        ON CONFLICT DO NOTHING;

        INSERT INTO follows (follower_id, followee_id)
        SELECT g, 1 FROM generate_series(2, 50000) AS g
        ON CONFLICT DO NOTHING;

        DELETE FROM follows WHERE follower_id = followee_id;

        INSERT INTO posts (author_id, body, created_at)
        SELECT 1 + floor(random() * 50000)::int, 'post ' || g, now() - random() * interval '90 days'
        FROM generate_series(1, 500000) AS g;

        ANALYZE users;
        ANALYZE follows;
        ANALYZE posts;
        """;

    public const string PostsByAuthorIndex = "CREATE INDEX posts_author_created ON posts (author_id, created_at DESC); ANALYZE posts;";

    public const string FollowersIndex = "CREATE INDEX follows_followee ON follows (followee_id, follower_id); ANALYZE follows;";

    public const string Materialize = """
        INSERT INTO feed_items (user_id, created_at, post_id)
        SELECT f.follower_id, p.created_at, p.id
        FROM posts p
        JOIN follows f ON f.followee_id = p.author_id
        WHERE p.author_id <> 1;

        CREATE INDEX feed_items_user_created ON feed_items (user_id, created_at DESC);
        ANALYZE feed_items;
        """;
}
