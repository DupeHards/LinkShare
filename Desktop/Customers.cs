using Microsoft.Win32;
using System.IO;
using System.Windows;

namespace LinkShare;

public partial class MainWindow
{
    void UpdateClientBadge()
    {
        ActiveClient.Content = "●  " + clients.Active.Name;
        ActiveClient.ToolTip = Ui.Pick("Client actif · ","Active client · ")+clients.Active.Name;
        Title = "LinkShare   /   "+clients.Active.Name;
    }

    void ManageClients(object sender,RoutedEventArgs e) => Nav.SelectedIndex=1;

    void Reload()
    {
        if (Nav.SelectedIndex==0) { Find(); return; }
        var config=clients.Read(clients.Active);
        Customers.ItemsSource=clients.All.OrderBy(c=>c.Name).ToList();
        Customers.SelectedItem=clients.Active;
        var counts=config.Equipment.ToLookup(x=>x.Site,StringComparer.OrdinalIgnoreCase);
        Groups.ItemsSource=config.Sites.Select(site=>new Group(site,counts[site].Count())).ToList();
    }

    void Find()
    {
        var rows=clients.Search(GlobalSearch.IsChecked==true,Query.Text,BySite.Text.Trim(),ByType.Text.Trim()).ToList();
        Stations.ItemsSource=rows;
        CountLabel.Text=Ui.Pick($"{rows.Count} résultat(s)",$"{rows.Count} results");
    }

    void SearchChanged(object sender,RoutedEventArgs e)
    {
        if (IsInitialized && Nav.SelectedIndex==0) TryChange(Find);
    }

    void TryChange(Action action)
    {
        try { Incoming.Text=""; action(); }
        catch (Exception ex) { Info(ex.Message); }
    }

    void ClearFilters()
    {
        GlobalSearch.IsChecked=false;
        Query.Clear();
        BySite.Clear();
        ByType.Clear();
    }

    void Reset(object sender,RoutedEventArgs e)
    {
        ClearFilters();
        Nav.SelectedIndex=0;
        Find();
    }

    void Choose(object sender,RoutedEventArgs e)
    {
        if (Groups.SelectedItem is not Group group) return;
        ClearFilters();
        BySite.Text=Site.Text=group.Site;
        Nav.SelectedIndex=0;
        ClearAsset(sender,e);
    }

    void ClearAsset(object sender,RoutedEventArgs e)
    {
        Stations.SelectedItem=null;
        Site.Text=BySite.Text;
        Host.Clear(); Alias.Clear(); Kind.Text="PC";
    }

    void FillAsset(object sender,RoutedEventArgs e)
    {
        if (Stations.SelectedItem is not Match hit) return;
        if (hit.Client!=clients.Active)
        {
            Site.Clear(); Host.Clear(); Alias.Clear(); Kind.Clear();
            Info(Ui.Pick("Ouvrez ce client pour utiliser la fiche.","Open this client to use this record."));
            return;
        }
        Incoming.Text="";
        Site.Text=hit.Asset.Site;
        Host.Text=hit.Asset.Address;
        Kind.Text=hit.Asset.Type;
        Alias.Text=hit.Asset.Label;
    }

    Asset FormAsset() => new(Site.Text.Trim(),Host.Text.Trim(),Kind.Text.Trim(),Alias.Text.Trim());

    Asset SelectedAsset()
    {
        if (Stations.SelectedItem is not Match hit || hit.Client!=clients.Active)
            throw new InvalidOperationException(Ui.Pick("Choisissez une fiche du client actif.","Choose an entry for the active client."));
        return hit.Asset;
    }

    void Add(object sender,RoutedEventArgs e) => TryChange(() =>
    {
        if (GlobalSearch.IsChecked==true)
            throw new InvalidOperationException(Ui.Pick("Désactivez Tous les clients avant l’ajout.","Clear All clients before adding."));
        clients.Put(FormAsset());
        ClearFilters();
        Find();
        Host.Clear(); Alias.Clear();
    });

    void UpdateAsset(object sender,RoutedEventArgs e) => TryChange(() =>
    {
        clients.Put(FormAsset(),SelectedAsset());
        ClearFilters();
        Find();
    });

