# LinkShare

Prototype Windows en C# / WPF pour la gestion de postes par client et site,
l'inventaire des partages locaux et la copie de fichiers vers un dossier ou
un partage SMB accessible.

## Etat du projet

Version 0.1 : compilation verifiee dans l'environnement d'origine ; execution
et compatibilite Windows a valider. Le transfert direct entre instances,
la creation de partages et l'administration distante restent a developper.

## Compilation

Sur Windows x64 avec .NET Framework 4.8, ouvrir PowerShell dans ce dossier :

```powershell
.\build.ps1
```

Le script produit `LinkShare.exe`. Voir [LISEZMOI.md](LISEZMOI.md) pour
l'utilisation et les verifications du prototype.

## Organisation du travail

- `main` : base de reference.
- Une branche par fonctionnalite ou correction, puis une pull request.
- Des commits courts decrivant chaque changement.
- Les executables distribues via les releases GitHub.
- Le code et la documentation sont versionnes ; les fichiers compiles et
  les donnees locales sont ignores.

Sur chaque PC, cloner le meme depot. Recuperer les changements avant de
travailler et publier ses commits avant de changer de poste.
