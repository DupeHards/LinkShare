using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using LinkShare.Core;
using Microsoft.Win32;

namespace LinkShare;

public partial class MainWindow : Window
{
    readonly Clients clients;
    readonly string rootFolder;
    readonly ObservableCollection<string> queue = [];
    string[] pages => [Ui.Pick("Équipements", "Equipment"), Ui.Pick("Clients et sites", "Clients and sites"), Ui.Pick("Partages locaux", "Local shares"), Ui.Pick("Copie SMB", "SMB copy"), Ui.Pick("Réseau", "Network"), Ui.Pick("Envoi direct", "Direct transfer"), Ui.Pick("Historique", "History"), Ui.Pick("Lecteurs réseau","Network drives"), Ui.Pick("Service Windows","Windows service"), Ui.Pick("Serveur central","Central server"), Ui.Pick("Mises à jour","Updates")];
    record Group(string Site, int Count);
    bool busy;

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            var app = new Application();

            bool smoke = args.Contains("--smoke");
            string[] paths = args.FirstOrDefault() == "--send" ? args.Skip(1).ToArray() : [];
            using var instance = new Mutex(false,smoke ? null : Instance,out bool first);
            if (!smoke && !first) { Forward(paths); return 0; }
            var folder = smoke ? Directory.CreateTempSubdirectory().FullName :
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LinkShare");
            Ui.Load(folder);
            SetLabels();
            var window = new MainWindow(new Inventory(folder),folder,smoke);
            if (args is ["--shares"]) window.Nav.SelectedIndex = 2;
            if (!smoke)
            {
                window.StartIntegration();
                if (paths.Length > 0) window.ShowSelection(paths);
                return app.Run(window);
            }
            foreach (string code in new[]{"fr","en","auto"})
            {
                window.SetLanguage(code);
                if (Ui.ReadPreference(folder) != code || (code != "auto" && Ui.English != (code == "en")))
                    throw new Exception("Language persistence failed");
                var response = window.Confirm("Test");
                if (window.Workspace.IsEnabled || window.ConfirmBar.Visibility != Visibility.Visible)
                    throw new Exception("Inline confirmation unavailable");
                window.Answer(window.Reject,new RoutedEventArgs());
                if (!response.IsCompletedSuccessfully || response.Result || !window.Workspace.IsEnabled)
                    throw new Exception("Inline cancel failed");
                if ((string)window.SendButton.Content != Ui.Pick("Envoyer","Send") ||
                    (string)window.Nav.Items[2] != Ui.Pick("Partages locaux","Local shares"))
                    throw new Exception("Language switch failed");
                foreach (var size in new[] { new Size(1040,680), new Size(1165,782) })
                foreach (int i in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 })
                {
                    window.Nav.SelectedIndex = i;
                    var content = (FrameworkElement)window.Content;
                    content.Measure(size);
                    content.Arrange(new Rect(size));
                    content.UpdateLayout();
                    if (i==4)
                    {
                        var row=new Row("192.0.2.3","0123456789ABCDEF0123456789ABCDEF",Presence.Handshake,true);
                        window.PairPanel.IsEnabled=true;
                        window.DisplayRows([row]);
                        window.Nodes.SelectedIndex=0;
                        content.UpdateLayout();
                        if (window.Address.Text!=row.Address || window.RemoteCode.Text!=row.Code ||
                            (string)window.PairButton.Content!=Ui.Pick("Tester","Test") ||
                            window.Nodes.ActualHeight<75 || !window.RevokeButton.IsEnabled)
                            throw new Exception("Saved peer selection");
                        window.RemoteCode.Text="1234";
                        window.DisplayRows([row with {Result=Presence.Online}]);
                        if (window.RemoteCode.Text!="1234" || window.RevokeButton.IsEnabled)
                            throw new Exception("Refresh overwrote edits");
                        window.ClearPair(window,new RoutedEventArgs());
                        window.DisplayRows([row with {Trusted=false,Result=Presence.Unpaired}]);
                        window.Nodes.SelectedIndex=0;
                        if (window.Address.Text!=row.Address || window.RemoteCode.Text!=row.Code ||
                            (string)window.PairButton.Content!=Ui.Pick("Associer","Pair") || window.RevokeButton.IsEnabled)
                            throw new Exception("Discovered peer selection");
                        window.ClearPair(window,new RoutedEventArgs());
                        window.DisplayRows([]);
                        window.PairPanel.IsEnabled=false;
                    }
                    if (i==10 && (window.Updates.Visibility!=Visibility.Visible || (string)window.VerifyButton.Content!=Ui.Pick("Vérifier le fichier","Verify file")))
                        throw new Exception("Updates localization");
                    if (i == 9 && (window.Center.Visibility != Visibility.Visible || (string)window.ConnectCenter.Content != Ui.Pick("Actualiser","Refresh")))
                        throw new Exception("Central page localization failed");
                    if (i==9)
                    {
                        var now=DateTimeOffset.UtcNow;
                        Node node=new("PC",now,now.AddDays(1),new("0.9",10,8,"Running"));
                        window.RenderCenter(new("admin",[node],new(),[],[]));
                        content.UpdateLayout();
                        if (window.CenterAdmin.Visibility!=Visibility.Visible ||
                            window.Fleet.Items.Count!=1) throw new Exception("Admin dashboard");
                        window.RenderCenter(new("reader",[node]));
                        if (window.CenterAdmin.Visibility!=Visibility.Collapsed) throw new Exception("Reader dashboard");
                    }
                    if (i == 8 && (window.ServiceView.Visibility != Visibility.Visible || (string)window.AgentStart.Content != Ui.Pick("Démarrer","Start")))
                        throw new Exception("Service page localization failed");
                    if (i == 7)
                    {
                        var targetPosition = window.TargetHeading.TranslatePoint(new Point(),window.Drives);
                        var second = window.MappingHeading.TranslatePoint(new Point(),window.Drives);
                        if (targetPosition.X + window.TargetHeading.ActualWidth > second.X || second.X == 0)
                            throw new Exception($"Overlapping drive headings {targetPosition.X} {window.TargetHeading.ActualWidth} {second.X}");
                    }
                    if (i == 7 && (window.Drives.Visibility != Visibility.Visible ||
                        (string)window.Remember.Content != Ui.Pick("Reconnecter à l’ouverture de session","Reconnect at sign-in")))
                        throw new Exception("Drive page localization failed");
                    if (i == 2 && (!window.Shares.IsEnabled || window.Shares.Visibility != Visibility.Visible ||
                        (string)window.Shares.CreateShare.Content != Ui.Pick("Créer le partage","Create share")))
                        throw new Exception("Share panel localization failed");
                }
            }
            window.Close();
            Directory.Delete(folder, true);
            return 0;
        }
        catch (Exception e)
        {
            if (args.Contains("--smoke")) Console.Error.WriteLine(e);
            else MessageBox.Show(e.Message, "LinkShare");
            return 1;
        }
    }

    readonly bool testing;
    public MainWindow(Inventory data, string folder, bool smoke)
    {
        testing = smoke;
        rootFolder = folder;
        clients = new Clients(folder,data);
        networkFolder = clients.Folder(clients.Active);
        history = new History(networkFolder);
        driveQueue = new DriveQueue(networkFolder);
        Closed += (_,_) => { decision?.TrySetResult(false); StopNetwork(); };
        InitializeComponent();
        Shares.SetFolder(networkFolder);
        Computer.Text = Environment.MachineName;
        UpdateClientBadge();
        Queue.ItemsSource = queue;
        Shipping.ItemsSource = shipment;
        CheckLanguage();
        Nav.ItemsSource = pages;
        Nav.SelectedIndex = 0;
        Closing += (_, e) => { if (busy || sending || receiving) { e.Cancel = true; Info(Ui.Pick("Transfert en cours.", "Transfer in progress.")); } };
    }

    void Info(string text) => Incoming.Text = text;

    void Navigate(object sender, RoutedEventArgs e)
    {
        int i = Nav.SelectedIndex;
        if (i < 0) return;
        FrameworkElement[] views = [Machines, Sites, Shares, Files, NetworkView, Direct, Journal, Drives, ServiceView, Center, Updates];
        foreach (var view in views) view.Visibility = view == views[i] ? Visibility.Visible : Visibility.Collapsed;
        TitleLabel.Text = pages[i];
        ContextLabel.Text = i switch {
            10 => "LINKSHARE   /   1.0.0",
            9 => "HTTPS   /   "+clients.Active.Name,
            8 => "LINKSHARE AGENT   /   "+clients.Active.Name,
            7 => Ui.Pick("DÉPLOIEMENT SMB   /   SESSION WINDOWS","SMB DEPLOYMENT   /   WINDOWS SESSION"),
            0 or 1 => Ui.Pick("CLIENT ACTIF   /   ", "ACTIVE CLIENT   /   ")+clients.Active.Name,
            2 => Ui.Pick("ADMINISTRATION SMB","SMB MANAGEMENT"),
            4 => Ui.Pick("LINKSHARE   /   CONNEXIONS", "LINKSHARE   /   CONNECTIONS"),
            5 => Ui.Pick("POSTES ASSOCIÉS   /   TLS", "PAIRED COMPUTERS   /   TLS"),
            6 => Ui.Pick("TRANSFERTS DIRECTS   /   500 DERNIÈRES OPÉRATIONS", "DIRECT TRANSFERS   /   LAST 500 EVENTS"),
            _ => Ui.Pick("COPIE DE FICHIERS", "FILE COPY") };
        if (i == 2 && !testing) Shares.Open();
        if (i == 5 && !sending) RefreshRecipients();
        if (i == 6) ShowHistory();
        if (i == 9) LoadCenter();
        if (i == 7) RefreshDrives(sender,e);
        if (i < 2) Reload();
    }

    void Enqueue(IEnumerable<string> paths)
    {
        foreach (var path in paths)
            if (File.Exists(path) && !queue.Contains(path,StringComparer.OrdinalIgnoreCase)) queue.Add(path);
        Status.Text = Ui.Pick($"{queue.Count} fichier(s) sélectionné(s)", $"{queue.Count} files selected");
    }

    void DropFiles(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) Enqueue(paths);
    }

    void Pick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true };
        if (dlg.ShowDialog(this) == true) Enqueue(dlg.FileNames);
    }

    void ClearFiles(object sender, RoutedEventArgs e) { queue.Clear(); Status.Clear(); }

    void Browse(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog();
        if (dlg.ShowDialog(this) == true) Folder.Text = dlg.FolderName;
    }

    CancellationTokenSource? copyStop;
    void StopCopy(object sender,RoutedEventArgs e) => copyStop?.Cancel();

    async void Send(object sender, RoutedEventArgs e)
    {
        string folder = Folder.Text.Trim();
        if (queue.Count == 0 || !Path.IsPathFullyQualified(folder))
        { Info(Ui.Pick("Sélectionnez des fichiers et un chemin absolu.", "Select files and an absolute path.")); return; }
        busy = true;
        using var cancel = new CancellationTokenSource();
        copyStop=cancel;
        CancelCopy.Visibility=Visibility.Visible;
        Nav.IsEnabled = Files.IsEnabled = false;
        int ok = 0;
        var errors = new List<string>();
        try
        {
            foreach (var path in queue)
            {
                Status.Text = Ui.Pick($"Copie de {Path.GetFileName(path)}", $"Copying {Path.GetFileName(path)}");
                try { await Task.Run(() => Transfer.CopyAsync(path, folder,cancel.Token)); ok++; }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    errors.Add(Ui.Pick("Copie annulée.","Copy cancelled."));
                    break;
                }
                catch (Exception ex) { errors.Add(Path.GetFileName(path) + " — " + ex.Message); }
            }
            Status.Text = Ui.Pick($"{ok} / {queue.Count} fichier(s) copié(s)\n", $"{ok} / {queue.Count} files copied\n") + string.Join("\n",errors);
        }
        finally
        {
            copyStop=null;
            CancelCopy.Visibility=Visibility.Collapsed;
            Nav.IsEnabled = Files.IsEnabled = true;
            busy = false;
        }
    }
}
