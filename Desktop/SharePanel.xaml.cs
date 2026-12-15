using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using LinkShare.Core;
using Microsoft.Win32;

namespace LinkShare;

public partial class SharePanel : System.Windows.Controls.UserControl
{
    string storage = "";
    public void SetFolder(string folder)
    {
        storage = Path.Combine(folder,"SMB");
        New(this,new RoutedEventArgs());
        Names.ItemsSource = null;
    }
    string Catalog => Path.Combine(storage,"catalogue.json");
    ShareSnapshot? selected;
    Permission LevelValue => (Permission)Level.SelectedIndex;
    string backup = "";

    public SharePanel()
    {
        InitializeComponent();
        Localize();
        Mode(false);
    }

    void SetHint(bool existing)
    {
        Hint.Text = existing ? Ui.Pick("Chaque action remplace uniquement les autorisations explicites accordées à ce compte sur la couche choisie. Les refus et règles héritées sont conservés.", "Each action replaces explicit allow entries for this account on the selected layer. Deny entries and inherited rules are preserved.")
            : Ui.Pick("Le compte indiqué recevra seul les droits SMB initiaux. Les droits NTFS du dossier restent inchangés.", "Only this account will receive initial SMB access. Folder NTFS permissions stay unchanged.");
    }

    void Mode(bool existing)
    {
        ShareName.IsReadOnly = Folder.IsReadOnly = existing;
        PickPath.Visibility = CreateShare.Visibility = existing ? Visibility.Collapsed : Visibility.Visible;
        SaveDescription.Visibility = DeleteShare.Visibility = SetSmb.Visibility = SetNtfs.Visibility =
            Propagate.Visibility = Evaluate.Visibility = existing ? Visibility.Visible : Visibility.Collapsed;
        SetHint(existing);
        Resolved.Text = Report.Text = "";
        Propagate.IsChecked = false;
        Level.SelectedIndex = 0;
    }

