using Microsoft.Data.SqlClient;
using RabbitMQ.Client;
using System.Diagnostics;
using System.Text.Json;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;

if(args[0]=="verify"){Checks.Verify(args[1]);return;}
string Env(string k)=>Environment.GetEnvironmentVariable(k)??throw new Exception(k);
string table="dbo.F"+Guid.Parse(Env("EXT_ID")).ToString("N");
async Task<SqlConnection> Open(){
    var db=new SqlConnection(Env("LAB_SQL")); await db.OpenAsync(); return db;
}
async Task Exec(string sql){
    await using var db=await Open();
    await new SqlCommand(sql,db).ExecuteNonQueryAsync();
}
if(args[0]=="serve"){
    var builder=WebApplication.CreateBuilder();
    builder.Logging.ClearProviders();
    var app=builder.Build();
    app.MapGet("/ping",()=>"ok");
    app.MapPost("/post",async (Refund r)=>{
        var policy=Policies.Get(r);
        if(!policy.Accept)return Results.Ok("rejected");
        await using var db=await Open();
        // Either rely on the unique index or acquire a key range lock first.
        var where=policy.Strategy==Write.Lock?
           $" WHERE NOT EXISTS (SELECT 1 FROM {table} WITH(UPDLOCK,HOLDLOCK) WHERE trial=@id AND token=@t)":"";
        var sql=$"""
            INSERT INTO {table}(trial,token,entry)
              OUTPUT inserted.trial,inserted.entry INTO {table}Outbox
              SELECT @id,@t,@e{where};
            SELECT @@ROWCOUNT;
            """;
        using var cmd=new SqlCommand(sql,db);
        cmd.Parameters.AddWithValue("@id",r.Id);
        cmd.Parameters.Add("@t",System.Data.SqlDbType.VarChar,100).Value=policy.Key;
        cmd.Parameters.AddWithValue("@e",r.Entry);
        int count;
        try{count=(int)(await cmd.ExecuteScalarAsync())!;}
        catch(SqlException ex) when(ex.Number is 2601 or 2627){return Results.Ok("duplicate");}
        if(r.Crash && count==1)Environment.Exit(47);
        return Results.Ok(count==1?"posted":"duplicate");
    });
    await app.RunAsync(args[1]);return;
}
var dir=args[1];
Directory.CreateDirectory(dir);
using var stream=new StreamWriter(new FileStream(Path.Combine(dir,"results.jsonl"),FileMode.CreateNew)){AutoFlush=true};
var socket=new TcpListener(IPAddress.Loopback,0);socket.Start();
string url="http://127.0.0.1:"+((IPEndPoint)socket.LocalEndpoint).Port;socket.Stop();
using var client=new HttpClient{BaseAddress=new Uri(url),Timeout=TimeSpan.FromSeconds(10)};
Process? child=null;
async Task Start(){
    child=Process.Start(new ProcessStartInfo("dotnet"){ArgumentList={Assembly.GetExecutingAssembly().Location,"serve",url}})!;
    for(int i=0;i<300;i++){
        if(child.HasExited)throw new Exception("Service failed");
        try{if(await client.GetStringAsync("ping")=="ok")return;}catch(HttpRequestException){}
        await Task.Delay(50);
    }
    throw new TimeoutException();
}
using var broker=new ConnectionFactory{Uri=new Uri(Env("LAB_AMQP"))}.CreateConnection();
using var channel=broker.CreateModel();
string Queue()=>channel.QueueDeclare("",false,true,false).QueueName;
var input=Queue();var output=Queue();var alerts=Queue();
channel.ConfirmSelect();
void Send(string queue,string s){
    channel.BasicPublish("",queue,true,null,Encoding.UTF8.GetBytes(s));
    channel.WaitForConfirmsOrDie(TimeSpan.FromSeconds(10));
}
async Task<BasicGetResult> Read(IModel ch,string q){
    for(int i=0;i<300;i++){
        var b=ch.BasicGet(q,false);if(b!=null)return b;
        await Task.Delay(10);
    }
    throw new TimeoutException("Broker");
}
async Task<string[]> Rows(int id,string suffix){
    using var db=await Open();
    using var cmd=new SqlCommand($"SELECT entry FROM {table}{suffix} WHERE trial={id} ORDER BY entry",db);
    using var reader=await cmd.ExecuteReaderAsync();
    var rows=new List<string>();while(await reader.ReadAsync())rows.Add(reader.GetString(0));
    return rows.ToArray();
}
await Exec($"""
 CREATE TABLE {table}(trial int,token varchar(100),entry varchar(100),PRIMARY KEY(trial,token));
 CREATE TABLE {table}Outbox(trial int,entry varchar(100));
 CREATE TABLE {table}Receipt(trial int,entry varchar(100));
 """);