    async void Remove(object sender,RoutedEventArgs e)
    {
        try
        {
            var a=SelectedAsset();
            if (!await Confirm(Ui.Pick($"Retirer {a.Address} de {clients.Active.Name} / {a.Site} ?",
                $"Remove {a.Address} from {clients.Active.Name} / {a.Site}?"))) return;
            clients.Remove(a);
            ClearAsset(sender,e);
            Find();
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    void UseShare(object sender,RoutedEventArgs e) => TryChange(() =>
    {
        var asset=SelectedAsset();
        DriveMapping.Validate(new(asset.Address,"",false,false));
        Targets.UnselectAll();
        Letter.Clear();
        Unc.Text=asset.Address;
        Nav.SelectedIndex=7;
    });

    bool CanChangeClient()
    {
        if (busy || sending || receiving || mapping || decision!=null ||
            driveQueue.Jobs.Any(j=>j.Result.Status==DriveStatus.Sending))
        {
            Info(Ui.Pick("Attendez la fin des opérations en cours.","Wait for active operations to finish."));
            return false;
        }
        return true;
    }

    async Task<bool> SwitchClient(Customer customer)
    {
        if (customer==clients.Active) return true;
        if (!CanChangeClient()) return false;
        if (network!=null || shipment.Count>0 || queue.Count>0)
        {
            if (!await Confirm(Ui.Pick($"Ouvrir {customer.Name} ? Le réseau sera arrêté et les sélections de fichiers seront vidées.",
                $"Open {customer.Name}? Networking will stop and file selections will be cleared."))) return false;
        }
        if (!CanChangeClient()) return false;
        var folder=clients.Folder(customer);
        var nextHistory=new History(folder);
        var nextQueue=new DriveQueue(folder);
        clients.Activate(customer);
        StopNetwork();
        identity?.Dispose(); identity=null;
        networkFolder=folder;
        ResetCenter();
        AgentHost.Clear();
        AgentResult.Text="";
        history=nextHistory;
        driveQueue=nextQueue;
        Shares.SetFolder(folder);
        Client.Clear(); SiteName.Clear();
        queue.Clear(); shipment.Clear(); Folder.Clear(); Status.Clear();
        Recipients.ItemsSource=Records.ItemsSource=Results.ItemsSource=null;
        Targets.ItemsSource=Mappings.ItemsSource=DriveJobs.ItemsSource=null;
        Summary.Text=DriveNotice.Text=Incoming.Text=QueuePreview.Text="";
        Unc.Clear(); Letter.Clear(); Remember.IsChecked=true;
        ClearFilters();
        ClearAsset(this,new RoutedEventArgs());
        UpdateClientBadge();
        Navigate(this,new RoutedEventArgs());
        return true;
    }

    async void ChooseClient(object sender,RoutedEventArgs e)
    {
        try
        {
            if (Customers.SelectedItem is Customer c && await SwitchClient(c)) Reload();
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    async void OpenMatch(object sender,RoutedEventArgs e)
    {
        if (Stations.SelectedItem is not Match hit) return;
        try
        {
            if (!await SwitchClient(hit.Client)) return;
            ClearFilters();
            BySite.Text=hit.Asset.Site;
            Find();
            Stations.SelectedItem=hit;
            Stations.ScrollIntoView(hit);
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    async void NewClient(object sender,RoutedEventArgs e)
    {
        if (!CanChangeClient()) return;
        try
        {
            var c=clients.Create(Client.Text);
            Reload();
            await SwitchClient(c);
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    async void RenameClient(object sender,RoutedEventArgs e)
    {
        string name=Client.Text.Trim();
        if (name.Length==0 || !await Confirm(Ui.Pick($"Renommer {clients.Active.Name} en {name} ?",
            $"Rename {clients.Active.Name} to {name}?"))) return;
        TryChange(() => {
            clients.Create(name,true);
            Client.Clear();
            UpdateClientBadge();
            Navigate(sender,e);
        });
    }

    void NewSite(object sender,RoutedEventArgs e) => TryChange(() =>
    {
        clients.Site(null,SiteName.Text);
        SiteName.Clear(); Reload();
    });

    void RenameSite(object sender,RoutedEventArgs e) => TryChange(() =>
    {
        if (Groups.SelectedItem is not Group g) throw new InvalidOperationException(Ui.Pick("Sélectionnez un site.","Select a site."));
        clients.Site(g.Site,SiteName.Text);
        BySite.Clear(); Site.Clear(); SiteName.Clear(); Reload();
    });

    async void DropSite(object sender,RoutedEventArgs e)
    {
        if (Groups.SelectedItem is Group g && await Confirm(Ui.Pick($"Retirer le site vide {g.Site} ?",$"Remove empty site {g.Site}?")))
            TryChange(()=> { clients.Site(g.Site,null); BySite.Clear(); Site.Clear(); Reload(); });
    }

    void ExportClient(object sender,RoutedEventArgs e) => TryChange(() =>
    {
        var dlg=new SaveFileDialog { Filter="JSON|*.json",FileName=$"LinkShare-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
        if (dlg.ShowDialog(this)!=true) return;
        clients.Export(dlg.FileName);
        Info(Ui.Pick("Configuration exportée · ","Configuration exported · ")+dlg.FileName);
    });

    async void ImportClient(object sender,RoutedEventArgs e)
    {
        try
        {
            var dlg=new OpenFileDialog {Filter="JSON|*.json"};
            if (dlg.ShowDialog(this)!=true) return;
            var config=Clients.Parse(dlg.FileName);
            if (!await Confirm(Ui.Pick($"Fusionner {config.Client} avec le client actif {clients.Active.Name} ?\n{config.Sites.Length} site(s), {config.Equipment.Length} équipement(s).",
                $"Merge {config.Client} into the active client {clients.Active.Name}?\n{config.Sites.Length} sites, {config.Equipment.Length} assets."))) return;
            clients.Import(config);
            Reload();
            Info(Ui.Pick("Import terminé.","Import complete."));
        }
        catch (Exception ex) { Info(ex.Message); }
    }
}
