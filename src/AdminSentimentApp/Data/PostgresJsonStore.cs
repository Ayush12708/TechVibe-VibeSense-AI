using Npgsql;

namespace AdminSentimentApp.Data;

public sealed class PostgresJsonStore
{
    private readonly string? _connString;
    private readonly string _appKey;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(_connString);

    public PostgresJsonStore(string? databaseUrl, string appKey)
    {
        _appKey = appKey;
        _connString = BuildConnectionString(databaseUrl);
    }

    public string? LoadJson()
    {
        if (!IsEnabled) return null;
        try
        {
            using var conn = new NpgsqlConnection(_connString);
            conn.Open();

            using (var createCmd = new NpgsqlCommand(
                "CREATE TABLE IF NOT EXISTS app_state (app_key TEXT PRIMARY KEY, json_data TEXT NOT NULL, updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW());",
                conn))
            {
                createCmd.ExecuteNonQuery();
            }

            using var selectCmd = new NpgsqlCommand("SELECT json_data FROM app_state WHERE app_key = @k;", conn);
            selectCmd.Parameters.AddWithValue("k", _appKey);
            return selectCmd.ExecuteScalar() as string;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PostgresJsonStore:{_appKey}] Load skipped, using local JSON fallback: {ex.Message}");
            return null;
        }
    }

    public void SaveJson(string json)
    {
        if (!IsEnabled) return;
        try
        {
            using var conn = new NpgsqlConnection(_connString);
            conn.Open();

            using var cmd = new NpgsqlCommand(
                """
                CREATE TABLE IF NOT EXISTS app_state (app_key TEXT PRIMARY KEY, json_data TEXT NOT NULL, updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW());
                INSERT INTO app_state (app_key, json_data, updated_at)
                VALUES (@k, @j, NOW())
                ON CONFLICT (app_key) DO UPDATE
                SET json_data = EXCLUDED.json_data, updated_at = NOW();
                """,
                conn);
            cmd.Parameters.AddWithValue("k", _appKey);
            cmd.Parameters.AddWithValue("j", json);
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PostgresJsonStore:{_appKey}] Save warning: {ex.Message}");
        }
    }

    private static string? BuildConnectionString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return null;
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = userInfo.Length > 0 ? Uri.UnescapeDataString(userInfo[0]) : string.Empty,
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty,
            SslMode = SslMode.Prefer,
            Timeout = 10,
            CommandTimeout = 15
        };
        return builder.ConnectionString;
    }
}
