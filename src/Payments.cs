using System.Diagnostics;
using System.Reflection;

record Intent(int Trial, int Amount, string Policy, string Fault);

static class Payments
{
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12) };

    public static async Task Serve(string role, string upstream)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.MapPost("/pay", async (Intent x, HttpContext context) =>
        {
            if (role == "gateway")
            {
                if (x.Fault == "before") { context.Abort(); return Results.Empty; }
                await Store.Post("capture", x.Trial, "P", x.Amount, x.Policy == "both" ? "P" : null);
                if (x.Fault == "after") { context.Abort(); return Results.Empty; }
            }
            else
            {
                if (x.Policy != "none" && (await Store.Rows("orders", x.Trial)).Length > 0)
                    return Results.Ok(x);
                try
                {
                    using var reply = await Client.PostAsJsonAsync(upstream + "/pay", x);
                    if (!reply.IsSuccessStatusCode) return Results.StatusCode(500);
                }
                catch (HttpRequestException) { return Results.StatusCode(502); }
                if (x.Fault == "exit") Environment.Exit(47);
                await Store.Post("orders", x.Trial, "P", x.Amount, x.Policy == "none" ? null : "P");
                if (x.Fault == "client") { context.Abort(); return Results.Empty; }
            }
            return Results.Ok(x);
        });
        await app.StartAsync();
        Console.WriteLine(app.Urls.Single());
        await app.WaitForShutdownAsync();
    }

    sealed class Service(string role, string upstream = "-") : IDisposable
    {
        Process? process;
        public string Url { get; private set; } = "";
        public async Task Start()
        {
            var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, UseShellExecute = false };
            info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            info.ArgumentList.Add(role);
            info.ArgumentList.Add(upstream);
            process = Process.Start(info)!;
            Url = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30))
                ?? throw new Exception("Service failed to start");
        }
        public async Task Restart()
        {
            await process!.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            if (process.ExitCode != 47) throw new Exception("Unexpected checkout exit");
            process.Dispose();
            await Start();
        }
        public void Dispose()
        {
            if (process is { HasExited: false }) { process.Kill(); process.WaitForExit(); }
            process?.Dispose();
        }
    }

    static async Task<int> Send(string url, Intent x)
    {
        try
        {
            using var reply = await Client.PostAsJsonAsync(url + "/pay", x);
            if (reply.IsSuccessStatusCode && await reply.Content.ReadFromJsonAsync<Intent>() != x)
                throw new Exception("Response differs from instruction");
            return (int)reply.StatusCode;
        }
        catch (HttpRequestException) { return 0; }
    }

    public static async Task Run(Report report)
    {
        using var gateway = new Service("gateway");
        await gateway.Start();
        using var checkout = new Service("checkout", gateway.Url);
        await checkout.Start();
        int trial = 0;
        foreach (var policy in new[] { "none", "checkout", "both" })
        foreach (var fault in new[] { "ok", "before", "after", "exit", "client" })
        for (int amount = 500; amount <= 4000; amount += 500)
        {
            var x = new Intent(++trial, amount, policy, fault);
            int first = await Send(checkout.Url, x);
            int expected = fault switch { "ok" => 200, "before" or "after" => 502, _ => 0 };
            if (first != expected) throw new Exception($"Unexpected status {first} for {x}");
            if (fault == "exit") await checkout.Restart();
            int final = first == 200 ? first : await Send(checkout.Url, x with { Fault = "ok" });
            var orders = await Store.Rows("orders", trial);
            if (final != 200 || orders.Length == 0) throw new Exception("Basic check failed");
            string[] want = [$"P:{amount}"];
            await report.Record("capture", trial, policy, fault, want, !orders.SequenceEqual(want),
                $"first={first} final={final} orders={string.Join('|',orders)}");
        }
    }
}
