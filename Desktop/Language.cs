global using LinkShare.Core;
using System.Windows;
using System.Windows.Controls;

namespace LinkShare;

public partial class MainWindow
{
    TaskCompletionSource<bool>? decision;

    internal async Task<bool> Confirm(string question,bool incoming = false)
    {
        if (decision != null) return false;
        decision = new TaskCompletionSource<bool>();
        Question.Text = question;
        Accept.Content = incoming ? Ui.Pick("Accepter","Accept") : Ui.Pick("Confirmer","Confirm");
        Reject.Content = incoming ? Ui.Pick("Refuser","Decline") : Ui.Pick("Annuler","Cancel");
        ConfirmBar.Visibility = Visibility.Visible;
        Workspace.IsEnabled = false;
        Reject.Focus();
        try
        {
            return incoming ? await decision.Task.WaitAsync(TimeSpan.FromSeconds(170)) : await decision.Task;
        }
        catch (TimeoutException) { return false; }
        finally
        {
            decision = null;
            ConfirmBar.Visibility = Visibility.Collapsed;
            Workspace.IsEnabled = true;
            Question.Text = "";
        }
    }

    void Answer(object sender,RoutedEventArgs e) => decision?.TrySetResult(sender == Accept);

    static void SetLabels()
    {
        var labels = Application.Current.Resources;
        labels["AgentTarget"] = Ui.Pick("Poste du client actif · nom DNS ou IPv4 de l’inventaire, vide pour ce PC","Active client computer · inventory DNS name or IPv4, blank for this PC");
        labels["AgentState"] = Ui.Pick("État","Status");
        labels["AgentStartText"] = Ui.Pick("Démarrer","Start");
        labels["AgentStop"] = Ui.Pick("Arrêter","Stop");
        labels["AgentRequest"] = Ui.Pick("Lancer un diagnostic","Run diagnostics");
        labels["AgentRead"] = Ui.Pick("Dernier rapport","Latest report");
        labels["AgentDeploy"] = Ui.Pick("Installation et mises à jour par GPO","Installation and updates via GPO");
        labels["AgentGuide"] = Ui.Pick("1. Installer .NET Desktop 10 x64 et extraire le paquet dans un emplacement protégé.\n2. Affecter Deploy.ps1 au démarrage de l’ordinateur avec l’empreinte du manifeste indiquée dans SHA256.txt.\n3. Au prochain démarrage, vérifier ici le mode automatique et le dernier rapport. Voir LISEZMOI.md.","1. Install .NET Desktop 10 x64 and extract the package to a protected location.\n2. Assign Deploy.ps1 at computer startup with the manifest hash from SHA256.txt.\n3. After the next boot, check automatic startup and the latest report here. See LISEZMOI.en.md.");
        labels["AgentScope"] = Ui.Pick("Droits Windows requis. Le service fonctionne sans session et écrit un diagnostic toutes les 15 minutes. Les lecteurs et transferts interactifs restent dans la session utilisateur.","Windows permissions required. The service runs without sign-in and logs diagnostics every 15 minutes. Mapped drives and interactive transfers remain in the user session.");
        labels["CancelCopyText"] = Ui.Pick("Annuler la copie","Cancel copy");
        labels["UpdateInfo"] = Ui.Pick("Préversion non signée. Fermez LinkShare avant d’installer une nouvelle version.","Unsigned prerelease. Close LinkShare before installing a new version.");
        labels["OpenReleases"] = Ui.Pick("Voir les versions sur GitHub","View releases on GitHub");
        labels["CheckInfo"] = Ui.Pick("Collez les 64 caractères de SHA256SUMS.txt correspondant au téléchargement, puis choisissez le fichier EXE, MSI ou ZIP. Le contrôle vérifie son intégrité. Il ne valide pas l’identité de l’éditeur.","Paste the 64 characters from SHA256SUMS.txt for your download and select the EXE, MSI or ZIP. This checks file integrity. It does not verify publisher identity.");
        labels["VerifyText"] = Ui.Pick("Vérifier le fichier","Verify file");
        labels["CUrl"] = Ui.Pick("URL HTTPS du serveur","Server HTTPS URL");
        labels["CHealth"] = Ui.Pick("État","State");
        labels["CSeen"] = Ui.Pick("Dernier rapport","Last report");
        labels["CFree"] = Ui.Pick("Gio libres","GiB free");
        labels["CExpiry"] = Ui.Pick("Expiration","Expiry");
        labels["CServer"] = Ui.Pick("SHA-256 du serveur","Server SHA-256");
        labels["CMine"] = Ui.Pick("SHA-256 de mon certificat","My certificate SHA-256");
        labels["CRefresh"] = Ui.Pick("Actualiser","Refresh");
        labels["CForget"] = Ui.Pick("Oublier la connexion","Forget connection");
        labels["CCerts"] = Ui.Pick("Certificats · empreinte SHA-256 et libellé","Certificates · SHA-256 fingerprint and label");
        labels["CReader"] = Ui.Pick("Lecture","Reader");
        labels["CAdmin"] = Ui.Pick("Administrateur","Administrator");
        labels["CRevoke"] = Ui.Pick("Révoquer","Revoke");
        labels["CSave"] = Ui.Pick("Sauvegarder","Back up");
        labels["CRestore"] = Ui.Pick("Restaurer les diagnostics","Restore diagnostics");
        labels["CLog"] = Ui.Pick("Journal des opérations","Activity log");
        labels["CBackup"] = Ui.Pick("Sauvegardes sur le serveur","Server backups");
        labels["CInfo"] = Ui.Pick("Facultatif · Connexion manuelle avec le certificat Windows de cet utilisateur.","Optional · Connect manually with this user’s Windows certificate.");
        labels["Assets"] = Ui.Pick("Équipements","Equipment");
        labels["AssetAddress"] = Ui.Pick("DNS, IP ou partage SMB","DNS, IP or SMB share");
        labels["AssetType"] = Ui.Pick("Type · PC, NAS, serveur…","Type · PC, NAS, server…");
        labels["AssetLabel"] = Ui.Pick("Libellé","Label");
        labels["AssetUpdate"] = Ui.Pick("Modifier la sélection","Update selected");
        labels["SearchTitle"] = Ui.Pick("Rechercher dans l’inventaire","Search inventory");
        labels["SiteFilter"] = Ui.Pick("Site exact","Exact site");
        labels["TypeFilter"] = Ui.Pick("Filtrer par type","Filter by type");
        labels["AllClients"] = Ui.Pick("Tous les clients","All clients");
        labels["ClearFilters"] = Ui.Pick("Effacer les filtres","Clear filters");
        labels["UseShare"] = Ui.Pick("Préparer le montage","Prepare mapping");
        labels["OpenClient"] = Ui.Pick("Ouvrir le client","Open client");
        labels["ClientName"] = Ui.Pick("Nom du client","Client name");
        labels["RenameActive"] = Ui.Pick("Renommer le client actif","Rename active client");
        labels["SiteName"] = Ui.Pick("Site du client actif","Active client site");
        labels["Rename"] = Ui.Pick("Renommer","Rename");
        labels["DeleteSite"] = Ui.Pick("Retirer","Remove");
        labels["ConfigHint"] = Ui.Pick("Client actif uniquement · sites, équipements et chemins SMB. Les identités, droits et associations restent sur ce PC.",
            "Active client only · sites, equipment and SMB paths. Identities, permissions and pairings stay on this PC.");
        labels["ImportClient"] = Ui.Pick("Importer JSON","Import JSON");
        labels["ExportClient"] = Ui.Pick("Exporter JSON","Export JSON");
        labels["DriveLetter"] = Ui.Pick("Lettre · vide = auto","Letter · blank = auto");
        labels["DriveUnc"] = Ui.Pick(@"Partage SMB · \\serveur\partage",@"SMB share · \\server\share");
        labels["DriveRemember"] = Ui.Pick("Reconnecter à l’ouverture de session","Reconnect at sign-in");
        labels["DriveMap"] = Ui.Pick("Monter","Map drive");
        labels["DriveRemove"] = Ui.Pick("Déconnecter","Disconnect");
        labels["DriveTargets"] = Ui.Pick("Postes cibles · sélection multiple","Target computers · select one or more");
        labels["DriveLocal"] = Ui.Pick("Lecteurs de ce PC · cliquer pour remplir","Local drives · click to fill in");
        labels["DriveLog"] = Ui.Pick("Déploiements","Deployments");
        labels["DriveAction"] = Ui.Pick("Opération","Action");
        labels["DriveShare"] = Ui.Pick("Partage","Share");
        labels["DriveCancel"] = Ui.Pick("Annuler l’attente","Cancel pending");
        labels["DriveRetry"] = Ui.Pick("Réessayer","Retry");
        labels["UiTHISCOMPUTER"] = Ui.Pick("POSTE LOCAL", "THIS COMPUTER");
        labels["UiEnablecontextmenu"] = Ui.Pick("Activer le clic droit", "Enable context menu");
        labels["UiWindowsnotifications"] = Ui.Pick("Notifications Windows", "Windows notifications");
        labels["UiClearresumecache"] = Ui.Pick("Purger les reprises", "Clear resume cache");
        labels["UiDirection"] = Ui.Pick("Sens", "Direction");
        labels["UiComputer"] = Ui.Pick("Poste", "Computer");
        labels["UiContents"] = Ui.Pick("Contenu", "Contents");
        labels["UiBytes"] = Ui.Pick("Octets", "Bytes");
        labels["UiResult"] = Ui.Pick("Résultat", "Result");
        labels["UiDropfilesorfoldershere"] = Ui.Pick("Déposez des fichiers ou des dossiers ici", "Drop files or folders here");
        labels["UiFiles"] = Ui.Pick("+ Fichiers", "+ Files");
        labels["UiFolder"] = Ui.Pick("+ Dossier", "+ Folder");
        labels["UiClear"] = Ui.Pick("Vider", "Clear");
        labels["UiSend"] = Ui.Pick("Envoyer", "Send");
        labels["UiTotallimitinKiBs"] = Ui.Pick("Débit total en Kio/s", "Total limit in KiB/s");
        labels["Ui0unlimited"] = Ui.Pick("0 = sans limite", "0 = unlimited");
        labels["UiApply"] = Ui.Pick("Appliquer", "Apply");
        labels["Ui0queued"] = Ui.Pick("0 en attente", "0 queued");
        labels["UiSelection"] = Ui.Pick("Sélection", "Selection");
        labels["UiRecipientsclicktoselect"] = Ui.Pick("Destinataires · clic pour cocher", "Recipients · click to select");
        labels["UiDNSnameorIP"] = Ui.Pick("Nom DNS ou IP", "DNS name or IP");
        labels["UiAdd"] = Ui.Pick("+ Ajouter", "+ Add");
        labels["UiRemoveselected"] = Ui.Pick("Retirer la sélection", "Remove selected");
        labels["UiAllcomputers"] = Ui.Pick("Tous les postes", "All computers");
        labels["UiShowselectedsite"] = Ui.Pick("Afficher le site sélectionné", "Show selected site");
        labels["UiComputers"] = Ui.Pick("Postes", "Computers");
        labels["UiEnablenetworking"] = Ui.Pick("Activer le réseau", "Enable networking");
        labels["UiMyidentity"] = Ui.Pick("Mon identité", "My identity");
        labels["UiNetworkingdisabled"] = Ui.Pick("Réseau désactivé", "Networking disabled");
        labels["UiEnablenetworkingonbothcomputerstodiscoverthem"] = Ui.Pick("Activez le réseau sur les deux postes pour les découvrir.", "Enable networking on both computers to discover them.");
        labels["UiSelectacomputerorenteritsIPorDNSnameExchangecodesoveratrustedchannelandconfirmonbothcomputers"] = Ui.Pick("Sélectionnez le poste, comparez son code et confirmez sur les deux PC. Sans détection, saisissez son IP ou DNS et son code.", "Select the computer, compare its code and confirm on both PCs. If not discovered, enter its IP or DNS and code.");
        labels["CopyIdentityText"] = Ui.Pick("Copier mon code","Copy my code");
        labels["NewPair"] = Ui.Pick("Effacer","Clear");
        labels["UiPair"] = Ui.Pick("Associer", "Pair");
        labels["UiIPorDNS"] = Ui.Pick("IP ou DNS", "IP or DNS");
        labels["UiRemotecomputercode"] = Ui.Pick("Code du poste distant", "Remote computer code");
        labels["UiRevokeselected"] = Ui.Pick("Révoquer la sélection", "Revoke selected");
        labels["UiLocaldiscoveryevery5seconds"] = Ui.Pick("Détection locale toutes les 5 secondes", "Local discovery every 5 seconds");
        labels["UiAddress"] = Ui.Pick("Adresse", "Address");
        labels["UiStatus"] = Ui.Pick("État", "Status");
        labels["UiIdentity"] = Ui.Pick("Identité", "Identity");
        labels["UiDropfileshere"] = Ui.Pick("Déposez vos fichiers ici", "Drop files here");
        labels["UiChoosefiles"] = Ui.Pick("Choisir des fichiers", "Choose files");
        labels["UiLocalfolderorSMBshare"] = Ui.Pick("Destination locale ou partage SMB", "Local folder or SMB share");
        labels["UiBrowse"] = Ui.Pick("Parcourir", "Browse");
        labels["UiCopywithoutoverwriting"] = Ui.Pick("Copier sans écraser", "Copy without overwriting");
        labels["UiCopynetworkpath"] = Ui.Pick("Copier le chemin réseau", "Copy network path");
        labels["UiRefresh"] = Ui.Pick("Actualiser", "Refresh");
        labels["UiNew"] = Ui.Pick("+ Nouveau", "+ New");
        labels["UiLOCALSHARES"] = Ui.Pick("PARTAGES LOCAUX", "LOCAL SHARES");
        labels["UiImportlocalshares"] = Ui.Pick("Importer les partages locaux", "Import local shares");
        labels["UiExportconfiguration"] = Ui.Pick("Exporter la configuration", "Export configuration");
        labels["UiOpenbackups"] = Ui.Pick("Voir les sauvegardes", "Open backups");
        labels["UiSharename"] = Ui.Pick("Nom SMB", "Share name");
        labels["UiLocalfolder"] = Ui.Pick("Dossier local", "Local folder");
        labels["UiEditdescription"] = Ui.Pick("Modifier la description", "Edit description");
        labels["UiRemoveshare"] = Ui.Pick("Supprimer le partage", "Remove share");
        labels["UiUsersandgroups"] = Ui.Pick("Utilisateurs et groupes", "Users and groups");
        labels["UiLocalorActiveDirectoryaccountCOMPUTERnameorDOMAINname"] = Ui.Pick("Compte local ou Active Directory · POSTE\\nom ou DOMAINE\\nom", "Local or Active Directory account · COMPUTER\\name or DOMAIN\\name");
        labels["UiResolve"] = Ui.Pick("Résoudre", "Resolve");
        labels["UiEffectiveaccess"] = Ui.Pick("Droits effectifs", "Effective access");
        labels["UiRead"] = Ui.Pick("Lecture", "Read");
        labels["UiChange"] = Ui.Pick("Modification", "Change");
        labels["UiFullcontrol"] = Ui.Pick("Contrôle total", "Full control");
        labels["UiRemoveexplicitgrants"] = Ui.Pick("Retirer les autorisations explicites", "Remove explicit grants");
        labels["UiCreateshare"] = Ui.Pick("Créer le partage", "Create share");
        labels["UiApplySMB"] = Ui.Pick("Appliquer SMB", "Apply SMB");
        labels["UiApplyNTFS"] = Ui.Pick("Appliquer NTFS", "Apply NTFS");
        labels["UiNTFSpropagatetoinheritingsubfoldersandfiles"] = Ui.Pick("NTFS · transmettre aux sous-dossiers et fichiers héritant des droits", "NTFS · propagate to inheriting subfolders and files");
        labels["LanguageCaption"] = Ui.Pick("LANGUE", "LANGUAGE");
    }