    void Run(Action operation)
    {
        backup = "";
        try { operation(); }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            if (backup.Length > 0) Status.Text += Ui.Pick(" · Sauvegarde : "," · Backup: ")+backup;
        }
    }

    public void Open()
    {
        if (Names.ItemsSource == null) Reload();
    }

    void CopyShare(object sender,RoutedEventArgs e) => Run(() =>
    {
        var s = Current();
        Clipboard.SetText($@"\\{s.Host}\{s.Name}");
    });

    public void Localize()
    {
        using var id = WindowsIdentity.GetCurrent();
        bool admin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        Host.Text = Environment.MachineName+"   /   "+(admin ? Ui.Pick("ADMINISTRATEUR","ADMINISTRATOR") : Ui.Pick("SESSION WINDOWS","WINDOWS SESSION"));
        AdminHint.Text = admin ? "" : Ui.Pick("Pour administrer les partages, relancez LinkShare en administrateur.","To manage shares, restart LinkShare as administrator.");
        SetHint(selected != null);
        if (selected is ShareSnapshot s) Report.Text = "SMB\n"+Rules(s.Smb)+"\n\nNTFS\n"+Rules(s.Ntfs);
        Status.Text = "";
    }

    string SelectedLevel => ((System.Windows.Controls.ListBoxItem)Level.SelectedItem).Content.ToString()!;

    void New(object sender,RoutedEventArgs e)
    {
        Names.SelectedIndex = -1;
        selected = null;
        ShareName.Text = Folder.Text = Description.Text = Principal.Text = "";
        Mode(false);
        Status.Text = Ui.Pick("Nouveau partage local", "New local share");
    }

    void Refresh(object sender,RoutedEventArgs e) => Reload();
    void Reload(string? name=null)
    {
        New(this,new RoutedEventArgs());
        Names.ItemsSource = null;
        try
        {
            string[] names = LocalShares.Read().Select(s => Path.GetFileName(s.Network)).Order().ToArray();
            Names.ItemsSource = names;
            int imported = File.Exists(Catalog) ? JsonSerializer.Deserialize<ShareSnapshot[]>(File.ReadAllText(Catalog))?.Length ?? 0 : 0;
            Status.Text = Ui.Pick($"{names.Length} partage(s) local(aux) · {imported} dans le dernier import", $"{names.Length} local shares · {imported} in the last import");
            if (name != null) Names.SelectedItem = name;
        }
        catch (Exception e) { Status.Text = Ui.Pick("Lecture impossible · ", "Cannot read · ")+e.Message; }
    }

    static string Rules(string sddl)
    {
        var acl = new RawSecurityDescriptor(sddl).DiscretionaryAcl;
        if (acl == null) return Ui.Pick("DACL absente · accès non restreint", "Missing DACL · unrestricted access");
        if (acl.Count == 0) return Ui.Pick("DACL vide · aucune autorisation", "Empty DACL · no permissions");
        return string.Join("\n",acl.Cast<GenericAce>().Select(ace =>
            ace is QualifiedAce a ? $"{ShareAdmin.Display(a.SecurityIdentifier)} · {a.AceQualifier} · {EffectiveAccess.Describe(a.AccessMask)} · {a.AceFlags}" : ace.AceType.ToString()));
    }

    void SelectShare(object sender,RoutedEventArgs e)
    {
        if (Names.SelectedItem is not string name) return;
        selected = null;
        Mode(true);
        ShareName.Text = name;
        Folder.Text = Description.Text = Principal.Text = "";
        Run(() =>
        {
            var s = ShareAdmin.Read(name);
            selected = s;
            Folder.Text = s.Path;
            Description.Text = s.Description;
            Report.Text = "SMB\n"+Rules(s.Smb)+"\n\nNTFS\n"+Rules(s.Ntfs);
            Status.Text = $@"\\{s.Host}\{s.Name}";
        });
    }

    ShareSnapshot Current() => selected ?? throw new InvalidOperationException(Ui.Pick("Sélectionnez un partage accessible.", "Select an accessible share."));
    Task<bool> Confirm(string message) => ((MainWindow)Window.GetWindow(this)).Confirm(message);

    async void Edit(Func<Task> operation)
    {
        backup = "";
        try { await operation(); }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            if (backup.Length > 0) Status.Text += Ui.Pick(" · Sauvegarde : "," · Backup: ")+backup;
        }
    }

    void Browse(object sender,RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) Folder.Text = dialog.FolderName;
    }

    SecurityIdentifier Account()
    {
        var sid = ShareAdmin.Resolve(Principal.Text);
        Resolved.Text = ShareAdmin.Display(sid)+" · "+sid.Value;
        return sid;
    }

    void Resolve(object sender,RoutedEventArgs e) => Run(() => Account());

    void Create(object sender,RoutedEventArgs e) => Edit(async () =>
    {
        var name = ShareName.Text.Trim();
        ShareAdmin.ValidateName(name);
        string path = ShareAdmin.LocalFolder(Folder.Text);
        var sid = Account();
        if (LevelValue == Permission.Remove) throw new InvalidOperationException(Ui.Pick("Choisissez un niveau d’accès initial.", "Choose an initial access level."));
        if (!await Confirm(Ui.Pick($"Créer \\\\{Environment.MachineName}\\{name} pour {path} ?\n{Resolved.Text}\nSMB : {SelectedLevel}\nNTFS inchangé.", $"Create \\\\{Environment.MachineName}\\{name} for {path}?\n{Resolved.Text}\nSMB: {SelectedLevel}\nNTFS unchanged."))) return;
        ShareAdmin.Create(name,path,Description.Text,sid,LevelValue);
        Reload(name);
    });

    void Save(ShareSnapshot s) => backup = ShareAdmin.Backup(storage,[s]);

    void Describe(object sender,RoutedEventArgs e) => Edit(async () =>
    {
        var s = Current();
        if (!await Confirm(Ui.Pick($"Modifier la description de {s.Name} ?\n{s.Description} → {Description.Text}", $"Change description for {s.Name}?\n{s.Description} → {Description.Text}"))) return;
        Save(s);
        ShareAdmin.Describe(s,Description.Text);
        Reload(s.Name);
    });

    void Remove(object sender,RoutedEventArgs e) => Edit(async () =>
    {
        var s = Current();
        if (!await Confirm(Ui.Pick($"Supprimer le partage {s.Name} ?\nLes connexions seront interrompues. Le dossier {s.Path} et ses fichiers seront conservés.", $"Remove share {s.Name}?\nClients will be disconnected. The folder {s.Path} and its files will be kept."))) return;
        Save(s);
        ShareAdmin.Remove(s);
        Reload();
        Status.Text = Ui.Pick("Partage supprimé · sauvegarde dans ", "Share removed · backup in ")+storage;
    });

    void Smb(object sender,RoutedEventArgs e) => Change(false);
    void Ntfs(object sender,RoutedEventArgs e) => Change(true);
    void Change(bool ntfs) => Edit(async () =>
    {
        var s = Current();
        var sid = Account();
        var original = ntfs ? s.Ntfs : s.Smb;
        var updated = ShareAdmin.ChangeAcl(original,sid,LevelValue,ntfs,Propagate.IsChecked == true);
        string scope = ntfs ? Ui.Pick($"NTFS · {s.Path}\nLes droits hérités peuvent changer. Transmission : {(Propagate.IsChecked == true ? "oui" : "non")}.",$"NTFS · {s.Path}\nInherited permissions may change. Propagate: {(Propagate.IsChecked == true ? "yes" : "no")}.") : "SMB · "+s.Name;
        if (!await Confirm(Ui.Pick($"{scope}\n{Resolved.Text}\nRemplacer les autorisations explicites accordées à ce compte ?\n{SelectedLevel}\nLes refus et les droits des groupes restent applicables.", $"{scope}\n{Resolved.Text}\nReplace explicit allow entries for this account?\n{SelectedLevel}\nDeny entries and group permissions still apply."))) return;
        Save(s);
        ShareAdmin.ApplyAcl(s,updated,ntfs);
        Reload(s.Name);
    });

    void CheckAccess(object sender,RoutedEventArgs e) => Run(() =>
    {
        var s = Current();
        var sid = Account();
        ShareAdmin.Verify(s);
        var result = EffectiveAccess.Evaluate(s,sid);
        Report.Text = Ui.Pick($"Estimation Windows pour {Resolved.Text}\n\nSMB · {EffectiveAccess.Describe(result.Smb)}\nNTFS · {EffectiveAccess.Describe(result.Ntfs)}\nIntersection · {EffectiveAccess.Describe(result.Combined)}\n\nDossier racine uniquement. Les droits de session, stratégies et règles propres aux fichiers peuvent modifier l’accès réel.", $"Windows estimate for {Resolved.Text}\n\nSMB · {EffectiveAccess.Describe(result.Smb)}\nNTFS · {EffectiveAccess.Describe(result.Ntfs)}\nIntersection · {EffectiveAccess.Describe(result.Combined)}\n\nRoot folder only. Session rights, policies and individual file rules may change actual access.");
    });

    void Import(object sender,RoutedEventArgs e) => Run(() =>
    {
        var all = LocalShares.Read().Select(x => ShareAdmin.Read(Path.GetFileName(x.Network))).ToArray();
        if (all.Length == 0) throw new InvalidOperationException(Ui.Pick("Aucun partage à importer.", "No shares to import."));
        string file = ShareAdmin.Backup(storage,all);
        File.Copy(file,Catalog+".tmp",true);
        File.Move(Catalog+".tmp",Catalog,true);
        Status.Text = Ui.Pick($"{all.Length} partage(s) importé(s) dans le catalogue local · {file}", $"{all.Length} shares imported into the local catalog · {file}");
    });

    void Export(object sender,RoutedEventArgs e) => Run(() =>
    {
        var snapshot = ShareAdmin.Read(Current().Name);
        var picker = new OpenFolderDialog { Title=Ui.Pick("Choisir le dossier de sauvegarde", "Choose a backup folder") };
        if (picker.ShowDialog(Window.GetWindow(this)) == true) Status.Text = ShareAdmin.Backup(picker.FolderName,[snapshot]);
    });

    void OpenBackups(object sender,RoutedEventArgs e) => Run(() =>
    {
        Directory.CreateDirectory(storage);
        Process.Start(new ProcessStartInfo(storage){UseShellExecute=true});
    });
}
