using System.Text.Json;

if (args.Length < 1) throw new ArgumentException("Supply one or more run directories.");
List<Trial[]> runs = [];
foreach (var folder in args)
{
    var rows = File.ReadLines(Path.Combine(folder, "trials.jsonl"))
        .Select(s => JsonSerializer.Deserialize<Trial>(s)!).ToArray();
    Check(rows.Length == 451 && rows.DistinctBy(r => (r.Stage,r.Id)).Count() == 451);
    foreach (var r in rows)
    {
        bool wrong = !r.Expected.Order().SequenceEqual(r.Posted.Order());
        Check(r.Wrong == wrong && r.Audit == wrong);
        if (r.Stage == "refund" && r.Schedule is "before" or "after")
            Check(r.Trace.Contains("/redelivered"));
        if (r.Stage == "capture") Check(r.Trace.Contains("final=200"));
    }
    foreach (var (stage, policy, cases, errors) in new[] {
        ("capture","none",40,24), ("capture","checkout",40,16), ("capture","both",40,0),
        ("refund","none",48,24), ("refund","message",48,16), ("refund","amount",48,16),
        ("refund","approval",48,0), ("race","none",45,30), ("race","amount",45,30),
        ("race","operation",45,0), ("control","fixture",4,3) })
    {
        var part = rows.Where(r => r.Stage == stage && r.Policy == policy).ToList();
        Check(part.Count == cases && part.Count(r => r.Wrong) == errors);
    }
    Check(rows.Count(r => r.Stage=="capture" && r.Wrong && !r.Simple)==32);
    Check(rows.Count(r => r.Stage=="refund" && r.Wrong && r.Simple)==6);
    Check(rows.All(r => !r.Simple || r.Wrong));
    Check(rows.Count(r => r.Stage=="race" && r.Simple)==60);
    Console.WriteLine($"{folder}: 447 cases, 156 incorrect, 291 correct. Four additional controls passed.");
    runs.Add(rows);
}
foreach (var run in runs.Skip(1))
{
    var pairs = runs[0].Zip(run).ToList();
    Check(pairs.All(p => (p.First.Stage,p.First.Id,p.First.Wrong,p.First.Trace) ==
                         (p.Second.Stage,p.Second.Id,p.Second.Wrong,p.Second.Trace)));
    Console.WriteLine($"Batches with different retained IDs: {pairs.Count(p=>p.First.Stage=="race" && !p.First.Posted.SequenceEqual(p.Second.Posted))}");
}
Charts.Render(runs.Last(), "figures");
static void Check(bool pass)
{
    if (!pass) throw new InvalidDataException("Evidence differs from the study's reference outcomes.");
}
record Trial(string Stage, int Id, string Policy, string Schedule, string[] Expected,
    string[] Posted, bool Wrong, bool Simple, bool Audit, string Trace);
