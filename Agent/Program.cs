using System.Diagnostics;
using System.ServiceProcess;
using System.Text.Json;

sealed class Agent : ServiceBase
{
    const string NameInWindows = "LinkShareAgent";
    readonly object gate = new();
    Timer? timer;

    Agent()
    {
        ServiceName = NameInWindows;
        AutoLog = false;
        CanShutdown = true;
    }

    static string Snapshot()
    {
        using var smb = new ServiceController("LanmanServer");
        var disk = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        string state;
        try { state = smb.Status.ToString(); }
        catch (InvalidOperationException) { state = "Unavailable"; }
        return JsonSerializer.Serialize(new {
            Version = typeof(Agent).Assembly.GetName().Version!.ToString(3),
            UptimeMinutes = Environment.TickCount64 / 60000,
            FreeGiB = disk.AvailableFreeSpace / (1L << 30),
            Smb = state
        });
    }

    int publishing;
    async Task Publish(string snapshot)
    {
        if (Interlocked.Exchange(ref publishing,1)!=0) return;
        try
        {
            using var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\LinkShare");
            if (key?.GetValue("Central") is not string json || string.IsNullOrWhiteSpace(json)) return;
            var config=JsonSerializer.Deserialize<Endpoint>(json)!;
            await CentralLink.Send(config,new(config.Client,"report",Data:JsonSerializer.Deserialize<Health>(snapshot)),
                System.Security.Cryptography.X509Certificates.StoreLocation.LocalMachine);
        }
        catch (Exception ex)
        {
            try { EventLog.WriteEntry(NameInWindows,ex.Message,EventLogEntryType.Warning,802); }
            catch { }
        }
        finally { Volatile.Write(ref publishing,0); }
    }

    void Report(object? ignored)
    {
        lock (gate)
        {
            if (timer == null) return;
            try
            {
                var snapshot=Snapshot();
                _=Task.Run(()=>Publish(snapshot));
                EventLog.WriteEntry(NameInWindows, snapshot, EventLogEntryType.Information, 800);
            }
            catch (Exception ex)
            {
                try { EventLog.WriteEntry(NameInWindows, ex.Message, EventLogEntryType.Error, 801); }
                catch { /* The Windows log may be unavailable. Retry at the next interval. */ }
            }
        }
    }

    protected override void OnStart(string[] args)
    {
        lock (gate) timer = new Timer(Report, null, TimeSpan.Zero, TimeSpan.FromMinutes(15));
    }

    protected override void OnCustomCommand(int command)
    {
        if (command == 128) ThreadPool.QueueUserWorkItem(Report);
    }

    protected override void OnStop()
    {
        lock (gate) { timer?.Dispose(); timer = null; }
    }

    protected override void OnShutdown() => OnStop();

    static void Main(string[] args)
    {
        if (args is ["--check"]) { Console.WriteLine(Snapshot()); return; }
        using var agent = new Agent();
        Run(agent);
    }
}
