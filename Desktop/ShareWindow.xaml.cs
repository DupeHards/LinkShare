using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using LinkShare.Core;
using Microsoft.Win32;

namespace LinkShare;

public partial class ShareWindow : Window
{
    readonly string storage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LinkShare","SMB");
    string Catalog => Path.Combine(storage,"catalogue.json");
    ShareSnapshot? selected;
    Permission LevelValue => (Permission)Level.SelectedIndex;
    string backup = "";

    public ShareWindow(bool smoke = false)
    {
        InitializeComponent();
        bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        Host.Text = Environment.MachineName+"   /   "+(admin ? "ADMINISTRATEUR" : "SESSION WINDOWS");
        Elevate.Visibility = admin ? Visibility.Collapsed : Visibility.Visible;
        Mode(false);
        if (!smoke) Reload();
    }

    void Mode(bool existing)
    {
        ShareName.IsReadOnly = Folder.IsReadOnly = existing;
        PickPath.Visibility = CreateShare.Visibility = existing ? Visibility.Collapsed : Visibility.Visible;
        SaveDescription.Visibility = DeleteShare.Visibility = SetSmb.Visibility = SetNtfs.Visibility =
            Propagate.Visibility = Evaluate.Visibility = existing ? Visibility.Visible : Visibility.Collapsed;
        Hint.Text = existing ? "Chaque action remplace uniquement les autorisations explicites accordées à ce compte sur la couche choisie. Les refus et règles héritées sont conservés."
            : "Le compte indiqué recevra seul les droits SMB initiaux. Les droits NTFS du dossier restent inchangés.";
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
            MessageBox.Show(this,ex.Message + (backup.Length > 0 ? "\nSauvegarde : "+backup : ""),"LinkShare · SMB");
        }
    }

    void Admin(object sender,RoutedEventArgs e) => Run(() =>
    {
        var path = Environment.ProcessPath!;
        if (!Path.GetFileName(path).Equals("LinkShare.exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Utilisez LinkShare.exe pour ouvrir le module administrateur.");
        Process.Start(new ProcessStartInfo(path,"--shares"){UseShellExecute=true,Verb="runas"});
    });

    void New(object sender,RoutedEventArgs e)
    {
        Names.SelectedIndex = -1;
        selected = null;
        ShareName.Text = Folder.Text = Description.Text = Principal.Text = "";
        Mode(false);
        Status.Text = "Nouveau partage local";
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
            Status.Text = $"{names.Length} partage(s) local(aux) · {imported} dans le dernier import";
            if (name != null) Names.SelectedItem = name;
        }
        catch (Exception e) { Status.Text = "Lecture impossible · "+e.Message; }
    }

    static string Rules(string sddl)
    {
        var acl = new RawSecurityDescriptor(sddl).DiscretionaryAcl;
        if (acl == null) return "DACL absente · accès non restreint";
        if (acl.Count == 0) return "DACL vide · aucune autorisation";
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

    ShareSnapshot Current() => selected ?? throw new InvalidOperationException("Sélectionnez un partage accessible.");
    bool Confirm(string message) => MessageBox.Show(this,message,"LinkShare · Confirmer",MessageBoxButton.YesNo,
        MessageBoxImage.Warning,MessageBoxResult.No) == MessageBoxResult.Yes;

    void Browse(object sender,RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) == true) Folder.Text = dialog.FolderName;
    }

    SecurityIdentifier Account()
    {
        var sid = ShareAdmin.Resolve(Principal.Text);
        Resolved.Text = ShareAdmin.Display(sid)+" · "+sid.Value;
        return sid;
    }

    void Resolve(object sender,RoutedEventArgs e) => Run(() => Account());

    void Create(object sender,RoutedEventArgs e) => Run(() =>
    {
        var name = ShareName.Text.Trim();
        ShareAdmin.ValidateName(name);
        string path = ShareAdmin.LocalFolder(Folder.Text);
        var sid = Account();
        if (LevelValue == Permission.Remove) throw new InvalidOperationException("Choisissez un niveau d’accès initial.");
        if (!Confirm($"Créer \\\\{Environment.MachineName}\\{name} pour {path} ?\n{Resolved.Text}\nSMB : {Level.Text}\nNTFS inchangé.")) return;
        ShareAdmin.Create(name,path,Description.Text,sid,LevelValue);
        Reload(name);
    });

    void Save(ShareSnapshot s) => backup = ShareAdmin.Backup(storage,[s]);

    void Describe(object sender,RoutedEventArgs e) => Run(() =>
    {
        var s = Current();
        if (!Confirm($"Modifier la description de {s.Name} ?\n{s.Description} → {Description.Text}")) return;
        Save(s);
        ShareAdmin.Describe(s,Description.Text);
        Reload(s.Name);
    });

    void Remove(object sender,RoutedEventArgs e) => Run(() =>
    {
        var s = Current();
        if (!Confirm($"Supprimer le partage {s.Name} ?\nLes connexions seront interrompues. Le dossier {s.Path} et ses fichiers seront conservés.")) return;
        Save(s);
        ShareAdmin.Remove(s);
        Reload();
        Status.Text = "Partage supprimé · sauvegarde dans "+storage;
    });

    void Smb(object sender,RoutedEventArgs e) => Change(false);
    void Ntfs(object sender,RoutedEventArgs e) => Change(true);
    void Change(bool ntfs) => Run(() =>
    {
        var s = Current();
        var sid = Account();
        var original = ntfs ? s.Ntfs : s.Smb;
        var updated = ShareAdmin.ChangeAcl(original,sid,LevelValue,ntfs,Propagate.IsChecked == true);
        string scope = ntfs ? $"NTFS · {s.Path}\nLes anciens droits transmis aux descendants peuvent changer. Héritage de la nouvelle règle : {(Propagate.IsChecked == true ? "oui" : "non")}." : "SMB · "+s.Name;
        if (!Confirm($"{scope}\n{Resolved.Text}\nRemplacer les autorisations explicites accordées à ce compte ?\n{Level.Text}\nLes refus et les droits des groupes restent applicables.")) return;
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
        Report.Text = $"Estimation Windows pour {Resolved.Text}\n\nSMB · {EffectiveAccess.Describe(result.Smb)}\nNTFS · {EffectiveAccess.Describe(result.Ntfs)}\nIntersection · {EffectiveAccess.Describe(result.Combined)}\n\nDossier racine uniquement. Les droits de session, stratégies et règles propres aux fichiers peuvent modifier l’accès réel.";
    });

    void Import(object sender,RoutedEventArgs e) => Run(() =>
    {
        var all = LocalShares.Read().Select(x => ShareAdmin.Read(Path.GetFileName(x.Network))).ToArray();
        if (all.Length == 0) throw new InvalidOperationException("Aucun partage à importer.");
        string file = ShareAdmin.Backup(storage,all);
        File.Copy(file,Catalog+".tmp",true);
        File.Move(Catalog+".tmp",Catalog,true);
        Status.Text = $"{all.Length} partage(s) importé(s) dans le catalogue local · {file}";
    });

    void Export(object sender,RoutedEventArgs e) => Run(() =>
    {
        var snapshot = ShareAdmin.Read(Current().Name);
        var picker = new OpenFolderDialog { Title="Choisir le dossier de sauvegarde" };
        if (picker.ShowDialog(this) == true) Status.Text = ShareAdmin.Backup(picker.FolderName,[snapshot]);
    });

    void OpenBackups(object sender,RoutedEventArgs e) => Run(() =>
    {
        Directory.CreateDirectory(storage);
        Process.Start(new ProcessStartInfo(storage){UseShellExecute=true});
    });
}
