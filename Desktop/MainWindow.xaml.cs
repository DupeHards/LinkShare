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
    readonly string[] pages = ["Postes", "Clients et sites", "Partages locaux", "Copie SMB", "Réseau", "Envoi direct", "Historique"];
    record Group(string Client, string Site, int Count);
    Group? filter;
    bool busy;

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            var app = new Application();
            if (args is ["--shares"]) return app.Run(new ShareWindow());
            bool smoke = args.Contains("--smoke");
            string[] paths = args.FirstOrDefault() == "--send" ? args.Skip(1).ToArray() : [];
            using var instance = new Mutex(false,smoke ? null : Instance,out bool first);
            if (!smoke && !first) { Forward(paths); return 0; }
            var folder = smoke ? Directory.CreateTempSubdirectory().FullName :
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LinkShare");
            var window = new MainWindow(new Inventory(folder),folder);
            if (!smoke)
            {
                window.StartIntegration();
                if (paths.Length > 0) window.ShowSelection(paths);
                return app.Run(window);
            }
            foreach (int i in new[] { 0, 1, 3, 4, 5, 6 })
            {
                window.Nav.SelectedIndex = i;
                window.Measure(new Size(1100,740));
                window.Arrange(new Rect(0,0,1100,740));
                window.UpdateLayout();
            }
            var shares = new ShareWindow(true);
            shares.Measure(new Size(1080,760));
            shares.Arrange(new Rect(0,0,1080,760));
            shares.UpdateLayout();
            shares.Close();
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

    public MainWindow(Inventory data, string folder)
    {
        inventory = data;
        networkFolder = folder;
        history = new History(folder);
        Closed += (_,_) => StopNetwork();
        InitializeComponent();
        Computer.Text = Host.Text = Environment.MachineName;
        Queue.ItemsSource = queue;
        Shipping.ItemsSource = shipment;
        Nav.ItemsSource = pages;
        Nav.SelectedIndex = 0;
        Closing += (_, e) => { if (busy || sending || receiving) { e.Cancel = true; Info("Transfert en cours."); } };
    }

    void Info(string text) => MessageBox.Show(this, text, "LinkShare");

    void Manage(object sender,RoutedEventArgs e)
    {
        new ShareWindow { Owner=this }.ShowDialog();
        RefreshShares(sender,e);
    }

    void Navigate(object sender, RoutedEventArgs e)
    {
        int i = Nav.SelectedIndex;
        if (i < 0) return;
        FrameworkElement[] views = [Machines, Sites, Shares, Files, NetworkView, Direct, Journal];
        foreach (var view in views) view.Visibility = view == views[i] ? Visibility.Visible : Visibility.Collapsed;
        TitleLabel.Text = pages[i];
        ContextLabel.Text = i switch {
            0 when filter != null => filter.Client + "   /   " + filter.Site,
            0 or 1 => "INVENTAIRE LOCAL",
            2 => Environment.MachineName + "   /   LECTURE SEULE",
            4 => "LINKSHARE   /   CONNEXIONS",
            5 => "POSTES ASSOCIÉS   /   TLS",
            6 => "TRANSFERTS DIRECTS   /   500 DERNIÈRES OPÉRATIONS",
            _ => "COPIE DE FICHIERS" };
        if (i == 2) RefreshShares(sender, e);
        if (i == 5 && !sending) RefreshRecipients();
        if (i == 6) Records.ItemsSource = history.Recent();
        if (i < 2) Reload();
    }

    void Reload()
    {
        var all = inventory.All();
        var rows = all.Where(s => filter == null ||
            (Same(filter.Client,s.Client) && Same(filter.Site,s.Site))).ToList();
        Stations.ItemsSource = rows;
        CountLabel.Text = rows.Count == 0 ? "Aucun poste sur cette vue." : $"{rows.Count} poste(s)";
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

    void Remove(object sender, RoutedEventArgs e)
    {
        if (Stations.SelectedItem is not Station s) { Info("Sélectionnez un poste."); return; }
        if (MessageBox.Show(this, $"Retirer {s.Host} de {s.Client} / {s.Site} ?", "LinkShare",
            MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try { inventory.Remove(s); Reload(); }
        catch (Exception ex) { Info(ex.Message); }
    }

    void RefreshShares(object sender, RoutedEventArgs e)
    {
        try
        {
            var list = LocalShares.Read();
            ShareList.ItemsSource = list;
            ContextLabel.Text = $"{Environment.MachineName}   /   {list.Count} partage(s) en lecture seule dans LinkShare";
        }
        catch (Exception ex) { ShareList.ItemsSource = null; Info(ex.Message); }
    }

    void CopyShare(object sender, RoutedEventArgs e)
    {
        try { if (ShareList.SelectedItem is LocalShares.Share s) Clipboard.SetText(s.Network); }
        catch (Exception ex) { Info(ex.Message); }
    }

    void Enqueue(IEnumerable<string> paths)
    {
        foreach (var path in paths)
            if (File.Exists(path) && !queue.Contains(path,StringComparer.OrdinalIgnoreCase)) queue.Add(path);
        Status.Text = $"{queue.Count} fichier(s) sélectionné(s)";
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
        { Info("Sélectionnez des fichiers et un chemin absolu."); return; }
        busy = true;
        Nav.IsEnabled = Files.IsEnabled = false;
        int ok = 0;
        var errors = new List<string>();
        try
        {
            foreach (var path in queue)
            {
                Status.Text = $"Copie de {Path.GetFileName(path)}";
                try { await Task.Run(() => Transfer.CopyAsync(path, folder)); ok++; }
                catch (Exception ex) { errors.Add(Path.GetFileName(path) + " — " + ex.Message); }
            }
            Status.Text = $"{ok} / {queue.Count} fichier(s) copié(s)\n" + string.Join("\n",errors);
        }
        finally { Nav.IsEnabled = Files.IsEnabled = true; busy = false; }
    }
}
