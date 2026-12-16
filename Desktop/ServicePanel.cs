using System.Diagnostics.Eventing.Reader;
using System.ServiceProcess;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace LinkShare;

public partial class MainWindow
{
    const string ServiceId = "LinkShareAgent";
    record Diagnostic(string Version,long UptimeMinutes,long FreeGiB,string Smb);

    void ClearAgentResult(object sender,TextChangedEventArgs e)
    {
        if (AgentResult!=null) AgentResult.Text="";
    }

    static string ReadReport(string host)
    {
        using var remote = host=="." ? null : new EventLogSession(host);
        var query = new EventLogQuery("Application", PathType.LogName,
            "*[System[Provider[@Name='LinkShareAgent'] and (EventID=800 or EventID=801)]]")
            { ReverseDirection=true };
        if (remote!=null) query.Session=remote;
        using var reader = new EventLogReader(query);
        using var entry = reader.ReadEvent();
        if (entry==null) return Ui.Pick("Aucun rapport disponible.","No report available.");
        var payload=entry.Properties[0].Value.ToString()!;
        if (entry.Id==801) return $"{entry.TimeCreated:g} · {payload}";
        var d=JsonSerializer.Deserialize<Diagnostic>(payload)!;
        return $"{entry.TimeCreated:g}   /   v{d.Version}   /   SMB · {StateText(d.Smb)}\n"+
            Ui.Pick($"Windows actif depuis {d.UptimeMinutes} min · {d.FreeGiB} Gio libres sur le disque système",
                    $"Windows uptime {d.UptimeMinutes} min · {d.FreeGiB} GiB free on the system drive");
    }

    static string StateText(string text) => Ui.English ? text : text switch {
        "Running"=>"En cours", "Stopped"=>"Arrêté", "Automatic"=>"Automatique",
        "Manual"=>"Manuel", "Disabled"=>"Désactivé", "Unavailable"=>"Indisponible",
        "StartPending"=>"Démarrage", "StopPending"=>"Arrêt", "Paused"=>"En pause", _=>text };

    static string ControlAgent(string host,string action)
    {
        if (action=="read") return ReadReport(host);
        using var service=new ServiceController(ServiceId,host);
        var limit=TimeSpan.FromSeconds(25);
        if (action=="start" && service.Status!=ServiceControllerStatus.Running)
        {
            service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running,limit);
        }
        if (action=="stop" && service.Status!=ServiceControllerStatus.Stopped)
        {
            service.Stop(false);
            service.WaitForStatus(ServiceControllerStatus.Stopped,limit);
        }
        if (action=="report")
        {
            service.ExecuteCommand(128);
            return Ui.Pick("Diagnostic demandé. Consultez le dernier rapport dans quelques secondes.",
                           "Diagnostics requested. Read the latest report in a few seconds.");
        }
        return $"{StateText(service.Status.ToString())} · {StateText(service.StartType.ToString())}";
    }

    async void ManageAgent(object sender,RoutedEventArgs e)
    {
        var client=clients.Active;
        var address=AgentHost.Text.Trim();
        var action=(string)((Button)sender).Tag;
        string host=address.Length==0 ? "." : address;
        string target=host=="." ? Environment.MachineName : host;
        try
        {
            if (address.Length>0 && (Uri.CheckHostName(address) is not (UriHostNameType.Dns or UriHostNameType.IPv4)
                || address=="." || !clients.Read(client).Equipment.Any(a=>a.Address.Equals(address,StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException(Ui.Pick("Indiquez un DNS ou une IPv4 du client actif.","Enter a DNS name or IPv4 belonging to the active client."));
            if (action!="state" && (host!="." || action!="read") &&
                !await Confirm($"{((Button)sender).Content} · {target} ?")) return;
            if (clients.Active!=client || AgentHost.Text.Trim()!=address) return;
            ServiceActions.IsEnabled=AgentHost.IsEnabled=false;
            AgentResult.Text=target+" …";
            var result=await Task.Run(()=>ControlAgent(host,action));
            if (clients.Active==client) AgentResult.Text=target+" · "+result;
        }
        catch (Exception ex)
        {
            if (clients.Active==client) AgentResult.Text=target+" · "+ex.GetBaseException().Message;
        }
        finally { ServiceActions.IsEnabled=AgentHost.IsEnabled=true; }
    }
}
