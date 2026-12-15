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

    void Report(object? ignored)
    {
        lock (gate)
        {
            if (timer == null) return;
            try { EventLog.WriteEntry(NameInWindows, Snapshot(), EventLogEntryType.Information, 800); }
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
