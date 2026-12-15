using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using LinkShare.Core;
using Microsoft.Win32;

namespace LinkShare;

public partial class MainWindow : Window
{
    readonly Inventory inventory;
    readonly ObservableCollection<string> queue = [];
    string[] pages => [Ui.Pick("Postes", "Computers"), Ui.Pick("Clients et sites", "Clients and sites"), Ui.Pick("Partages locaux", "Local shares"), Ui.Pick("Copie SMB", "SMB copy"), Ui.Pick("Réseau", "Network"), Ui.Pick("Envoi direct", "Direct transfer"), Ui.Pick("Historique", "History"), Ui.Pick("Lecteurs réseau","Network drives")];
    record Group(string Client, string Site, int Count);
    Group? filter;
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
                foreach (int i in new[] { 0, 1, 2, 3, 4, 5, 6, 7 })
                {
                    window.Nav.SelectedIndex = i;
                    window.Measure(new Size(1100,740));
                    window.Arrange(new Rect(0,0,1100,740));
                    window.UpdateLayout();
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
        inventory = data;
        networkFolder = folder;
        history = new History(folder);
        driveQueue = new DriveQueue(folder);
        Closed += (_,_) => { decision?.TrySetResult(false); StopNetwork(); };
        InitializeComponent();
        Computer.Text = Host.Text = Environment.MachineName;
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
        FrameworkElement[] views = [Machines, Sites, Shares, Files, NetworkView, Direct, Journal, Drives];
        foreach (var view in views) view.Visibility = view == views[i] ? Visibility.Visible : Visibility.Collapsed;
        TitleLabel.Text = pages[i];
        ContextLabel.Text = i switch {
            7 => Ui.Pick("DÉPLOIEMENT SMB   /   SESSION WINDOWS","SMB DEPLOYMENT   /   WINDOWS SESSION"),
            0 when filter != null => filter.Client + "   /   " + filter.Site,
            0 or 1 => Ui.Pick("INVENTAIRE LOCAL", "LOCAL INVENTORY"),
            2 => Ui.Pick("ADMINISTRATION SMB","SMB MANAGEMENT"),
            4 => Ui.Pick("LINKSHARE   /   CONNEXIONS", "LINKSHARE   /   CONNECTIONS"),
            5 => Ui.Pick("POSTES ASSOCIÉS   /   TLS", "PAIRED COMPUTERS   /   TLS"),
            6 => Ui.Pick("TRANSFERTS DIRECTS   /   500 DERNIÈRES OPÉRATIONS", "DIRECT TRANSFERS   /   LAST 500 EVENTS"),
            _ => Ui.Pick("COPIE DE FICHIERS", "FILE COPY") };
        if (i == 2 && !testing) Shares.Open();
        if (i == 5 && !sending) RefreshRecipients();
        if (i == 6) ShowHistory();
        if (i == 7) RefreshDrives(sender,e);
        if (i < 2) Reload();
    }

    void Reload()
    {
        var all = inventory.All();
        var rows = all.Where(s => filter == null ||
            (Same(filter.Client,s.Client) && Same(filter.Site,s.Site))).ToList();
        Stations.ItemsSource = rows;
        CountLabel.Text = rows.Count == 0 ? Ui.Pick("Aucun poste sur cette vue.", "No computers in this view.") : Ui.Pick($"{rows.Count} poste(s)", $"{rows.Count} computers");
        Groups.ItemsSource = all.GroupBy(s => (s.Client.ToUpperInvariant(),s.Site.ToUpperInvariant()))
            .Select(g => new Group(g.First().Client,g.First().Site,g.Count())).ToList();
    }

    static bool Same(string a, string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);

    void SelectGroup(Group? group)
    {
        filter = group;
        Client.Text = group?.Client ?? "";
        Site.Text = group?.Site ?? "";
        Nav.SelectedIndex = 0;
        Navigate(this, new RoutedEventArgs());
    }

    void Reset(object sender, RoutedEventArgs e) => SelectGroup(null);
    void Choose(object sender, RoutedEventArgs e)
    {
        if (Groups.SelectedItem is Group group) SelectGroup(group);
    }

    void Add(object sender, RoutedEventArgs e)
    {
        try
        {
            var s = new Station(Client.Text.Trim(), Site.Text.Trim(), Host.Text.Trim());
            inventory.Add(s);
            SelectGroup(new(s.Client, s.Site, 1));
            Host.Clear();
        }
        catch (Exception ex) { Info(ex.Message); }
    }

    async void Remove(object sender, RoutedEventArgs e)
    {
        if (Stations.SelectedItem is not Station s) { Info(Ui.Pick("Sélectionnez un poste.", "Select a computer.")); return; }
        if (!await Confirm(Ui.Pick($"Retirer {s.Host} de {s.Client} / {s.Site} ?", $"Remove {s.Host} from {s.Client} / {s.Site}?"))) return;
        try { inventory.Remove(s); Reload(); }
        catch (Exception ex) { Info(ex.Message); }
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

    async void Send(object sender, RoutedEventArgs e)
    {
        string folder = Folder.Text.Trim();
        if (queue.Count == 0 || !Path.IsPathFullyQualified(folder))
        { Info(Ui.Pick("Sélectionnez des fichiers et un chemin absolu.", "Select files and an absolute path.")); return; }
        busy = true;
        Nav.IsEnabled = Files.IsEnabled = false;
        int ok = 0;
        var errors = new List<string>();
        try
        {
            foreach (var path in queue)
            {
                Status.Text = Ui.Pick($"Copie de {Path.GetFileName(path)}", $"Copying {Path.GetFileName(path)}");
                try { await Task.Run(() => Transfer.CopyAsync(path, folder)); ok++; }
                catch (Exception ex) { errors.Add(Path.GetFileName(path) + " — " + ex.Message); }
            }
            Status.Text = Ui.Pick($"{ok} / {queue.Count} fichier(s) copié(s)\n", $"{ok} / {queue.Count} files copied\n") + string.Join("\n",errors);
        }
        finally { Nav.IsEnabled = Files.IsEnabled = true; busy = false; }
    }
}
