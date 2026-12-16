# Utiliser LinkShare 1.0.0

[English user guide](LISEZMOI.en.md)

Extraire tous les fichiers ensemble. Lancer LinkShare.exe sous Windows x64 avec le runtime .NET Desktop 10 installé.

## Installer ou mettre à jour la version 1.0.0

Cette version Windows x64 est **non signée**. Utiliser uniquement les fichiers de la [publication GitHub](https://github.com/DupeHards/LinkShare/releases/tag/v1.0.0) et respecter les règles de sécurité du poste. Ne pas désactiver les protections Windows.

Windows peut afficher le numéro technique 1.0.1.1 pour permettre une mise à niveau depuis la préversion 1.0.1. La version publiée est v1.0.0.

1. Installer .NET Desktop Runtime 10 x64. Fermer LinkShare et sauvegarder %LOCALAPPDATA%\LinkShare. Pour le serveur facultatif, arrêter le processus et sauvegarder séparément sa configuration, ses clés et son dossier data.
2. Choisir **un seul format**. L’EXE installe l’application pour la machine avec un raccourci dans Démarrer. Le MSI déploie les mêmes fichiers et convient au déploiement administré. Pour le ZIP portable, extraire tout le contenu dans un nouveau dossier et exécuter LinkShare.exe. Les installateurs ne démarrent ni le service ni le serveur.
3. Pour une installation silencieuse, exécuter en administrateur `msiexec.exe /i LinkShare-1.0.0-win-x64.msi /qn /norestart` ou `LinkShare-1.0.0-win-x64.exe /quiet /norestart`. Conserver le même format pour les mises à jour. Pour retirer l’application, utiliser Applications installées dans Windows. Les profils et le service déployé séparément sont conservés.
4. Dans **Mises à jour**, ouvrir GitHub puis télécharger le paquet et SHA256SUMS.txt. Coller les 64 caractères de la ligne du bon fichier, puis cliquer sur **Vérifier le fichier**. En cas d’écart, ne pas installer. Avant le premier lancement, utiliser aussi `Get-FileHash .\LinkShare-1.0.0-win-x64.exe` dans PowerShell. Le contrôle détecte une différence de contenu sans authentifier l’éditeur.
5. Pour revenir en arrière, retirer la version puis réinstaller la version précédente et restaurer la copie du profil correspondant. Si l’intégration Explorateur est activée, la retirer avant de déplacer le programme et la réactiver ensuite.

Pendant une copie SMB, **Annuler la copie** interrompt la tâche en cours et conserve les fichiers déjà terminés. Les fichiers temporaires incomplets sont retirés.

## Serveur central facultatif

Sans configuration, LinkShare et le service Windows fonctionnent localement. Le serveur reçoit les diagnostics et gère les autorisations de supervision. Les fichiers transférés et les mots de passe restent hors du serveur.

### Préparer le serveur

1. Installer ASP.NET Core Runtime 10 x64 sur l’hôte. Placer le dossier Server dans un emplacement protégé. Utiliser un compte dédié pouvant lire la clé privée du serveur et écrire dans le dossier de données. Le serveur fonctionne en console tant que le processus reste ouvert.
2. Prévoir des certificats distincts avec clé privée et usage explicite. Le serveur utilise **Authentification du serveur** dans Ordinateur local → Personnel. Chaque opérateur utilise **Authentification du client** dans Utilisateur actuel → Personnel. Chaque agent utilise **Authentification du client** dans Ordinateur local → Personnel, avec lecture de la clé privée accordée à LocalService.
3. Depuis la racine du paquet, exécuter `.\Certificates.ps1` pour l’utilisateur et `.\Certificates.ps1 -Machine` pour la machine. Vérifier les empreintes SHA-256 de 64 caractères par un canal indépendant. La confiance repose sur ces empreintes exactes, la période de validité et l’usage. La chaîne de certification, le nom DNS et les listes de révocation de la PKI ne sont pas contrôlés par LinkShare. Révoquer explicitement toute empreinte compromise.
4. Copier Server/server.example.json vers un fichier server.json privé. Renseigner Listen avec l’IP locale de l’interface du serveur (127.0.0.1 limite les essais à cet ordinateur), Port, ServerPin et BackupKey avec la sortie de `.\Server\LinkShare.Server.exe --key`. Dans Clients, associer chaque nom exact du profil à l’empreinte du certificat de son administrateur initial. Conserver la clé de sauvegarde hors ligne et protéger server.json et son dossier data, qui contient l’état courant en clair.
5. Lancer `.\Server\LinkShare.Server.exe "C:\LinkShareConfig\server.json"` avec le chemin choisi. Limiter l’accès réseau aux postes autorisés. Redémarrer le processus après modification du fichier. Pour remplacer l’administrateur initial, changer son empreinte dans le fichier. Pour renouveler le certificat serveur, actualiser aussi ServerPin sur tous les postes.

### Connecter les postes

Dans **Serveur central**, sélectionner le bon client via la barre latérale, renseigner l’URL HTTPS (par exemple https://serveur.exemple:47829), l’empreinte du serveur et celle de l’opérateur. **Actualiser** mémorise ces trois valeurs après connexion. **Oublier la connexion** les supprime localement. La supervision présente le dernier rapport reçu par agent et signale les retards au-delà de 35 minutes. Actualiser pour obtenir les nouvelles données.

L’administrateur saisit une empreinte et un libellé, puis choisit **Agent** (dépôt uniquement), **Lecture** (tableau des postes) ou **Administrateur** (droits, journal, sauvegardes). Pour renouveler un certificat client, autoriser le nouveau, vérifier son fonctionnement puis révoquer l’ancien. Les droits restent propres à chaque espace et ne modifient pas les autorisations Windows. L’expiration d’un certificat autorisé apparaît après sa première utilisation.

Pour chaque agent, définir par GPO la valeur chaîne Central sous `HKLM\SOFTWARE\Policies\LinkShare` en vue 64 bits. Remplacer les exemples et utiliser l’empreinte propre à la machine.

```json
{"Url":"https://serveur.exemple:47829","ServerPin":"SHA256_SERVEUR","ClientPin":"SHA256_AGENT","Client":"Local"}
```

Le prochain diagnostic applique cette configuration. Une erreur de transmission produit l’événement 802. Supprimer la valeur pour revenir au fonctionnement local. Les rapports manqués ne sont pas retransmis.

### Journaux et récupération

Le serveur conserve les 2 000 dernières opérations par client et en affiche 250. Les copies .lsb sont chiffrées et authentifiées par AES-256-GCM. Un contrôle horaire crée une copie si aucune n’existe pour ce jour UTC et conserve les 60 dernières. **Sauvegarder** crée une copie immédiate. Copier régulièrement les archives hors de la machine.

Sélectionner une copie puis **Restaurer les diagnostics**. Une copie de précaution est créée. La restauration remplace les rapports des agents encore autorisés et fusionne le journal, sans réactiver les anciens droits. En cas de perte du serveur, remettre la configuration et la clé originales, recréer les autorisations vérifiées puis replacer les copies dans le sous-dossier data du client (SHA-256 du nom UTF-8). Les clés privées Windows et les fichiers des utilisateurs ont besoin de sauvegardes distinctes.

## Service Windows et déploiement par GPO

L’agent facultatif LinkShareAgent démarre automatiquement sous LocalService. Sans session ouverte, il relève la version, la durée de fonctionnement de Windows, l’espace libre du disque système et l’état du service SMB. Les rapports sont enregistrés au démarrage, toutes les 15 minutes et sur demande dans le journal Application (source LinkShareAgent, événement 800, erreur 801).

### Installation pilote

1. Installer .NET Desktop Runtime 10 x64 sur le poste. Extraire le ZIP entier dans un dossier protégé en écriture et vérifier la provenance du paquet et du script. Le paquet n’est pas signé. Respecter la stratégie de signature de votre domaine.
2. Relever les 64 caractères de SHA256.txt sur la copie de confiance. Depuis Windows PowerShell 5.1 x64, dans le dossier extrait, lancer `.\Deploy.ps1 -ManifestHash EMPREINTE -VerifyOnly` en remplaçant EMPREINTE. Relancer en administrateur sans `-VerifyOnly` pour installer l’agent. L’empreinte couvre le manifeste des fichiers de l’agent. Elle n’authentifie ni le script ni son origine.
3. Dans **Service Windows**, laisser la cible vide pour ce PC. Choisir **État**, puis **Dernier rapport**. Vérifier la date. Pour un autre poste, saisir un DNS ou une IPv4 de l’inventaire du client actif. Les droits Windows du compte courant et l’accès distant au gestionnaire de services et au journal Application sont nécessaires. L’inventaire et les associations LinkShare ne donnent aucun droit.
4. Redémarrer le poste pilote. Avant toute ouverture de session, contrôler depuis un autre poste autorisé le mode automatique, demander un diagnostic et vérifier qu’un nouveau rapport apparaît.

### Déploiement et mises à jour

- Publier chaque version dans un répertoire distinct accessible en lecture aux comptes ordinateurs et modifiable uniquement par les administrateurs responsables. Conserver Deploy.ps1, Manifest.txt et AgentPayload ensemble. S’assurer que le réseau et le runtime sont disponibles au démarrage.
- Lier d’abord la GPO à une unité d’organisation pilote. Dans **Configuration ordinateur → Stratégies → Paramètres Windows → Scripts (démarrage/arrêt) → Démarrage → Scripts PowerShell**, affecter le chemin UNC de Deploy.ps1 et saisir `-ManifestHash EMPREINTE` avec la valeur approuvée dans la GPO. Ne pas lire automatiquement cette valeur depuis le partage au démarrage.
- Pour mettre à jour, modifier ensemble le chemin et l’empreinte. Au démarrage, un paquet identique conserve le processus actif. Un nouveau paquet est validé avant la bascule. En cas d’échec du démarrage, le script tente de relancer l’ancienne version. Pour revenir en arrière, réaffecter le chemin et l’empreinte précédents.
- Pour retirer le service, supprimer l’affectation d’installation et utiliser `.\Deploy.ps1 -Uninstall` en administrateur ou par script de démarrage. Les versions dans Program Files, la source et les événements sont conservés.
- Seul l’agent est installé par ce script. LinkShare.exe reste portable. Les transferts soumis à acceptation, les partages administrés par l’interface et les lecteurs personnels restent interactifs. L’agent ne reçoit aucune commande libre.

## Clients, sites et équipements

Avant la mise à jour, fermer LinkShare et sauvegarder %LOCALAPPDATA%\LinkShare. Au premier lancement, les postes de l’ancien inventaire SQLite sont copiés par client. Les modifications suivantes restent dans les nouvelles bases. Le profil Local conserve l’identité, les associations, les files et l’historique communs de la v0.6. Si ce nom existe déjà, le profil porte un suffixe.

1. Dans **Clients et sites**, ajouter ou sélectionner un client puis choisir **Ouvrir le client**. Vérifier son nom dans la barre latérale. Le changement arrête le réseau. Réactiver Réseau et associer les postes dans chaque nouveau profil.
2. Ajouter un site, même vide. Le renommer met à jour ses équipements. Pour le retirer, déplacer d’abord ses équipements.
3. Dans **Équipements**, saisir un site, un DNS, une IP ou un chemin SMB, un type et un libellé facultatif. Modifier le site d’une ligne pour la déplacer. Pour un partage, **Préparer le montage** remplit la page Lecteurs réseau.
4. Combiner mots-clés, site exact et type. **Tous les clients** étend la recherche. Ouvrir le client concerné avant toute modification.
5. **Exporter JSON** enregistre uniquement les sites et équipements du client actif dans un nouveau fichier en clair. Pour importer, ouvrir ou créer un client du même nom. Les lignes identiques sont ignorées. Une adresse en conflit sur le même site annule toute la fusion. Protéger ce fichier, qui peut contenir des chemins réseau.

Les profils séparent les données dans LinkShare. Une personne utilisant le même compte Windows peut ouvrir tous les profils. Les lecteurs montés restent liés à la session et les partages à la machine. La langue est commune. Les clés, associations, permissions et historiques sont exclus du JSON.

## Choisir la langue

En bas de la barre latérale, sélectionner **Auto**, **Français** ou **English**. Le mode Auto lit la langue d'affichage de Windows au démarrage et lorsqu'on le sélectionne. Toutes les variantes du français utilisent le français. Les autres langues utilisent l'anglais. Le changement est immédiat et le choix est conservé dans %LOCALAPPDATA%\\LinkShare\\language.txt.

Les partages, les niveaux d’autorisation, la file d’attente et les confirmations restent dans la fenêtre principale. Les sélecteurs de fichiers et les messages système suivent les réglages Windows.

## Déployer des lecteurs réseau

1. Utiliser LinkShare 1.0.0 dans la session Windows habituelle de chaque utilisateur. Un lecteur monté dans une session élevée peut être invisible dans l’Explorateur standard. Pour un déploiement distant, activer Réseau et associer les postes. Pour ce PC seul, le réseau LinkShare peut rester désactivé.
2. Dans **Lecteurs réseau**, saisir un chemin comme `\\serveur\equipe` ou le copier depuis Partages locaux. Chaque destination doit pouvoir joindre le serveur et disposer des droits SMB et NTFS nécessaires. Aucun mot de passe n’est transmis par LinkShare.
3. Choisir une lettre de D à Z ou laisser le champ vide. L’attribution automatique réutilise le même montage ou cherche une lettre libre de Z à D sur chaque cible. Cocher **Reconnecter à l’ouverture de session** pour mémoriser le lecteur dans le profil Windows.
4. Sélectionner ce PC ou plusieurs postes associés, puis **Monter**. Vérifier la liste dans la barre de confirmation. Chaque utilisateur distant valide le partage et la lettre avant modification. Les résultats s’affichent par poste. Un conflit laisse le lecteur existant intact. Pour changer la persistance, déconnecter puis remonter.
5. Pour **Déconnecter**, indiquer le chemin et la lettre exacts. Cliquer sur un lecteur local remplit les champs. Le retrait enlève aussi la reconnexion, sans supprimer les fichiers du serveur ni forcer la fermeture de fichiers ouverts.

La file par poste et les résultats sont conservés dans %LOCALAPPDATA%\LinkShare\drives.json. Une demande différée repart quand les deux applications sont ouvertes, le réseau activé et le poste authentifié. Sélectionner une ligne pour voir son détail ou **Annuler l’attente**. En cas de résultat inconnu après coupure, vérifier d’abord le poste cible, puis utiliser **Réessayer** si nécessaire. Pour reconnecter un lecteur mémorisé indisponible, sélectionner son entrée et le remonter quand le serveur est accessible.

## Administrer les partages SMB du poste local

1. Sélectionner **Partages locaux**. La gestion concerne ce PC, quel que soit le filtre client. Si les droits sont insuffisants, fermer l’application et lancer LinkShare.exe en administrateur pour cette opération, puis revenir à une session standard.
2. **Importer les partages locaux** enregistre les configurations lisibles dans le catalogue local et conserve un instantané daté. Un échec de lecture interrompt l'import. La liste montre toujours les partages Windows actuels. Les partages spéciaux sont exclus.
3. **+ Nouveau** demande un nom, un dossier existant sur un disque local fixe et un utilisateur ou groupe Windows. Utiliser POSTE\\nom ou DOMAINE\\nom puis **Résoudre**. Vérifier le SID affiché. Pour Active Directory, le domaine doit être joignable. Choisir Lecture, Modification ou Contrôle total. **Créer le partage** accorde cette autorisation SMB au seul compte choisi, sans modifier NTFS.
4. Sélectionner un partage pour modifier sa description ou ses droits. **Appliquer SMB** et **Appliquer NTFS** remplacent les autorisations explicites accordées au compte choisi sur la couche correspondante. Le retrait laisse les refus, les droits hérités et ceux des groupes. L'option de transmission NTFS concerne les descendants héritant des règles. Remplacer une ancienne règle transmissible peut également retirer des droits sur les descendants.
5. Pour **Droits effectifs**, saisir un utilisateur. Windows Authz estime les autorisations du partage et du dossier racine et affiche leur intersection. Les appartenances résolues, le jeton de connexion, les stratégies et les règles propres aux fichiers peuvent modifier le résultat réel. Tester aussi depuis le compte concerné. Les groupes servent à attribuer les droits.
6. **Supprimer le partage** coupe son accès réseau et conserve les fichiers. Le renommage et le déplacement nécessitent un nouveau partage. Les noms réservés ou terminés par $ ne sont pas modifiables.

**Exporter la configuration** sauvegarde le partage sélectionné en JSON. Avant chaque modification ou suppression, LinkShare enregistre automatiquement un instantané dans %LOCALAPPDATA%\\LinkShare\\SMB du profil exécutant la console. **Voir les sauvegardes** ouvre ce dossier. Le JSON contient les chemins, descriptions, limites de connexions et descripteurs de sécurité SMB et NTFS de la racine en SDDL. Conserver ces fichiers en lieu sûr. Ils ne contiennent ni les données partagées ni les règles individuelles des descendants. La restauration automatique n'est pas incluse.

## Piloter les transferts directs

Installer la v1.0.0 sur chaque poste. Les associations existantes restent dans le profil Local. La copie SMB conserve son fonctionnement propre.

- **File** — Pendant un envoi, préparer une autre sélection et cliquer sur Ajouter à la file. Le compteur affiche les prochains lots. Les lots partent dans leur ordre d'ajout, avec quatre destinataires simultanés par lot. La file reste en mémoire pendant la session.
- **Pause** — Suspendre les données sortantes et les lots suivants. Reprendre conserve la session TLS. Les demandes d'accord, la préparation et la vérification finale continuent.
- **Débit** — Saisir une limite totale en Kio/s et cliquer sur Appliquer. Par exemple, 1 024 correspond à 1 Mio/s pour l'ensemble des envois directs. La valeur 0 désactive la limite.
- **Coupure** — LinkShare tente deux reconnexions, après 5 puis 10 secondes. Le destinataire confirme la nouvelle demande. Si nécessaire, renvoyer la même sélection inchangée depuis le même poste, dans le même ordre. En cas de perte de confirmation finale, vérifier le dossier reçu avant tout nouvel envoi.
- **Stockage** — Les blocs complets restent en clair sous %LOCALAPPDATA%\\LinkShare\\reprises. Prévoir la taille du lot sur le disque du profil et sur la destination. Le cache est retiré après vérification réussie ou corruption détectée. Pour supprimer les reprises abandonnées, désactiver le réseau et choisir Historique puis Purger les reprises.
- **Historique** — Les résultats des transferts directs sont conservés dans historique.db. Les 500 derniers sont affichés, y compris les refus. La colonne Octets indique la taille prévue du lot.
- **Windows** — Dans Historique, régler les notifications de session et activer le clic droit pour l'utilisateur courant. Conserver le dossier extrait à un emplacement fixe. Dans l'Explorateur, utiliser Envoyer avec LinkShare, éventuellement sous Afficher plus d'options. Le raccourci prépare la sélection sans l'envoyer. Retirer le clic droit avant de déplacer le programme. L'affichage des notifications dépend des réglages Windows.

## Envoyer directement des fichiers et des dossiers

1. Utiliser la v1.0.0 sur chaque PC et associer les postes dans Réseau comme décrit ci-dessous.
2. Dans Envoi direct, déposer la sélection dans la zone bleue ou utiliser les boutons Fichiers et Dossier. Tout le contenu des dossiers est inclus, y compris les fichiers cachés.
3. Cocher un ou plusieurs postes associés et cliquer sur Envoyer. LinkShare calcule les empreintes SHA-256, puis propose la sélection à chaque poste. Les chemins relatifs, tailles et empreintes sont communiqués au poste associé avant acceptation.
4. Chaque destinataire dispose de 170 secondes pour accepter et choisir un dossier. Refuser ou annuler ne bloque pas les autres postes. Un seul envoi entrant est traité à la fois sur chaque PC.
5. Suivre la progression, le débit moyen et le temps restant par poste. La confirmation finale indique que tous les fichiers ont été vérifiés et enregistrés dans un nouveau sous-dossier LinkShare daté. Si la confirmation se perd, vérifier le dossier avant de relancer.

Les lots sont limités à 10 000 éléments, 64 niveaux et 4 Mio de métadonnées. Les liens, jonctions et chemins en double sont refusés. Un arrêt brutal pendant la vérification peut laisser un dossier .partial. Les données reçues ne sont jamais ouvertes automatiquement.

## Associer deux postes

1. Sur les deux postes, ouvrir Réseau puis Activer le réseau. Le réseau reste désactivé à chaque lancement. N'activer que sur un réseau de confiance. Une seule instance par PC peut écouter.
2. Sélectionner la ligne sur A. L’adresse et le code du poste B sont renseignés. En saisie manuelle, entrer le DNS ou l’IP puis les 32 caractères affichés dans **Mon identité** sur B. **Copier mon code** facilite l’échange.
3. Vérifier les 32 caractères sur B avant de confirmer **Associer**. Refaire la manipulation sur B pour intégrer A. Une annonce seule ne prouve pas l’identité du poste.
4. Si la ligne est déjà enregistrée, cliquer sur **Tester**. Seul **En ligne · TLS** confirme la connexion. Si TCP est refusé, vérifier l’adresse et l’activation du réseau sur B. Si TLS reste non confirmé, vérifier que les deux codes sont enregistrés dans les profils actifs. En cas de code différent, vérifier les identités avant de révoquer. **Effacer** vide la saisie sans révoquer le poste.

La découverte diffuse une empreinte publique stable en clair toutes les cinq secondes sur UDP 47826. Le réseau peut ainsi reconnaître cette instance. Les annonces expirent après 16 secondes. Le contrôle de présence utilise TCP 47826 dans les deux sens, TLS 1.2 ou 1.3 et deux certificats dont les empreintes sont vérifiées. Il ne donne aucun droit sur les fichiers. En cas d'échec, vérifier l'adresse, les codes, les routes et les règles de pare-feu des profils concernés. La découverte ne traverse généralement pas les routeurs.

Chaque client conserve sa clé protégée par Windows dans identity.bin et ses associations dans peers.json. Pour changer d'adresse, associer le même code à la nouvelle adresse. En cas de renouvellement du certificat (validité de cinq ans), désactiver le réseau, sauvegarder puis retirer identity.bin, relancer et refaire les associations sur les autres postes après révocation de l'ancien code.

## Partages et copies

Partages locaux affiche les partages de dossiers du PC courant hors partages spéciaux. Selon les droits Windows, la liste détaillée peut être inaccessible.

Dans Copie SMB, déposer des fichiers individuels, puis choisir un dossier existant comme `\\serveur\partage`. Vérifier le chemin et cliquer sur Copier sans écraser. Les droits de la session Windows s'appliquent. Une interruption brutale peut laisser un fichier .partial.

## Validation sur deux postes

Sur un partage de test accessible en écriture, copier un fichier sans données sensibles. Comparer les empreintes avec Get-FileHash sur les deux postes. Relancer la copie et vérifier que le fichier existant est conservé. Vérifier également l'affichage à différentes échelles DPI et la lecture des partages en compte standard.
