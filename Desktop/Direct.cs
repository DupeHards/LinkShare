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
        Results.ItemsSource = null;
    }

    void LockNetwork() => Toggle.IsEnabled = !sending && !receiving;

    async void SendDirect(object sender, RoutedEventArgs e)
    {
        var service = network;
        var peers = Recipients.SelectedItems.Cast<Peer>().ToArray();
        if (service == null || peers.Length == 0 || shipment.Count == 0)
        { Info("Activez le réseau, ajoutez des fichiers ou dossiers et cochez les destinataires."); return; }
        sending = true;
        LockNetwork();
        DropArea.IsEnabled = Recipients.IsEnabled = SendButton.IsEnabled = false;
        var states = new ObservableCollection<string>(peers.Select(p => p.Address + " · En attente"));
        Results.ItemsSource = states;
        try
        {
            Summary.Text = "Préparation et calcul des empreintes SHA-256…";
            var roots = shipment.ToArray();
            var parcel = await Task.Run(() => Parcel.Prepare(roots));
            Summary.Text = $"{parcel.Items.Count} éléments · {parcel.Total:N0} octets";
            int success = 0;
            await Parallel.ForEachAsync(Enumerable.Range(0,peers.Length),
                new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (i,_) =>
            {
                var peer = peers[i];
                void Report(string message) => Dispatcher.InvokeAsync(() => states[i] = peer.Address+" · "+message);
                try
                {
                    Report("Connexion…");
                    await service.Send(peer,parcel,Report);
                    Interlocked.Increment(ref success);
                }
                catch (OperationCanceledException) { Report("Délai dépassé"); }
                catch (Exception ex) { Report(ex.Message); }
            });
            Summary.Text = $"{success} / {peers.Length} réception(s) confirmée(s)";
        }
        catch (Exception ex) { Summary.Text = ex.Message; Results.ItemsSource = null; }
        finally
        {
            sending = false;
            LockNetwork();
            DropArea.IsEnabled = Recipients.IsEnabled = SendButton.IsEnabled = true;
        }
    }

    Task<string?> AskFolder(Peer peer, Parcel parcel) => Dispatcher.InvokeAsync<string?>(() =>
    {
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
