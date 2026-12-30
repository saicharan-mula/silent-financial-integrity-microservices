using System.Text.Json;
var a=new Refund("M","A","m1",500,500);
Refund[] alphabet=[a,a with{Message="m2"},a with{Merchant="N",Message="m3"},
 a with{Approval="B",Message="m4"},a with{Amount=400,Message="m5"},a with{Amount=600,Message="m6"}];
int errors=0;
var rows=new List<string>();
for(int i=0;i<6;i++)
for(int j=0;j<6;j++)
for(int k=0;k<6;k++){
    List<Refund> input=[alphabet[i],alphabet[j],alphabet[k]];
    var expected=input.Where(x=>x.Amount==x.Approved).DistinctBy(x=>(x.Merchant,x.Approval)).ToList();
    var actual=args.Length==3 && args[2]=="repaired" ? Repaired.Apply(input) : Generated.Apply(input);
    var wrong=!expected.SequenceEqual(actual);
    if(wrong)errors++;
    rows.Add(JsonSerializer.Serialize(new{Sequence=$"{i}{j}{k}",Expected=expected.Select(x=>x.Message),Actual=actual.Select(x=>x.Message),Wrong=wrong}));
}
if(args[0]=="verify"){
 if(!File.ReadLines(args[1]).SequenceEqual(rows))throw new Exception("Archived values differ");
}else{
 using var writer=new StreamWriter(new FileStream(args[1],FileMode.CreateNew));
 foreach(var row in rows)writer.WriteLine(row);
}
if (args[0] == "verify")
    Console.WriteLine($"Verified {rows.Count} archived sequences. Observed {errors} incorrect outputs as recorded.");
else
    Console.WriteLine($"Incorrect {errors}/{rows.Count}");
record Refund(string Merchant,string Approval,string Message,int Amount,int Approved);
