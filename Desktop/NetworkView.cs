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
    record Row(string Address, string Code, Presence Result, bool Trusted)
    {
        public string State => StatusOf(Result);
        public string ShortCode => Code[..8]+"…"+Code[^4..];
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
            CopyIdentity.IsEnabled=true;
            UpdatePairAction();
            _ = MonitorPeers(network);
        }
        catch (Exception ex) { StopNetwork(); Info(ex.Message); }
    }

    void StopNetwork()
    {
        if (network!=null && refresh?.CurrentCount==0) refresh.Release();
        refresh=null;
        network?.Dispose();
        network = null;
        available.Clear();
        ++revision;
        checks.Clear();
        Nodes.ItemsSource = null;
        PairNote.Text="";
        CopyIdentity.IsEnabled=false;
        RevokeButton.IsEnabled=false;
        Toggle.Content = Ui.Pick("Activer le réseau", "Enable networking");
        PairPanel.IsEnabled = false;
        Address.Clear();
        RemoteCode.Clear();
        MyCode.Text = Ui.Pick("Réseau désactivé", "Networking disabled");
        NetworkState.Text = Ui.Pick("Détection et écoute arrêtées.", "Discovery and listening stopped.");
    }

    readonly Dictionary<Peer,Presence> checks=new();
    int revision;
    bool reloading;
    SemaphoreSlim? refresh;

    static string StatusOf(Presence result) => result switch {
        Presence.Online=>Ui.Pick("En ligne · TLS","Online · TLS"),
        Presence.Checking=>Ui.Pick("Vérification…","Checking…"),
        Presence.Unpaired=>Ui.Pick("Détecté · à associer","Discovered · pair to connect"),
        Presence.Dns=>Ui.Pick("Nom DNS introuvable","DNS name not found"),
        Presence.Refused=>Ui.Pick("Connexion refusée","Connection refused"),
        Presence.Timeout=>Ui.Pick("Délai dépassé","Timed out"),
        Presence.WrongIdentity=>Ui.Pick("Code différent","Identity mismatch"),
        Presence.Expired=>Ui.Pick("Certificat hors validité","Certificate date invalid"),
        Presence.Credentials=>Ui.Pick("Identité TLS indisponible","TLS credentials unavailable"),
        Presence.Handshake=>Ui.Pick("TLS non confirmé","TLS not confirmed"),
        Presence.Protocol=>Ui.Pick("Réponse inattendue","Unexpected response"),
        _=>Ui.Pick("Poste inaccessible","Unreachable")
    };

    static string Tip(Presence result) => result switch {
        Presence.Unpaired=>Ui.Pick("Comparez le code complet avec Mon identité sur l’autre poste avant de confirmer.","Compare the full code with My identity on the other computer before confirming."),
        Presence.Online=>Ui.Pick("Identités validées. Le poste est prêt pour l’envoi direct.","Identities verified. Ready for direct transfer."),
        Presence.Dns=>Ui.Pick("Vérifiez le nom ou utilisez l’adresse IP du poste distant.","Check the name or use the remote IP address."),
        Presence.Refused=>Ui.Pick("Activez Réseau dans LinkShare sur le poste distant et vérifiez son adresse.","Enable networking in LinkShare on the remote computer and check its address."),
        Presence.WrongIdentity=>Ui.Pick("Le certificat reçu ne correspond pas au code enregistré. Vérifiez le client et les deux codes avant toute révocation.","The certificate does not match the saved code. Check the client and both codes before revoking."),
        Presence.Expired=>Ui.Pick("Vérifiez les horloges et la validité des certificats des deux postes.","Check both clocks and certificate dates."),
        Presence.Handshake=>Ui.Pick("La connexion TCP a abouti. Vérifiez que l’autre poste a associé votre code dans le bon profil client.","TCP connected. Check that the other computer paired your code in the correct client profile."),
        Presence.Protocol=>Ui.Pick("Vérifiez que les deux postes utilisent une version compatible de LinkShare.","Check that both computers use compatible LinkShare versions."),
        Presence.Credentials=>Ui.Pick("Windows ne peut pas utiliser l’identité TLS locale (0x8009030E). Rouvrez LinkShare dans votre session habituelle.","Windows cannot use the local TLS identity (0x8009030E). Reopen LinkShare in your usual Windows session."),
        Presence.Checking=>Ui.Pick("Vérification de la connexion…","Checking the connection…"),
        _=>Ui.Pick("Vérifiez l’adresse, la liaison réseau et les autorisations TCP 47826 sur les deux postes.","Check the address, connectivity and TCP 47826 permissions on both computers.")
    };

    void RenderPeers(PeerNetwork current,bool force=false)
    {
        var rows=current.Peers.Select(p=>new Row(p.Address,p.Code,checks.GetValueOrDefault(p,Presence.Checking),true))
            .Concat(current.Discovered().Select(p=>new Row(p.Address,p.Code,Presence.Unpaired,false)))
            .OrderByDescending(r=>r.Trusted).ThenBy(r=>r.Address).ThenBy(r=>r.Code).ToList();
        DisplayRows(rows,force);
        int count=rows.Count(r=>r.Result==Presence.Online);
        NetworkState.Text=Ui.Pick($"{count} en ligne · {rows.Count(r=>r.Trusted)} enregistré(s) · {rows.Count(r=>!r.Trusted)} détecté(s)",
            $"{count} online · {rows.Count(r=>r.Trusted)} saved · {rows.Count(r=>!r.Trusted)} discovered")+
            (current.DiscoveryError==null ? "   /   TCP + UDP 47826" : Ui.Pick(" · Détection indisponible, ajout manuel possible."," · Discovery unavailable, manual pairing available."));
    }

    void DisplayRows(List<Row> rows,bool force=false)
    {
        if (!force && Nodes.ItemsSource is List<Row> previous && previous.SequenceEqual(rows)) return;
        var selected=Nodes.SelectedItem as Row;
        reloading=true;
        try
        {
            Nodes.ItemsSource=rows;
            Nodes.SelectedItem=rows.Find(r=>r.Code==selected?.Code && r.Address==selected.Address);
        }
        finally { reloading=false; }
        UpdatePairAction();
    }

    async Task MonitorPeers(PeerNetwork current)
    {
        using var wake=new SemaphoreSlim(0,1);
        refresh=wake;
        while (network==current)
        {
            int version=revision;
            try
            {
                RenderPeers(current);
                var results=new System.Collections.Concurrent.ConcurrentDictionary<Peer,Presence>();
                await Parallel.ForEachAsync(current.Peers,new ParallelOptions {MaxDegreeOfParallelism=6},
                    async (p,_)=>results[p]=await current.CheckPresence(p));
                if (network!=current) return;
                if (version==revision)
                {
                    checks.Clear();
                    foreach (var pair in results) checks.Add(pair.Key,pair.Value);
                    var online=checks.Where(x=>x.Value==Presence.Online).Select(x=>x.Key.Code).ToHashSet();
                    bool changed=!available.SetEquals(online);
                    available=online;
                    if (changed && Nav.SelectedIndex==7) ShowTargets();
                    DispatchDrives(current);
                    RenderPeers(current);
                }
            }
            catch(Exception ex) { if (network==current) NetworkState.Text=ex.Message; }
            await wake.WaitAsync(5000);
        }
    }

    void RefreshAfterChange(PeerNetwork current,string code)
    {
        ++revision;
        available.Remove(code);
        foreach (var key in checks.Keys.Where(p=>p.Code==code).ToArray()) checks.Remove(key);
        RenderPeers(current,true);
        if (refresh?.CurrentCount==0) refresh.Release();
    }

    void CopyCode(object sender,RoutedEventArgs e)
    {
        if (network==null) return;
        try
        {
            Clipboard.SetText(network.Code);
            PairNote.Text=Ui.Pick("Mon identité copiée. Sur l’autre poste, collez-la dans Code du poste distant.","Identity copied. Paste it into Remote computer code on the other computer.");
        }
        catch (Exception ex) { PairNote.Text=ex.Message; }
    }

    void ClearPair(object sender,RoutedEventArgs e)
    {
        Nodes.SelectedItem=null;
        Address.Clear();
        RemoteCode.Clear();
        PairNote.Text="";
        UpdatePairAction();
        Address.Focus();
    }

    void SelectPeer(object sender,RoutedEventArgs e)
    {
        if (reloading) return;
        if (Nodes.SelectedItem is Row r)
        {
            Address.Text=r.Address;
            RemoteCode.Text=r.Code;
        }
        UpdatePairAction();
    }

    void PairEdited(object sender,RoutedEventArgs e) => UpdatePairAction();

    void UpdatePairAction()
    {
        if (PairNote==null || RevokeButton==null) return;
        var row=Nodes.SelectedItem as Row;
        bool match=row!=null && row.Address==Address.Text.Trim() && row.Code==PeerNetwork.Normalize(RemoteCode.Text);
        PairButton.Content=match && row!.Trusted ? Ui.Pick("Tester","Test") : Ui.Pick("Associer","Pair");
        PairButton.IsEnabled=!string.IsNullOrWhiteSpace(Address.Text) && !string.IsNullOrWhiteSpace(RemoteCode.Text);
        RevokeButton.IsEnabled=match && row!.Trusted;
        PairNote.Text=match ? StatusOf(row!.Result)+" · "+Tip(row.Result) : "";
    }

    async void Pair(object sender,RoutedEventArgs e)
    {
        if (network is not { } current) return;
        try
        {
            var peer=current.ValidatePair(Address.Text,RemoteCode.Text);
            if (!current.Peers.Contains(peer))
            {
                if (!await Confirm(Ui.Pick(
                    $"Sur {peer.Address}, « Mon identité » affiche-t-elle exactement {peer.Code} ? Confirmez uniquement après comparaison. Faites ensuite l’inverse sur l’autre poste.",
                    $"Does My identity on {peer.Address} show exactly {peer.Code}? Only confirm after checking. Repeat on the other computer."))) return;
                if (current!=network) return;
                current.Trust(peer.Address,peer.Code);
            }
            RefreshAfterChange(current,peer.Code);
            Nodes.SelectedItem=Nodes.Items.OfType<Row>().First(r=>r.Code==peer.Code);
            Address.Text=peer.Address;
            RemoteCode.Text=peer.Code;
            UpdatePairAction();
        }
        catch(Exception ex) { PairNote.Text=ex.Message; }
    }

    async void Revoke(object sender,RoutedEventArgs e)
    {
        if (network is not { } current || Nodes.SelectedItem is not Row { Trusted: true } row) return;
        if (!await Confirm(Ui.Pick($"Révoquer {row.Address} ?", $"Revoke access for {row.Address}?")) || current!=network) return;
        try
        {
            current.Forget(row.Code);
            ClearPair(sender,e);
            RefreshAfterChange(current,row.Code);
            foreach (var job in driveQueue.Jobs.Where(j=>j.Target.Code==row.Code && j.Result.Status==DriveStatus.Pending).ToArray())
                driveQueue.Set(job.Id,new(DriveStatus.Canceled));
        }
        catch (Exception ex) { PairNote.Text=ex.Message; }
    }
}
