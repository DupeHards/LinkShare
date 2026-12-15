using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using LinkShare.Core;

namespace LinkShare;

public partial class MainWindow
{
    string networkFolder;
    PeerNetwork? network;
    X509Certificate2? identity;
    record Row(string Address, string Code, string State, bool Trusted)
    {
        public string ShortCode => Trusted ? Code[..8] + "…" : Ui.Pick("Non vérifiée", "Unverified");
    }

    X509Certificate2 LoadIdentity()
    {
        string path = Path.Combine(networkFolder,"identity.bin");
        if (File.Exists(path))
        {
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
            try { return X509CertificateLoader.LoadPkcs12(bytes,""); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        using var fresh = PeerNetwork.Generate();
        var pfx = fresh.Export(X509ContentType.Pfx);
        try
        {
            var encrypted = ProtectedData.Protect(pfx,null,DataProtectionScope.CurrentUser);
            using (var file = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                file.Write(encrypted);
            return X509CertificateLoader.LoadPkcs12(pfx,"");
        }
        finally { CryptographicOperations.ZeroMemory(pfx); }
    }

    void ToggleNetwork(object sender, RoutedEventArgs e)
    {
        if (network != null) { StopNetwork(); return; }
        try
        {
            identity ??= LoadIdentity();
            network = new PeerNetwork(identity,networkFolder);
            var session = network;
            network.DriveApproval = (peer,request,token) => session == network ? AskDrive(peer,request,token) : Task.FromResult(new DriveResult(DriveStatus.Canceled));
            network.RequestFolder = (peer,parcel) => session == network ? AskFolder(peer,parcel) : Task.FromResult<string?>(null);
            network.Receiving = (message,active) => { if (network == session) ReceiveStatus(message,active); };
            network.Received = (peer,parcel,result) => Dispatcher.InvokeAsync(() => {
                if (session == network) Record(Ui.Pick("Réception", "Received"),peer,parcel,result);
            });
            Toggle.Content = Ui.Pick("Désactiver", "Disable");
            PairPanel.IsEnabled = true;
            MyCode.Text = network.Code;
            _ = MonitorPeers(network);
        }
        catch (Exception ex) { StopNetwork(); Info(ex.Message); }
    }

    void StopNetwork()
    {
        network?.Dispose();
        network = null;
        available.Clear();
        Nodes.ItemsSource = null;
        Toggle.Content = Ui.Pick("Activer le réseau", "Enable networking");
        PairPanel.IsEnabled = false;
        Address.Clear();
        RemoteCode.Clear();
        MyCode.Text = Ui.Pick("Réseau désactivé", "Networking disabled");
        NetworkState.Text = Ui.Pick("Détection et écoute arrêtées.", "Discovery and listening stopped.");
    }

    async Task MonitorPeers(PeerNetwork current)
    {
        while (network == current)
        {
            try
            {
                var peers = current.Peers;
                var online = new HashSet<string>();
                await Task.Run(async () => {
                    await Parallel.ForEachAsync(peers,new ParallelOptions { MaxDegreeOfParallelism = 6 },
                        async (peer,_) => {
                            if (await current.Online(peer)) lock (online) online.Add(peer.Code);
                        });
                });
                if (network != current) return;
                bool changed = !available.SetEquals(online);
                available = online;
                if (changed && Nav.SelectedIndex == 7) ShowTargets();
                DispatchDrives(current);
                var selected = Nodes.SelectedItem as Row;
                var rows = current.Peers.Select(p => new Row(p.Address,p.Code,
                    online.Contains(p.Code) ? Ui.Pick("En ligne · TLS", "Online · TLS") : Ui.Pick("Hors ligne ou non validé", "Offline or unverified"),true))
                    .Concat(current.Discovered().Select(p => new Row(p.Address,p.Code,Ui.Pick("Détecté · à associer", "Discovered · pair to connect"),false))).ToList();
                Nodes.ItemsSource = rows;
                Nodes.SelectedItem = rows.Find(r => r.Code == selected?.Code);
                NetworkState.Text = current.DiscoveryError == null
                    ? Ui.Pick($"{online.Count} en ligne · {rows.Count} poste(s) visible(s) · TCP et UDP {PeerNetwork.Port}", $"{online.Count} online · {rows.Count} computers visible · TCP and UDP {PeerNetwork.Port}")
                    : Ui.Pick("Découverte indisponible. Ajout manuel possible. ", "Discovery unavailable. You can still add computers manually. ") + current.DiscoveryError;
            }
            catch (Exception ex) { if (network == current) NetworkState.Text = ex.Message; }
            await Task.Delay(5000);
        }
    }

    void SelectPeer(object sender, RoutedEventArgs e)
    {
        if (Nodes.SelectedItem is Row r && !r.Trusted && Address.Text != r.Address)
        {
            Address.Text = r.Address;
            RemoteCode.Clear();
        }
    }

    void Pair(object sender, RoutedEventArgs e)
    {
        if (network == null) return;
        try
        {
            network.Trust(Address.Text,RemoteCode.Text);
            Address.Clear();
            RemoteCode.Clear();
            Nodes.SelectedItem = null;
            NetworkState.Text = Ui.Pick("Identité enregistrée. Validez aussi sur le poste distant.", "Identity saved. Confirm on the other computer too.");
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    async void Revoke(object sender, RoutedEventArgs e)
    {
        if (network == null || Nodes.SelectedItem is not Row { Trusted: true } row) return;
        if (!await Confirm(Ui.Pick($"Révoquer {row.Address} ?", $"Revoke access for {row.Address}?"))) return;
        try
        {
            network.Forget(row.Code);
            foreach (var job in driveQueue.Jobs.Where(j=>j.Target.Code==row.Code && j.Result.Status==DriveStatus.Pending).ToArray())
                driveQueue.Set(job.Id,new(DriveStatus.Canceled));
            Nodes.ItemsSource = null;
        }
        catch (Exception ex) { Info(ex.Message); }
    }
}
