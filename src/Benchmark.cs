using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

static class Benchmark
{
    public static async Task Run(string folder)
    {
        var rows = File.ReadLines(Path.Combine(folder, "trials.jsonl"))
            .Select(s => JsonSerializer.Deserialize<Trial>(s)!).ToArray();
        if (rows.Length != 451) throw new InvalidDataException();
        var wanted = rows.Select((r,i)=>(r,i)).Where(x=>x.r.Wrong).Select(x=>x.i).ToHashSet();
        await using var db = await Store.Open();
        var input = rows.SelectMany((r,i) => r.Expected.Select(k => new {i,k,d=1})
            .Concat(r.Posted.Select(k => new {i,k,d=-1}))).ToArray();
        using var create = new SqlCommand("CREATE TABLE #Effects(i int,k varchar(64),d int)",db);
        await create.ExecuteNonQueryAsync();
        using var load = new SqlCommand("""
            INSERT INTO #Effects SELECT i,k,d FROM OPENJSON(@input)
            WITH (i int, k varchar(64), d int)
            """,db);
        load.Parameters.AddWithValue("@input",JsonSerializer.Serialize(input));
        await load.ExecuteNonQueryAsync();
        using var query = new SqlCommand("""
            SELECT DISTINCT i FROM #Effects GROUP BY i,k HAVING SUM(d)<>0
            """,db);
        var times = new List<double>();
        for (int i=0; i<105; i++)
        {
            long start = Stopwatch.GetTimestamp();
            var flags = new HashSet<int>();
            using (var reader = query.ExecuteReader())
                while(reader.Read()) flags.Add(reader.GetInt32(0));
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (!flags.SetEquals(wanted)) throw new Exception("Batch audit mismatch");
            if (i>=5) times.Add(ms);
        }
        var path = Path.Combine(folder, "timing.csv");
        using var output = new StreamWriter(File.Open(path, FileMode.CreateNew));
        output.WriteLine("iteration,ms");
        for(int i=0;i<times.Count;i++) output.WriteLine($"{i+1},{times[i].ToString(CultureInfo.InvariantCulture)}");
        times.Sort();
        Console.WriteLine($"{folder} median {(times[49]+times[50])/2:F4} ms, p95 {times[94]:F4} ms");
    }
}
