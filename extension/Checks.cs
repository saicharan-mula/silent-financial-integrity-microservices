using System.Text.Json;
static class MonitorChecks{
    // Reconcile by counts, not merely by membership. Keep technical and monetary alerts separate.
    static bool Same(string[] a,string[] b){
        var counts=new Dictionary<string,int>();
        foreach(var e in a)counts[e]=counts.GetValueOrDefault(e)+1;
        foreach(var e in b)counts[e]=counts.GetValueOrDefault(e)-1;
        return counts.Values.All(i=>i==0);
    }
    public static string[] Check(string[] orders,string[] ledger,string[] events,string[] receipts,List<string> trace){
        var flags=new List<string>();
        var keys=new HashSet<string>();
        foreach(var e in ledger)
            if(!keys.Add(e[..e.LastIndexOf(':')])){flags.Add("duplicate");break;}
        if(!Same(orders,ledger))flags.Add("ledger");
        if(ledger.Sum(x=>int.Parse(x.Split(':')[2]))>orders.Sum(x=>int.Parse(x.Split(':')[2])))flags.Add("excess");
        if(!Same(ledger,events)||!Same(events,receipts))flags.Add("event");
        if(trace.Any(t=>t.EndsWith("exit47")||t.Contains("redelivery=True")))flags.Add("interruption");
        return flags.ToArray();
    }
}
static class Checks{
    public static string[] Schedules=["single","same","reissue","different","tenant","changed","parallel","crash","gap"];
    public static string[] Expected(string schedule)=>schedule switch{
        "different"=>["M:A:500","M:B:500"], "tenant"=>["M:A:500","N:A:500"], _=>["M:A:500"]
    };
    public static void Verify(string dir){
        var data=File.ReadLines(Path.Combine(dir,"results.jsonl")).Select(l=>JsonSerializer.Deserialize<Trial>(l)!).ToList();
        if(data.Count!=Schedules.Length*Policies.Names.Length)throw new Exception("Incomplete run");
        int id=0;
        foreach(var model in Policies.Names){
            var errors=new List<string>();
            foreach(var schedule in Schedules){
                var t=data[id++];
                bool interrupted=schedule=="crash", gap=schedule=="gap";
                string[] expected=Expected(schedule);
                bool wrong=!expected.SequenceEqual(t.Ledger.Order(StringComparer.Ordinal));
                if(wrong)errors.Add(schedule);
                var check=new List<string>();
                if(t.Ledger.GroupBy(x=>x.Split(':')[0]+":"+x.Split(':')[1]).Any(g=>g.Count()>1))check.Add("duplicate");
                if(wrong)check.Add("ledger");
                if(t.Ledger.Sum(e=>int.Parse(e.Split(':').Last()))>500*expected.Length)check.Add("excess");
                if(gap)check.Add("event");
                if(interrupted)check.Add("interruption");
                if(t.Id!=id||t.Model!=model||t.Schedule!=schedule||!expected.SequenceEqual(t.Expected)
                 ||!t.Events.SequenceEqual(t.Ledger)||!t.Final.SequenceEqual(t.Events)
                 ||!(gap?t.Received.Length==0:t.Received.SequenceEqual(t.Events))
                 ||!t.Flags.SequenceEqual(check)||t.Alert!=(check.Count==0?null:$"{id} {string.Join(",",check)}")
                 ||t.Trace.Any(l=>l.Split(' ')[1]!=id.ToString())
                 ||t.Trace.Count(x=>x.Contains("redelivery=True"))!=(interrupted?1:0)
                 ||t.Trace.Any(x=>x.EndsWith("exit47"))!=interrupted
                 ||t.Trace.Any(x=>x.EndsWith("republished"))!=gap
                 ||t.Trace.Any(x=>x.EndsWith("manual-review"))!=wrong
                 ||(model.StartsWith("control")&&wrong))throw new Exception($"Invalid record {id}");
            }
            Console.WriteLine($"{model}: {string.Join(",",errors)}");
        }
        Console.WriteLine($"Rows={id}, ledger={data.Count(t=>t.Flags.Contains("ledger"))}, alerts={data.Count(t=>t.Alert!=null)}");
    }
}
