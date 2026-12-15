# Utiliser LinkShare 0.1.1

Fermer la v0.1 avant le premier démarrage. Conserver une copie du dossier %LOCALAPPDATA%\LinkShare avant de changer de version.

## Inventaire

Au premier démarrage, LinkShare importe inventaire.xml dans inventaire.db dans le même dossier. Le XML reste intact. En cas d'erreur, corriger le fichier puis relancer. Après une migration réussie, les modifications sont enregistrées uniquement dans SQLite. Revenir à la v0.1 ne récupère donc pas les modifications ultérieures.

Dans Postes, remplir le client, le site et le nom DNS ou l'adresse IP. Pour changer de site, ouvrir Clients et sites et double-cliquer sur la ligne souhaitée. Tous les postes retire le filtre. Retirer une ligne modifie uniquement l'inventaire local.

Les données sont locales et en clair. Les filtres clients ne constituent pas une séparation des droits.

## Partages et copies

Partages locaux affiche les partages de dossiers du PC courant hors partages spéciaux. Selon les droits Windows, la liste détaillée peut être inaccessible.

Dans Transferts, déposer des fichiers individuels, puis choisir un dossier existant comme `\\serveur\partage`. Vérifier le chemin et cliquer sur Copier sans écraser. Les droits de la session Windows s'appliquent. Une interruption brutale peut laisser un fichier .partial.

## Validation sur deux postes

Sur un partage de test accessible en écriture, copier un fichier sans données sensibles. Comparer les empreintes avec Get-FileHash sur les deux postes. Relancer la copie et vérifier que le fichier existant est conservé. Vérifier également l'affichage à différentes échelles DPI et la lecture des partages en compte standard.