try{
 await Start();
 int id=0;
 foreach(var model in Policies.Names)
 foreach(var scenario in Checks.Schedules){
    id++;
    var expected=Checks.Expected(scenario);
    var trace=new List<string>();
    void Log(string s)=>trace.Add($"{DateTime.UtcNow:O} {id} {s}");
    Log("approved "+string.Join(",",expected));
    var a=new Refund(id,model,"M","A","m1",500,500,false);
    async Task<string> Post(Refund r){
        var res=await client.PostAsJsonAsync("post",r);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<string>())!;
    }
    async Task Deliver(Refund r,bool crash=false){
        Send(input,JsonSerializer.Serialize(r));
        for(int n=0;n<=(crash?1:0);n++){
            using var consumer=broker.CreateModel();
            var b=await Read(consumer,input);
            var item=JsonSerializer.Deserialize<Refund>(b.Body.Span)!;
            if(item!=r || b.Redelivered!=(n==1))throw new Exception("Unexpected delivery");
            Log($"{item.Message} {item.Entry} redelivery={b.Redelivered}");
            if(crash && n==0){
                try{await Post(item with{Crash=true});throw new Exception("Expected exit");}
                catch(HttpRequestException){
                    if(!child!.WaitForExit(5000)||child.ExitCode!=47)throw;
                    Log("exit47");consumer.Close();child.Dispose();await Start();Log("restart");
                }
            }else{
                var response=await Post(item);consumer.BasicAck(b.DeliveryTag,false);
                Log($"{item.Message} {response} ack");
            }
        }
    }
    if(scenario=="parallel"){
        // Concurrent HTTP calls after fan-out. The broker is outside this branch.
        var tasks=Enumerable.Range(0,8).Select(i=>Post(a with{Message="c"+i})).ToArray();
        var replies=await Task.WhenAll(tasks);
        for(int j=0;j<8;j++)Log($"c{j} {replies[j]}");
    }else{
        await Deliver(a,scenario=="crash");
        switch(scenario){
            case "same":await Deliver(a);break;
            case "reissue":await Deliver(a with{Message="m2"});break;
            case "different":await Deliver(a with{Approval="B",Message="m2"});break;
            case "tenant":await Deliver(a with{Merchant="N",Message="m2"});break;
            case "changed":await Deliver(a with{Amount=400,Message="m2"});break;
        }
    }
    var ledger=await Rows(id,"");var events=await Rows(id,"Outbox");
    async Task Dispatch(string entry){
        Send(output,$"{id}:{entry}");var b=await Read(channel,output);
        if(Encoding.UTF8.GetString(b.Body.Span)!=$"{id}:{entry}")throw new Exception("Routing");
        using var db=await Open();
        using var cmd=new SqlCommand($"INSERT INTO {table}Receipt VALUES (@id,@e)",db);
        cmd.Parameters.AddWithValue("@id",id);cmd.Parameters.AddWithValue("@e",entry);
        await cmd.ExecuteNonQueryAsync();channel.BasicAck(b.DeliveryTag,false);Log("receipt "+entry);
    }
    foreach(var e in events)if(scenario!="gap")await Dispatch(e);
    var received=await Rows(id,"Receipt");
    var flags=MonitorChecks.Check(expected,ledger,events,received,trace);
    string? notification=null;
    if(flags.Length>0){
        Send(alerts,$"{id} {string.Join(",",flags)}");var b=await Read(channel,alerts);
        notification=Encoding.UTF8.GetString(b.Body.Span);channel.BasicAck(b.DeliveryTag,false);
        Log("alert "+notification);
    }
    if(flags.Contains("event")&&received.Length==0){
        foreach(var e in events)await Dispatch(e);
        Log("republished");
    }
    if(flags.Contains("ledger"))Log("manual-review");
    var final=await Rows(id,"Receipt");
    var row=new Trial(id,model,scenario,expected,ledger,events,received,final,flags,notification,trace.ToArray());
    stream.WriteLine(JsonSerializer.Serialize(row));
 }
 stream.Close(); Checks.Verify(dir);
}finally{
 if(child!=null&&!child.HasExited){child.Kill();child.WaitForExit();}
 await Exec($"DROP TABLE {table}Receipt,{table}Outbox,{table}");
}

record Trial(int Id,string Model,string Schedule,string[] Expected,string[] Ledger,string[] Events,string[] Received,string[] Final,string[] Flags,string? Alert,string[] Trace);
record Refund(int Id,string Model,string Merchant,string Approval,string Message,int Amount,int Approved,bool Crash){
    public string Entry=>$"{Merchant}:{Approval}:{Amount}";
}
enum Write{Insert,Lock}
record Decision(Write Strategy,string Key,bool Accept);
