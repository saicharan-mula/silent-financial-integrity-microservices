using System.Diagnostics;
using System.Numerics;
using System.Text.Json;

// This reader is independent of SQL Server and RabbitMQ. Preserve evidence read-only.
var dir = args.Length == 1 ? args[0] : Path.Combine("Study", "evidence");
static void Require(bool ok, string what)
{
    if (!ok) throw new InvalidDataException(what);
}

using var source = new ActivitySource("Book.Replay");
var stopped = 0;
int Compare(string path)
{
    int wrong = 0;
    var rows = File.ReadLines(path).Select(l =>
        JsonSerializer.Deserialize<Observation>(l)!).ToArray();
    Require(rows.Length == 126 && rows.Select(r => (r.Model,r.Schedule)).Distinct().Count() == 126, path);
    foreach (var r in rows)
    {
        using var span = source.StartActivity("reconcile");
        string[] expected = r.Schedule switch {
            "different" => ["M:A:500","M:B:500"],
            "tenant" => ["M:A:500","N:A:500"],
            _ => ["M:A:500"]
        };
        Require(r.Expected.SequenceEqual(expected), "instruction " + r.Id);
        bool mismatch = !expected.SequenceEqual(r.Ledger.Order(StringComparer.Ordinal));
        span?.SetTag("book.mismatch",mismatch);
        Require(mismatch == r.Flags.Contains("ledger"), "ledger " + r.Id);
        Require(r.Ledger.SequenceEqual(r.Events) && r.Final.SequenceEqual(r.Events), "events " + r.Id);
        Require((r.Schedule=="gap" ? r.Received.Length==0 : r.Received.SequenceEqual(r.Events)), "receipt " + r.Id);
        if (mismatch) wrong++;
    }
    Require(wrong==28, "financial verdicts");
    return wrong;
}
foreach (int pass in new[]{1,2})
{
    string file=Path.Combine(dir,"ext"+pass,"results.jsonl");
    int first = Compare(file);
    using var listener = new ActivityListener {
        ShouldListenTo = s => s == source,
        Sample = (ref ActivityCreationOptions<ActivityContext> options)
            => ActivitySamplingResult.AllData,
        ActivityStopped = _ => stopped++
    };
    ActivitySource.AddActivityListener(listener);
    int before = stopped;
    Require(first == Compare(file) && stopped-before == 126, "instrumentation");
    Console.WriteLine($"ext{pass}: {first} mismatches, identical verdict count with 126 spans");
}

static int Swap(int plan) => ((plan & 85)<<1) | ((plan & 170)>>1);
static string Project(int plan,int mask)
{
    // Sort projected four-bit tuples to preserve multiplicity.
    return string.Join(",",Enumerable.Range(0,8)
        .Select(i=>((i<<1) | ((plan>>i)&1)) & mask).Order());
}
int[] range = Enumerable.Range(0,256).ToArray();
int[] masks = Enumerable.Range(1,15).ToArray();
int[][] rules = [[1],[9],[11],masks.Where(m=>BitOperations.PopCount((uint)m)==2).ToArray(),
    masks.Where(m=>BitOperations.PopCount((uint)m)==3).ToArray(),[15]];
var counts = rules.Select(fields => {
    var s = range.Select(p=>string.Join("/",fields.Select(m=>Project(p,m)))).ToArray();
    var missed = (from x in range from y in range where x!=y && s[x]==s[y] select (x,y)).ToArray();
    return (missed.Length, missed.Count(p=>Swap(p.x)==p.y));
}).ToArray();
foreach(int pass in new[]{1,2})
{
    var folder = Path.Combine(dir,"allocation"+pass);
    var records = File.ReadLines(Path.Combine(folder,"enumeration.csv")).Skip(1).ToArray();
    Require(records.Length==6,"audit coverage");
    for(int i=0;i<6;i++){
        var row = records[i].Split(',');
        Require((int.Parse(row[1]),int.Parse(row[3]))==counts[i],"projection " + i);
    }
    var plans = File.ReadLines(Path.Combine(folder,"redelivery.csv")).Skip(1).ToArray();
    Require(plans.Length==256,"allocation coverage");
    foreach(int p in range)
        Require(plans[p]==$"{p},{p},{Swap(p)},{p},1,8,8,8","plan " + p);
    Console.WriteLine($"allocation{pass}: 256 plans checked, {counts[4].Item1} ordered triple collisions");
}
record Observation(int Id,string Model,string Schedule,string[] Expected,string[] Ledger,
    string[] Events,string[] Received,string[] Final,string[] Flags);
