using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using LinkShare.Core;
using Microsoft.Win32;

namespace LinkShare;

public partial class MainWindow
{
    readonly ObservableCollection<string> shipment = [];
    bool sending, receiving;
    readonly History history;
    readonly Queue<(string[] Paths,Peer[] Peers)> backlog = new();

    void ViewQueue(object sender,RoutedEventArgs e)
    {
        if (backlog.Count == 0) { Info("Aucun lot en attente."); return; }
        var jobs = backlog.Take(10).Select((job,i) =>
            $"{i+1}. {Path.GetFileName(job.Paths[0])} ({job.Paths.Length} élément(s)) → " +
            string.Join(", ",job.Peers.Select(p => p.Address)));
        Info(string.Join(Environment.NewLine,jobs) + (backlog.Count > 10 ? "\n…" : ""));
    }

    void Record(string direction,Peer peer,Parcel parcel,string status)
    {
        try
        {
            history.Add(direction,peer,parcel,status);
            if (Nav.SelectedIndex == 6) Records.ItemsSource = history.Recent();
            Notify(direction+" · "+peer.Address,status);
        }
        catch (Exception ex) { Incoming.Text = ex.Message; }
    }

    void Purge(object sender,RoutedEventArgs e)
    {
        if (network != null) { Info("Désactivez le réseau avant de purger les reprises."); return; }
        if (MessageBox.Show(this,"Supprimer les données des réceptions incomplètes ?","LinkShare",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            string dir = Path.Combine(networkFolder,"reprises");
            if (Directory.Exists(dir)) foreach (string file in Directory.GetFiles(dir,"*.part")) File.Delete(file);
            Info("Cache des reprises vidé.");
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    bool UpdateRate()
    {
        if (!int.TryParse(Rate.Text,out int speed) || speed < 0 || speed > 1000000)
        { Info("Choisissez entre 0 et 1 000 000 Kio/s. 0 désactive la limite."); return false; }
        if (network != null) network.Traffic.KiB = speed;
        return true;
    }

    void ApplyRate(object sender,RoutedEventArgs e)
    {
        if (UpdateRate()) Summary.Text = Rate.Text == "0" ? "Débit non limité" : "Limite appliquée · "+Rate.Text+" Kio/s";
    }

    void Pause(object sender,RoutedEventArgs e)
    {
        if (network == null) return;
        network.Traffic.Paused = !network.Traffic.Paused;
        PauseButton.Content = network.Traffic.Paused ? "Reprendre" : "Pause";
    }

    void RefreshRecipients()
    {
        Recipients.ItemsSource = network?.Peers;
        Summary.Text = network == null ? "Activez la vue Réseau puis associez vos postes."
            : network.Peers.Length == 0 ? "Associez un poste dans Réseau."
            : "Chaque destinataire devra accepter la réception.";
    }

    void AddPaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
            if (!shipment.Contains(path,StringComparer.OrdinalIgnoreCase)) shipment.Add(path);
    }

    void DropDirect(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) AddPaths(paths);
    }

    void AddFiles(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true };
        if (dialog.ShowDialog(this) == true) AddPaths(dialog.FileNames);
    }

    void AddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Multiselect = true };
        if (dialog.ShowDialog(this) == true) AddPaths(dialog.FolderNames);
    }

    void EmptyShipment(object sender, RoutedEventArgs e)
    {
        shipment.Clear();
        if (!sending) Results.ItemsSource = null;
    }

    void LockNetwork() => Toggle.IsEnabled = !sending && !receiving;

    async void SendDirect(object sender, RoutedEventArgs e)
    {
        var service = network;
        var peers = Recipients.SelectedItems.Cast<Peer>().ToArray();
        if (service == null || peers.Length == 0 || shipment.Count == 0)
        { Info("Activez le réseau, ajoutez des fichiers ou dossiers et cochez les destinataires."); return; }
        if (!UpdateRate()) return;
        backlog.Enqueue((shipment.ToArray(),peers));
        shipment.Clear();
        Pending.Content = $"{backlog.Count} en attente";
        if (sending) return;
        sending = true;
        LockNetwork();
        PauseButton.IsEnabled = true;
        SendButton.Content = "Ajouter à la file";
        try
        {
            while (backlog.Count > 0)
            {
                if (service.Traffic.Paused) { await Task.Delay(250); continue; }
                var job = backlog.Dequeue();
                Pending.Content = $"{backlog.Count} en attente";
                await ProcessBatch(service,job.Paths,job.Peers);
            }
        }
        finally
        {
            sending = service.Traffic.Paused = false;
            PauseButton.IsEnabled = false;
            PauseButton.Content = "Pause";
            SendButton.Content = "Envoyer";
            LockNetwork();
        }
    }

    async Task ProcessBatch(PeerNetwork service,string[] roots,Peer[] peers)
    {
        var states = new ObservableCollection<string>(peers.Select(p => p.Address + " · En attente"));
        Results.ItemsSource = states;
        try
        {
            Summary.Text = "Préparation et calcul des empreintes SHA-256…";
            var parcel = await Task.Run(() => Parcel.Prepare(roots));
            Summary.Text = $"{parcel.Items.Count} éléments · {parcel.Total:N0} octets";
            int success = 0;
            await Parallel.ForEachAsync(Enumerable.Range(0,peers.Length),
                new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (i,_) =>
            {
                var peer = peers[i];
                void Report(string message) => Dispatcher.InvokeAsync(() => states[i] = peer.Address+" · "+message);
                string result = "Reçu et vérifié";
                try
                {
                    Report("Connexion…");
                    await service.Send(peer,parcel,Report);
                    Interlocked.Increment(ref success);
                }
                catch (OperationCanceledException) { Report(result = "Délai dépassé"); }
                catch (Exception ex) { Report(result = ex.Message); }
                await Dispatcher.InvokeAsync(() => Record("Envoi",peer,parcel,result));
            });
            Summary.Text = $"{success} / {peers.Length} réception(s) confirmée(s)";
        }
        catch (Exception ex) { Summary.Text = ex.Message; Results.ItemsSource = null; }
    }

    Task<string?> AskFolder(Peer peer, Parcel parcel) => Dispatcher.InvokeAsync<string?>(() =>
    {
        Notify("Demande de transfert",peer.Address);
        string names = string.Join("\n",parcel.Items.Where(x => !x.Name.Contains('/')).Take(6).Select(x => x.Name));
        string question = $"{peer.Address} ({peer.Code[..8]}) propose {parcel.Items.Count} éléments, {parcel.Total:N0} octets.\n\n{names}\n\nAccepter et choisir le dossier de réception ?";
        if (MessageBox.Show(this,question,"Réception LinkShare",MessageBoxButton.YesNo,
            MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes) return null;
        var dialog = new OpenFolderDialog { Title = "Créer le dossier de réception dans…" };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }).Task;

    void ReceiveStatus(string message,bool active)
    {
        Dispatcher.InvokeAsync(() =>
        {
            receiving = active;
            LockNetwork();
            Incoming.Text = message;
        });
    }
}