    void CheckLanguage()
    {
        AutoChoice.IsChecked = Ui.Preference == "auto";
        FrChoice.IsChecked = Ui.Preference == "fr";
        EnChoice.IsChecked = Ui.Preference == "en";
    }

    void ChooseLanguage(object sender,RoutedEventArgs e)
    {
        try { SetLanguage((string)((RadioButton)sender).Tag); }
        catch (Exception ex) { CheckLanguage(); Info(ex.Message); }
    }

    void SetLanguage(string code)
    {
        Ui.Save(rootFolder,code);
        UpdateClientBadge();
        SetLabels();
        CheckLanguage();
        var index = Nav.SelectedIndex;
        var selected = Recipients.SelectedItems.Cast<Peer>().ToArray();
        Nav.ItemsSource = pages;
        Nav.SelectedIndex = index;
        foreach (var peer in selected)
            if (Recipients.Items.Contains(peer) && !Recipients.SelectedItems.Contains(peer)) Recipients.SelectedItems.Add(peer);
        Shares.Localize();
        Toggle.Content = network == null ? Ui.Pick("Activer le réseau","Enable networking") : Ui.Pick("Désactiver","Disable");
        if (network == null)
        {
            MyCode.Text = Ui.Pick("Réseau désactivé","Networking disabled");
            NetworkState.SetResourceReference(TextBlock.TextProperty,"UiEnablenetworkingonbothcomputerstodiscoverthem");
        }
        else RenderPeers(network,true);
        UpdatePairAction();
        PauseButton.Content = network?.Traffic.Paused == true ? Ui.Pick("Reprendre","Resume") : "Pause";
        SendButton.Content = sending ? Ui.Pick("Ajouter à la file","Add to queue") : Ui.Pick("Envoyer","Send");
        Pending.Content = Ui.Pick($"{backlog.Count} en attente",$"{backlog.Count} queued");
        UpdatePreview();
        if (!busy && queue.Count > 0) Status.Text = Ui.Pick($"{queue.Count} fichier(s) sélectionné(s)",$"{queue.Count} files selected");
        if (!receiving) Incoming.Text = "";
        if (icon != null) UpdateMenu(true);
    }

    static string HistoryText(string value)
    {
        foreach (var (fr,en) in new[] {
            ("Envoi","Sent"), ("Réception","Received"), ("Refusé","Declined"),
            ("Vérifié · ","Verified · "), ("Interrompu · ","Interrupted · "),
            ("Envoi refusé","Transfer declined"), ("Destinataire occupé","Recipient busy"),
            ("Délai dépassé","Timed out"), ("Reçu et vérifié","Received and verified") })
        {
            string from = Ui.Pick(en,fr);
            if (value == from || (from.EndsWith(" · ") && value.StartsWith(from,StringComparison.Ordinal)))
                return Ui.Pick(fr,en)+value[from.Length..];
        }
        return value;
    }

    void ShowHistory() => Records.ItemsSource = history.Recent().Select(r => r with
        { Direction = HistoryText(r.Direction), Status = HistoryText(r.Status) }).ToList();
}
