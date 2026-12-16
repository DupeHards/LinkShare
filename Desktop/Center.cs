using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace LinkShare;

public partial class MainWindow
{
    string CenterFile => Path.Combine(networkFolder,"central.json");
    Customer? loadedCenter;
    Overview? overview;
    static string Term(string key) => key switch {
        "reader"=>Ui.Pick("Lecture","Reader"), "admin"=>Ui.Pick("Administrateur","Administrator"),
        "agent"=>"Agent", "view"=>Ui.Pick("Consultation","View"), "report"=>Ui.Pick("Rapport","Report"),
        "denied"=>Ui.Pick("Refus","Denied"), "revoke"=>Ui.Pick("Révocation","Revocation"),
        "backup"=>Ui.Pick("Sauvegarde","Backup"), "restore"=>Ui.Pick("Restauration","Restore"),
        "before-restore"=>Ui.Pick("Avant restauration","Before restore"), _=>key };

    void ResetCenter()
    {
        loadedCenter=null;
        CenterUrl.Clear(); ServerPin.Clear(); OwnPin.Clear();
        ClearOverview(this,null);
    }

    void ClearOverview(object sender,TextChangedEventArgs? e)
    {
        if (CenterAdmin==null) return;
        overview=null;
        CenterAdmin.Visibility=Visibility.Collapsed;
        CenterStatus.Text="";
        Grants.ItemsSource=Fleet.ItemsSource=AuditList.ItemsSource=Snapshots.ItemsSource=null;
        GrantPin.Clear(); GrantLabel.Clear();
    }

    void LoadCenter()
    {
        if (loadedCenter==clients.Active)
        {
            if (overview!=null) RenderCenter(overview);
            return;
        }
        ResetCenter();
        loadedCenter=clients.Active;
        try
        {
            if (!File.Exists(CenterFile)) return;
            var endpoint=JsonSerializer.Deserialize<Endpoint>(File.ReadAllText(CenterFile))!;
            if (endpoint.Client!=clients.Active.Name) return;
            CenterUrl.Text=endpoint.Url;
            ServerPin.Text=endpoint.ServerPin;
            OwnPin.Text=endpoint.ClientPin;
        }
        catch(Exception ex) { CenterStatus.Text=ex.Message; }
    }

    void ForgetCenter(object sender,RoutedEventArgs e)
    {
        try { File.Delete(CenterFile); ResetCenter(); }
        catch(Exception ex) { CenterStatus.Text=ex.Message; }
    }

    record PermissionRow(string Id,Grant Permission)
    {
        public override string ToString() => $"{Permission.Label}   /   {Term(Permission.Role)}   /   "+
            (Permission.Expiry?.ToLocalTime().ToString("d") ?? Ui.Pick("Expiration inconnue","Unknown expiry"))+"   /   "+Id;
    }

    void PickGrant(object sender,SelectionChangedEventArgs e)
    {
        if (Grants.SelectedItem is not PermissionRow row) return;
        GrantPin.Text=row.Id;
        GrantLabel.Text=row.Permission.Label;
    }

    void RenderCenter(Overview data)
    {
        overview=data;
        var now=DateTimeOffset.UtcNow;
        bool Late(Node n)=>now-n.Seen>TimeSpan.FromMinutes(35);
        string stale=Ui.Pick("En retard","Overdue");
        CenterStatus.Text=$"{Term(data.Role)}   /   {data.Nodes.Length} {Ui.Pick("postes","computers")}   /   {stale} · {data.Nodes.Count(Late)}";
        Fleet.ItemsSource=data.Nodes.OrderByDescending(Late).Select(n=>new {
            n.Label, Status=n.Expiry<=now ? Ui.Pick("Expiré","Expired") : Late(n)?stale:Ui.Pick("Récent","Recent"),
            Seen=n.Seen.LocalDateTime.ToString("g"), Smb=StateText(n.Data.Smb), Disk=n.Data.FreeGiB,
            Minutes=n.Data.UptimeMinutes,n.Data.Version,Expiry=n.Expiry.LocalDateTime.ToString("d")
        }).ToList();
        CenterAdmin.Visibility=data.Role=="admin"?Visibility.Visible:Visibility.Collapsed;
        Grants.ItemsSource=data.Grants?.Select(p=>new PermissionRow(p.Key,p.Value)).ToList();
        Snapshots.ItemsSource=data.Backups;
        AuditList.ItemsSource=data.Events?.Select(a=>$"{a.Time.LocalDateTime:g}  ·  {Term(a.Action)}  ·  {a.Actor[..12]}  ·  {Term(a.Subject)}").ToList();
    }

    async void CenterAction(object sender,RoutedEventArgs e)
    {
        var client=clients.Active;
        var button=(Button)sender;
        var action=(string)button.Tag;
        var endpoint=new Endpoint(CenterUrl.Text.Trim(),ServerPin.Text.Trim(),OwnPin.Text.Trim(),client.Name);
        var target=action=="restore" ? Snapshots.SelectedItem as string ?? "" : GrantPin.Text.Trim();
        if (action is "view" or "backup") target="";
        if (action=="restore" && target=="") { CenterStatus.Text=Ui.Pick("Sélectionnez une sauvegarde.","Select a backup."); return; }
        if (action!="view" && !await Confirm($"{button.Content} · {client.Name} · {target} ?")) return;
        if (client!=clients.Active) return;
        CenterControls.IsEnabled=false;
        CenterStatus.Text=Ui.Pick("Connexion…","Connecting…");
        try
        {
            var data=await CentralLink.Send(endpoint,new(client.Name,action,target,GrantLabel.Text.Trim()),StoreLocation.CurrentUser);
            if (client!=clients.Active) return;
            RenderCenter(data);
            if (action=="view") File.WriteAllText(CenterFile,JsonSerializer.Serialize(endpoint));
        }
        catch(Exception ex)
        {
            if (client==clients.Active)
            {
                ClearOverview(this,null);
                CenterStatus.Text=Ui.Pick("Échec de la demande · ","Request failed · ")+ex.GetBaseException().Message;
            }
        }
        finally { CenterControls.IsEnabled=true; }
    }
}
