using System.Text.Json;
using Microsoft.Data.SqlClient;

if (args.Length == 2 && args[0] is "gateway" or "checkout")
{
    await Payments.Serve(args[0], args[1]);
    return;
}
if (args.Length == 2 && args[0] == "benchmark")
{
    Environment.SetEnvironmentVariable("LAB_RUN", Guid.NewGuid().ToString());
    await Benchmark.Run(args[1]);
    return;
}
var run = Guid.NewGuid().ToString("N");
Environment.SetEnvironmentVariable("LAB_RUN", run);
var output = Path.Combine(Environment.GetEnvironmentVariable("RESULTS") ?? "runs", run);
Directory.CreateDirectory(output);
var report = new Report();
await Store.Schema(true);
try
{
    Console.WriteLine("Testing payments");
    await Payments.Run(report);
    Console.WriteLine("Testing refunds");
    await Refunds.Run(report);
    Console.WriteLine("Testing competing writers");
    int trial = 0;
    foreach (var mode in new[] { "repeat", "distinct", "mixed" })
    foreach (int count in mode == "mixed" ? new[] { 3,5,9 } : new[] { 2,4,8 })
    foreach (var policy in new[] { "none", "amount", "operation" })
    for (int repeat = 0; repeat < 5; repeat++)
    {
        trial++;
        int unique = mode switch { "repeat" => 1, "distinct" => count, _ => (count+1)/2 };
        string[] ids = Enumerable.Range(0,count).Select(i => $"id{i % unique}").ToArray();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var jobs = ids.Select(async id =>
        {
            await gate.Task;
            await Store.Post("race",trial,id,1000,policy switch {
                "operation" => id, "amount" => "1000", _ => null });
        }).ToArray();
        gate.SetResult();
        await Task.WhenAll(jobs);
        string[] want = ids.Distinct().Order().Select(id => $"{id}:1000").ToArray();
        var posted = await Store.Rows("race",trial);
        await report.Record("race", trial, policy, mode, want, posted.Length != want.Length,
            string.Join('|',ids));
    }
    // Separate controls where both count and total are correct.
    string[][] fixtures = [["B:1000","A:1000"],["A:1000","A:1000"],
        ["A:900","B:1100"],["A:1000","C:1000"]];
    for (int i = 0; i < fixtures.Length; i++)
    {
        foreach (var row in fixtures[i])
        {
            var pair = row.Split(':');
            await Store.Post("control",i,pair[0],int.Parse(pair[1]),null);
        }
        await report.Record("control",i,"fixture","balanced",["A:1000","B:1000"],false,"");
    }
    await report.Save(output);
}
finally { await Store.Schema(false); }

record Trial(string Stage, int Id, string Policy, string Schedule, string[] Expected,
    string[] Posted, bool Wrong, bool Simple, bool Audit, string Trace);

class Report
{
    readonly List<Trial> rows = [];
    public async Task Record(string stage,int id,string policy,string schedule,string[] want,bool simple,string trace)
    {
        var posted = await Store.Rows(stage,id);
        bool audit = await Store.Flag(stage,id,want);
        rows.Add(new(stage,id,policy,schedule,want,posted,!want.SequenceEqual(posted),simple,audit,trace));
    }
    public async Task Save(string output)
    {
        await using var db = await Store.Open();
        File.WriteAllText(Path.Combine(output,"runtime.txt"),$".NET {Environment.Version}\nSQL Server {db.ServerVersion}\n");
        File.WriteAllLines(Path.Combine(output,"trials.jsonl"),rows.Select(x=>JsonSerializer.Serialize(x)));
        var summary = new List<string>{"stage,policy,cases,wrong,simple_detected,audit_detected,false_alerts"};
        foreach (var g in rows.GroupBy(x=>(x.Stage,x.Policy)))
            summary.Add($"{g.Key.Stage},{g.Key.Policy},{g.Count()},{g.Count(x=>x.Wrong)},{g.Count(x=>x.Simple && x.Wrong)},{g.Count(x=>x.Audit && x.Wrong)},{g.Count(x=>x.Audit && !x.Wrong)}");
        File.WriteAllLines(Path.Combine(output,"summary.csv"),summary);
        Console.WriteLine(string.Join(Environment.NewLine,summary));
        if (rows.Count!=451 || rows.Any(x=>x.Audit!=x.Wrong) ||
            rows.Count(x=>x.Stage=="control" && x.Wrong)!=3)
            throw new Exception("Check trial coverage and SQL reconciliation");
        Console.WriteLine($"Results in {output}");
    }
}
