using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using LinkShare.Core;

namespace LinkShare;

public partial class MainWindow
{
    readonly string networkFolder;
    PeerNetwork? network;
    X509Certificate2? identity;
    record Row(string Address, string Code, string State, bool Trusted)
    {
        public string ShortCode => Trusted ? Code[..8] + "…" : "Non vérifiée";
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
            network.RequestFolder = AskFolder;
            network.Receiving = ReceiveStatus;
            network.Received = (peer,parcel,result) => Dispatcher.InvokeAsync(() => Record("Réception",peer,parcel,result));
            Toggle.Content = "Désactiver";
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
        Nodes.ItemsSource = null;
        Toggle.Content = "Activer le réseau";
        PairPanel.IsEnabled = false;
        Address.Clear();
        RemoteCode.Clear();
        MyCode.Text = "Réseau désactivé";
        NetworkState.Text = "Détection et écoute arrêtées.";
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
                var selected = Nodes.SelectedItem as Row;
                var rows = current.Peers.Select(p => new Row(p.Address,p.Code,
                    online.Contains(p.Code) ? "En ligne · TLS" : "Hors ligne ou non validé",true))
                    .Concat(current.Discovered().Select(p => new Row(p.Address,p.Code,"Détecté · à associer",false))).ToList();
                Nodes.ItemsSource = rows;
                Nodes.SelectedItem = rows.Find(r => r.Code == selected?.Code);
                NetworkState.Text = current.DiscoveryError == null
                    ? $"{online.Count} en ligne · {rows.Count} poste(s) visible(s) · TCP et UDP {PeerNetwork.Port}"
                    : "Découverte indisponible. Ajout manuel possible. " + current.DiscoveryError;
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
            NetworkState.Text = "Identité enregistrée. Validez aussi sur le poste distant.";
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    void Revoke(object sender, RoutedEventArgs e)
    {
        if (network == null || Nodes.SelectedItem is not Row { Trusted: true } row) return;
        if (MessageBox.Show(this,$"Révoquer {row.Address} ?","LinkShare",MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try { network.Forget(row.Code); Nodes.ItemsSource = null; }
        catch (Exception ex) { Info(ex.Message); }
    }
}
