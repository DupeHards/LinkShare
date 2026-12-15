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
        QueuePreview.Visibility = QueuePreview.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        UpdatePreview();
    }

    void UpdatePreview()
    {
        if (backlog.Count == 0) { QueuePreview.Text = Ui.Pick("Aucun lot en attente.", "No queued batches."); return; }
        var jobs = backlog.Take(10).Select((job,i) =>
            Ui.Pick($"{i+1}. {Path.GetFileName(job.Paths[0])} ({job.Paths.Length} élément(s)) → ", $"{i+1}. {Path.GetFileName(job.Paths[0])} ({job.Paths.Length} items) → ") +
            string.Join(", ",job.Peers.Select(p => p.Address)));
        QueuePreview.Text = string.Join(Environment.NewLine,jobs) + (backlog.Count > 10 ? "\n…" : "");
    }

    void Record(string direction,Peer peer,Parcel parcel,string status)
    {
        try
        {
            history.Add(direction,peer,parcel,status);
            if (Nav.SelectedIndex == 6) ShowHistory();
            Notify(direction+" · "+peer.Address,status);
        }
        catch (Exception ex) { Incoming.Text = ex.Message; }
    }

    async void Purge(object sender,RoutedEventArgs e)
    {
        if (network != null) { Info(Ui.Pick("Désactivez le réseau avant de purger les reprises.", "Disable networking before clearing the resume cache.")); return; }
        if (!await Confirm(Ui.Pick("Supprimer les données des réceptions incomplètes ?", "Delete data from incomplete transfers?"))) return;
        try
        {
            string dir = Path.Combine(networkFolder,"reprises");
            if (Directory.Exists(dir)) foreach (string file in Directory.GetFiles(dir,"*.part")) File.Delete(file);
            Info(Ui.Pick("Cache des reprises vidé.", "Resume cache cleared."));
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    bool UpdateRate()
    {
        if (!int.TryParse(Rate.Text,out int speed) || speed < 0 || speed > 1000000)
        { Info(Ui.Pick("Choisissez entre 0 et 1 000 000 Kio/s. 0 désactive la limite.", "Choose 0 to 1,000,000 KiB/s. Use 0 for unlimited.")); return false; }
        if (network != null) network.Traffic.KiB = speed;
        return true;
    }

    void ApplyRate(object sender,RoutedEventArgs e)
    {
        if (UpdateRate()) Summary.Text = Rate.Text == "0" ? Ui.Pick("Débit non limité", "Unlimited bandwidth") : Ui.Pick("Limite appliquée · ", "Limit applied · ")+Rate.Text+Ui.Pick(" Kio/s", " KiB/s");
    }

    void Pause(object sender,RoutedEventArgs e)
    {
        if (network == null) return;
        network.Traffic.Paused = !network.Traffic.Paused;
        PauseButton.Content = network.Traffic.Paused ? Ui.Pick("Reprendre", "Resume") : Ui.Pick("Pause", "Pause");
    }

    void RefreshRecipients()
    {
        Recipients.ItemsSource = network?.Peers;
        Summary.Text = network == null ? Ui.Pick("Activez la vue Réseau puis associez vos postes.", "Enable networking and pair your computers.")
            : network.Peers.Length == 0 ? Ui.Pick("Associez un poste dans Réseau.", "Pair a computer on the Network page.")
            : Ui.Pick("Chaque destinataire devra accepter la réception.", "Each recipient must accept the transfer.");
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
        { Info(Ui.Pick("Activez le réseau, ajoutez des fichiers ou dossiers et cochez les destinataires.", "Enable networking, add files or folders and select recipients.")); return; }
        if (!UpdateRate()) return;
        backlog.Enqueue((shipment.ToArray(),peers));
        shipment.Clear();
        UpdatePreview(); Pending.Content = Ui.Pick($"{backlog.Count} en attente", $"{backlog.Count} queued");
        if (sending) return;
        sending = true;
        LockNetwork();
        PauseButton.IsEnabled = true;
        SendButton.Content = Ui.Pick("Ajouter à la file", "Add to queue");
        try
        {
            while (backlog.Count > 0)
            {
                if (service.Traffic.Paused) { await Task.Delay(250); continue; }
                var job = backlog.Dequeue();
                UpdatePreview(); Pending.Content = Ui.Pick($"{backlog.Count} en attente", $"{backlog.Count} queued");
                await ProcessBatch(service,job.Paths,job.Peers);
            }
        }
        finally
        {
            sending = service.Traffic.Paused = false;
            PauseButton.IsEnabled = false;
            PauseButton.Content = Ui.Pick("Pause", "Pause");
            SendButton.Content = Ui.Pick("Envoyer", "Send");
            LockNetwork();
        }
    }

    async Task ProcessBatch(PeerNetwork service,string[] roots,Peer[] peers)
    {
        var states = new ObservableCollection<string>(peers.Select(p => p.Address + Ui.Pick(" · En attente", " · Waiting")));
        Results.ItemsSource = states;
        try
        {
            Summary.Text = Ui.Pick("Préparation et calcul des empreintes SHA-256…", "Preparing and calculating SHA-256 hashes…");
            var parcel = await Task.Run(() => Parcel.Prepare(roots));
            Summary.Text = Ui.Pick($"{parcel.Items.Count} éléments · {parcel.Total:N0} octets", $"{parcel.Items.Count} items · {parcel.Total:N0} bytes");
            int success = 0;
            await Parallel.ForEachAsync(Enumerable.Range(0,peers.Length),
                new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (i,_) =>
            {
                var peer = peers[i];
                void Report(string message) => Dispatcher.InvokeAsync(() => states[i] = peer.Address+" · "+message);
                string result = Ui.Pick("Reçu et vérifié", "Received and verified");
                try
                {
                    Report(Ui.Pick("Connexion…", "Connecting…"));
                    await service.Send(peer,parcel,Report);
                    Interlocked.Increment(ref success);
                }
                catch (OperationCanceledException) { Report(result = Ui.Pick("Délai dépassé", "Timed out")); }
                catch (Exception ex) { Report(result = ex.Message); }
                await Dispatcher.InvokeAsync(() => Record(Ui.Pick("Envoi", "Sent"),peer,parcel,result));
            });
            Summary.Text = Ui.Pick($"{success} / {peers.Length} réception(s) confirmée(s)", $"{success} / {peers.Length} deliveries confirmed");
        }
        catch (Exception ex) { Summary.Text = ex.Message; Results.ItemsSource = null; }
    }

    Task<string?> AskFolder(Peer peer, Parcel parcel) => Dispatcher.InvokeAsync<Task<string?>>(async () =>
    {
        Notify(Ui.Pick("Demande de transfert", "Transfer request"),peer.Address);
        string names = string.Join("\n",parcel.Items.Where(x => !x.Name.Contains('/')).Take(6).Select(x => x.Name));
        string question = Ui.Pick($"{peer.Address} ({peer.Code[..8]}) propose {parcel.Items.Count} éléments, {parcel.Total:N0} octets.\n\n{names}\n\nAccepter et choisir le dossier de réception ?", $"{peer.Address} ({peer.Code[..8]}) is offering {parcel.Items.Count} items, {parcel.Total:N0} bytes.\n\n{names}\n\nAccept and choose a destination folder?");
        if (!await Confirm(question,true)) return null;
        var dialog = new OpenFolderDialog { Title = Ui.Pick("Créer le dossier de réception dans…", "Create the receiving folder in…") };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }).Task.Unwrap();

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
