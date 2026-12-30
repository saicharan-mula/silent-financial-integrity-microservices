using Microsoft.Data.SqlClient;

static class Store
{
    internal static string Setting(string key) => Environment.GetEnvironmentVariable(key)
        ?? throw new InvalidOperationException($"Set {key} first.");
    static readonly string Connection = Setting("LAB_SQL");
    // A random, disposable table per experiment. No user-supplied identifiers.
    static readonly string Table = "dbo.Trial_" + Guid.Parse(Setting("LAB_RUN")).ToString("N");

    public static async Task<SqlConnection> Open()
    {
        var db = new SqlConnection(Connection);
        await db.OpenAsync();
        return db;
    }

    public static async Task Schema(bool create)
    {
        await using var db = await Open();
        var sql = create ? $"""
          CREATE TABLE {Table} (
            stage varchar(12), trial int, op varchar(32), amount int, token varchar(40) NULL
          );
          CREATE UNIQUE INDEX UX_Operation ON {Table}(stage,trial,token)
          WHERE token IS NOT NULL;
          """ : $"DROP TABLE {Table}";
        await new SqlCommand(sql, db).ExecuteNonQueryAsync();
    }

    public static async Task Post(string stage, int trial, string op, int amount,
        string? key, bool rollback = false)
    {
        await using var db = await Open();
        using var tx = db.BeginTransaction();
        using var cmd = new SqlCommand($"INSERT INTO {Table} VALUES (@s,@t,@o,@a,@k)", db, tx);
        cmd.Parameters.AddWithValue("@s", stage);
        cmd.Parameters.AddWithValue("@t", trial);
        cmd.Parameters.AddWithValue("@o", op);
        cmd.Parameters.AddWithValue("@a", amount);
        cmd.Parameters.AddWithValue("@k", (object?)key ?? DBNull.Value);
        try
        {
            await cmd.ExecuteNonQueryAsync();
            if (rollback) tx.Rollback();
            else tx.Commit();
        }
        catch (SqlException e) when (e.Number is 2601 or 2627)
        {
            if (tx.Connection != null) tx.Rollback();
        }
    }

    public static async Task<string[]> Rows(string stage, int trial)
    {
        await using var db = await Open();
        using var cmd = new SqlCommand($"SELECT op,amount FROM {Table} WHERE stage=@s AND trial=@t ORDER BY op,amount", db);
        cmd.Parameters.AddWithValue("@s", stage);
        cmd.Parameters.AddWithValue("@t", trial);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync()) rows.Add($"{reader.GetString(0)}:{reader.GetInt32(1)}");
        return rows.ToArray();
    }

    // Independent implementation of the multiset comparison, using SQL Server.
    public static async Task<bool> Flag(string stage, int trial, string[] expected)
    {
        await using var db = await Open();
        using var cmd = new SqlCommand($"""
          WITH effects AS (
            SELECT value AS entry, 1 AS delta FROM OPENJSON(@expected)
            UNION ALL
            SELECT CONCAT(op,':',amount), -1 FROM {Table} WHERE stage=@s AND trial=@t
          )
          SELECT COUNT(*) FROM
            (SELECT entry FROM effects GROUP BY entry HAVING SUM(delta) <> 0) AS discrepancies
          """, db);
        cmd.Parameters.AddWithValue("@s", stage);
        cmd.Parameters.AddWithValue("@t", trial);
        cmd.Parameters.AddWithValue("@expected", System.Text.Json.JsonSerializer.Serialize(expected));
        return (int)(await cmd.ExecuteScalarAsync())! > 0;
    }
}
