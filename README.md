# LinkShare 0.9

**Serveur central facultatif / Optional central server** — Supervision par client, rôles liés aux certificats, journal et sauvegardes chiffrées. Per-client monitoring, certificate-based roles, audit history and encrypted recovery snapshots. See the guides for initial setup and certificate rotation.

**Service Windows / Windows service** — Démarrage automatique, diagnostics sans session, installation et mises à jour par GPO. Automatic startup, unattended diagnostics, Group Policy installation and updates. Read the pilot deployment instructions in the guides below.

**Clients et sites / Clients and sites** — Organisez les équipements par client et par site. Recherchez dans un seul profil ou dans tous les inventaires et échangez les configurations en JSON.

Manage equipment in separate client profiles. Search one or all inventories and exchange site and equipment configurations as JSON.

**Lecteurs réseau / Network drives** — Monter ou déconnecter un partage SMB sur ce PC ou sur plusieurs postes associés. La file conserve les demandes hors ligne. Each recipient reviews the drive letter, share path and reconnect option before a change.

Choose Auto, Français or English in the sidebar. Auto follows the Windows display language and defaults to English outside French locales.

[Guide en français](LISEZMOI.md) · [English user guide](LISEZMOI.en.md)

La v0.5 ajoute l'administration des partages SMB locaux, la gestion des autorisations SMB et NTFS, le calcul des droits sur le dossier racine et les sauvegardes de configuration. Choisissez Auto, Français ou English directement dans la barre latérale.

La v0.4 ajoute une file de lots, la pause des envois directs, une limite de débit globale, la reprise des blocs reçus, un historique SQLite et les intégrations Windows. Utiliser la v0.9 aux deux extrémités.

La vue Réseau permet de découvrir les instances locales, d'associer deux identités par IP ou DNS et de vérifier leur présence via TLS mutuel. Envoi direct transfère fichiers et dossiers entre postes associés, avec accord de chaque destinataire et vérification SHA-256. La copie SMB reste disponible séparément. Voir [le guide de connexion](LISEZMOI.md).

LinkShare regroupe un inventaire de postes par client et site, une liste des partages Windows locaux et une file de copie vers un dossier local ou SMB existant.

[Feuille de route](ROADMAP.md) · [Guide utilisateur](LISEZMOI.md)

## Compiler et vérifier

Sur Windows x64, installer le SDK .NET 10 puis lancer dans PowerShell à la racine du dépôt :

```powershell
.\build.ps1
.\artifacts\LinkShare\LinkShare.exe
```

Le script restaure les paquets NuGet, compile la solution en Release, exécute les tests et publie le dossier complet. Conserver les DLL à côté de l'exécutable. Sur un autre poste, installer le runtime .NET Desktop 10 x64. SQLite utilise la bibliothèque winsqlite3 de Windows.

| Projet | Responsabilité |
| --- | --- |
| Desktop | Fenêtre WPF, navigation, inventaire des partages locaux |
| Core | Accès SQLite, import XML transactionnel et copie de fichiers |
| Tests | Tests exécutables sur des fichiers temporaires, sans réseau |

Le workflow Windows compile et teste les branches et les demandes de fusion vers main. Il fournit une archive de test. Utiliser une branche feature/* ou fix/* par évolution et une pull request vers main. Réserver les releases aux versions validées sur les postes cibles.
