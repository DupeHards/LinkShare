# LinkShare 0.1 — prototype portable
Cible prévue : Windows 10, 11 et Windows Server avec expérience utilisateur et .NET Framework 4.8. Non signé. Compilation vérifiée uniquement. À essayer en environnement de test, sans élévation.

1. Lancez LinkShare.exe. Dans Postes, indiquez un client, un site et un nom DNS ou une IP. Enregistrez. Changez les champs pour ajouter un autre poste.
2. Clients et sites permet de changer de liste. Les données sont locales au profil Windows dans %LOCALAPPDATA%\LinkShare\inventaire.xml, en clair. Utilisez une seule instance à la fois. Les clients sont des filtres, sans isolation de sécurité.
3. Partages locaux lit les dossiers partagés via WMI sur le PC courant, indépendamment du client sélectionné.
4. Transferts accepte les fichiers individuels, par sélection ou glisser-déposer. Saisissez un dossier existant comme \\serveur\partage. Vérifiez le chemin avant de copier. Les droits de la session Windows s’appliquent. Aucun partage n’est créé. La copie utilise un fichier temporaire puis un renommage sans écrasement. Une interruption peut laisser un fichier .partial.

Pas de service, de découverte réseau, de réception directe, de gestion distante ou de synchronisation entre postes dans cette version.

## Vérification
Depuis le dossier extrait, sous PowerShell, utilisez un dossier de test neuf.
    New-Item -ItemType Directory TestLinkShare
    .\LinkShare.exe --test TestLinkShare | Out-Null
    $LASTEXITCODE
0 indique le succès du test local de chargement, filtrage, construction de l’interface et copie sans écrasement. Vérifiez ensuite manuellement les partages dans un labo avec deux postes et un fichier sans données sensibles.

## Compilation
Depuis le dossier extrait sur Windows x64, lancez .\build.ps1 avec PowerShell. Le script utilise le compilateur .NET Framework et remplace LinkShare.exe dans ce dossier.
