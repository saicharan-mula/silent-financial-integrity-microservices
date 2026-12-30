using Microsoft.Data.SqlClient;
using RabbitMQ.Client;
using System.Numerics;
using System.Text;
using System.Globalization;

// Each batch has 2 approvals x 2 invoices x 2 recipients.
// Bit 4*a+2*i+r selects 500 (0) or 1000 (1) synthetic units for one allocation leg.
int Swap(int mask) => ((mask & 85) << 1) | ((mask & 170) >> 1);
int[] Fields(int mask, int leg) => [leg >> 2, (leg >> 1) & 1, leg & 1, (mask >> leg) & 1];
string Histogram(int mask, int fields)
{
    var counts = new int[16];
    for (int leg = 0; leg < 8; leg++)
    {
        var f = Fields(mask,leg);
        counts[(f[0]*8+f[1]*4+f[2]*2+f[3]) & fields]++;
    }
    return string.Concat(counts);
}
string[] tests = ["amount","approval_amount","approval_recipient_amount","all_pairs","all_triples","full"];
var signatures = Enumerable.Range(0,256).Select(mask =>
{
    string All(int k) => string.Join(";", Enumerable.Range(1,15)
        .Where(x=>BitOperations.PopCount((uint)x)==k).Select(x=>Histogram(mask,x)));
    return new[]{Histogram(mask,1),Histogram(mask,9),Histogram(mask,11),All(2),All(3),Histogram(mask,15)};
}).ToArray();
var table = new List<string>{"test,ordered_misses,min_changed_legs,swap_misses,witness_approved,witness_posted"};
for(int j=0;j<tests.Length;j++)
{
    var misses = (from a in Enumerable.Range(0,256)
                  from b in Enumerable.Range(0,256)
                  where a!=b && signatures[a][j]==signatures[b][j]
                  orderby BitOperations.PopCount((uint)(a^b)),a,b
                  select (a,b)).ToList();
    var sample = misses.FirstOrDefault();
    int swaps = misses.Count(p=>Swap(p.a)==p.b);
    table.Add($"{tests[j]},{misses.Count}," + (misses.Count==0 ? ",0,," :
        $"{BitOperations.PopCount((uint)(sample.a^sample.b))},{swaps},{sample.a},{sample.b}"));
}
Console.WriteLine(string.Join(Environment.NewLine,table));
if (args.Length!=2 || args[0] is not ("run" or "check"))
    throw new ArgumentException("Use run NEW_FOLDER or check ARCHIVED_FOLDER");
var dir = args[1];
string log = Path.Combine(dir,"redelivery.csv"), summary=Path.Combine(dir,"enumeration.csv");
if (args[0]=="run")
{
    if(Directory.Exists(dir)) throw new IOException("Choose a fresh output directory");
    Directory.CreateDirectory(dir);
    File.WriteAllLines(summary,table);
    await Run();
}
if(!File.ReadAllLines(summary).SequenceEqual(table)) throw new Exception("Enumeration changed");
var lines=File.ReadAllLines(log).Skip(1).ToArray();
if(lines.Length!=256) throw new Exception("Incomplete replay log");
for(int a=0;a<256;a++)
{
    int[] row = lines[a].Split(',').Select(int.Parse).ToArray();
    if(!row.SequenceEqual(new[]{a,a,Swap(a),a,1,8,8,8})) throw new Exception($"Failed case {a}");
}
Console.WriteLine("Verified all 256 redeliveries and three policy outcomes per case.");

async Task Run()
{
    using var conn = new ConnectionFactory{Uri=new Uri(Environment.GetEnvironmentVariable("LAB_AMQP")!)}.CreateConnection();
    using var pub=conn.CreateModel();
    string queue=pub.QueueDeclare("",false,true,false).QueueName;
    pub.ConfirmSelect();
    await using var db=new SqlConnection(Environment.GetEnvironmentVariable("LAB_SQL"));
    await db.OpenAsync();
    async Task Exec(string sql)
    {
        using var cmd = new SqlCommand(sql,db);
        await cmd.ExecuteNonQueryAsync();
    }
    await Exec("""
        CREATE TABLE #plan(v int,leg int,amt int,PRIMARY KEY(v,leg));
        CREATE TABLE #book(policy int,leg int,amt int,PRIMARY KEY(policy,leg));
        CREATE TABLE #head(v int);
        INSERT #head VALUES(1);
        """);
    using var file = new StreamWriter(log);
    file.WriteLine("approved,unchanged,latest,pinned,redelivered,n_unchanged,n_latest,n_pinned");
    for(int a=0;a<256;a++)
    {
        string values=string.Join(",",Enumerable.Range(0,8).Select(i=>$"(1,{i},{500+500*((a>>i)&1)})"));
        await Exec($"DELETE #book; DELETE #plan; UPDATE #head SET v=1; INSERT #plan VALUES {values};");
        var props=pub.CreateBasicProperties();
        props.MessageId=$"payment-{a}";
        pub.BasicPublish("",queue,true,props,Encoding.ASCII.GetBytes("1"));
        pub.WaitForConfirmsOrDie(TimeSpan.FromSeconds(10));
        async Task<BasicGetResult> Fetch(IModel c,bool replay)
        {
            for(int i=0;i<200;i++)
            {
                var item=c.BasicGet(queue,false);
                if(item==null){await Task.Delay(10);continue;}
                if(item.BasicProperties.MessageId!=props.MessageId || item.Redelivered!=replay)
                    throw new InvalidOperationException("Unexpected broker state");
                return item;
            }
            throw new TimeoutException();
        }
        using(var first=conn.CreateModel())
        {
            await Fetch(first,false);
            await Exec("""
                BEGIN TRAN;
                INSERT #book SELECT 0,leg,amt FROM #plan WHERE v=1;
                ROLLBACK;
                IF EXISTS(SELECT 1 FROM #book) THROW 51000,'Rollback failed',1;
                """);
            first.Close(); // No ACK
        }
        using var second=conn.CreateModel();
        var retry=await Fetch(second,true);
        int pin=int.Parse(Encoding.ASCII.GetString(retry.Body.Span),CultureInfo.InvariantCulture);
        if(pin!=1) throw new Exception("Changed version");
        // Matched branches share the same redelivered envelope. The new plan
        // is for future instructions, never authorised for this batch.
        await Exec($"""
            BEGIN TRAN;
            INSERT #book SELECT 0,leg,amt FROM #plan WHERE v=(SELECT v FROM #head);
            INSERT #plan SELECT 2,leg ^ 1,amt FROM #plan WHERE v=1;
            UPDATE #head SET v=2;
            INSERT #book SELECT 1,leg,amt FROM #plan WHERE v=(SELECT v FROM #head);
            INSERT #book SELECT 2,leg,amt FROM #plan WHERE v={pin};
            COMMIT;
            """);
        second.BasicAck(retry.DeliveryTag,false);
        using var read = new SqlCommand("SELECT policy,leg,amt FROM #book",db);
        using var reader=await read.ExecuteReaderAsync();
        int[] posted=new int[3],counts=new int[3];
        while(await reader.ReadAsync())
        {
            int p=reader.GetInt32(0), l=reader.GetInt32(1), amt=reader.GetInt32(2);
            if (amt!=500 && amt!=1000) throw new Exception("Unexpected amount");
            posted[p] |= (amt==1000 ? 1 : 0)<<l;
            counts[p]++;
        }
        file.WriteLine($"{a},{string.Join(',',posted)},1,{string.Join(',',counts)}");
    }
}
