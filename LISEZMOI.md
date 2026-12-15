# Utiliser LinkShare 0.3

## Envoyer directement des fichiers et des dossiers

1. Utiliser la v0.3 sur chaque PC et associer les postes dans Réseau comme décrit ci-dessous.
2. Dans Envoi direct, déposer la sélection dans la zone bleue ou utiliser les boutons Fichiers et Dossier. Tout le contenu des dossiers est inclus, y compris les fichiers cachés.
3. Cocher un ou plusieurs postes associés et cliquer sur Envoyer. LinkShare calcule les empreintes SHA-256, puis propose la sélection à chaque poste. Les chemins relatifs, tailles et empreintes sont communiqués au poste associé avant acceptation.
4. Chaque destinataire dispose de trois minutes pour accepter et choisir un dossier. Refuser ou annuler ne bloque pas les autres postes. Un seul envoi entrant est traité à la fois sur chaque PC.
5. Suivre la progression, le débit moyen et le temps restant par poste. La confirmation finale indique que tous les fichiers ont été vérifiés et enregistrés dans un nouveau sous-dossier LinkShare daté. Si la confirmation se perd, vérifier le dossier avant de relancer.

Les lots sont limités à 10 000 éléments, 64 niveaux et 4 Mio de métadonnées. Les liens, jonctions et chemins en double sont refusés. Quatre destinataires au maximum sont servis en parallèle. Après une coupure, relancer le lot. Un arrêt brutal peut laisser un dossier .partial. Les données reçues ne sont jamais ouvertes automatiquement.

## Associer deux postes

1. Sur les deux postes, ouvrir Réseau puis Activer le réseau. Le réseau reste désactivé à chaque lancement. N'activer que sur un réseau de confiance. Une seule instance par PC peut écouter.
2. Sur le même réseau IPv4, attendre une annonce puis sélectionner la ligne pour renseigner l'adresse. Sur un VPN ou un réseau routé, renseigner directement l'IP ou le nom DNS joignable depuis l'autre côté.
3. Comparer les écrans ou utiliser un canal de confiance. Sur A, saisir les 32 caractères affichés dans Mon identité sur B. Cliquer sur Associer. Faire l'inverse sur B. Ne jamais se fier à une annonce pour authentifier un poste.
4. Attendre la mention En ligne · TLS. Pour tester la révocation, sélectionner un poste associé, cliquer sur Révoquer et vérifier que la présence authentifiée disparaît aussi sur l'autre écran. La ligne peut rester détectée.

La découverte diffuse une empreinte publique stable en clair toutes les cinq secondes sur UDP 47826. Le réseau peut ainsi reconnaître cette instance. Les annonces expirent après 16 secondes. Le contrôle de présence utilise TCP 47826 dans les deux sens, TLS 1.2 ou 1.3 et deux certificats dont les empreintes sont vérifiées. Il ne donne aucun droit sur les fichiers. En cas d'échec, vérifier l'adresse, les codes, les routes et les règles de pare-feu des profils concernés. La découverte ne traverse généralement pas les routeurs.

Chaque profil Windows conserve sa clé protégée par Windows dans identity.bin et ses associations dans peers.json, dans le dossier LinkShare des données locales. Les associations sont communes aux clients de ce profil. Pour changer d'adresse, associer le même code à la nouvelle adresse. En cas de renouvellement du certificat (validité de cinq ans), désactiver le réseau, sauvegarder puis retirer identity.bin, relancer et refaire les associations sur les autres postes après révocation de l'ancien code.

Fermer la v0.1 avant le premier démarrage. Conserver une copie du dossier %LOCALAPPDATA%\LinkShare avant de changer de version.

## Inventaire

Au premier démarrage, LinkShare importe inventaire.xml dans inventaire.db dans le même dossier. Le XML reste intact. En cas d'erreur, corriger le fichier puis relancer. Après une migration réussie, les modifications sont enregistrées uniquement dans SQLite. Revenir à la v0.1 ne récupère donc pas les modifications ultérieures.

Dans Postes, remplir le client, le site et le nom DNS ou l'adresse IP. Pour changer de site, ouvrir Clients et sites et double-cliquer sur la ligne souhaitée. Tous les postes retire le filtre. Retirer une ligne modifie uniquement l'inventaire local.

Les données sont locales et en clair. Les filtres clients ne constituent pas une séparation des droits.

## Partages et copies

Partages locaux affiche les partages de dossiers du PC courant hors partages spéciaux. Selon les droits Windows, la liste détaillée peut être inaccessible.

Dans Copie SMB, déposer des fichiers individuels, puis choisir un dossier existant comme `\\serveur\partage`. Vérifier le chemin et cliquer sur Copier sans écraser. Les droits de la session Windows s'appliquent. Une interruption brutale peut laisser un fichier .partial.

## Validation sur deux postes

Sur un partage de test accessible en écriture, copier un fichier sans données sensibles. Comparer les empreintes avec Get-FileHash sur les deux postes. Relancer la copie et vérifier que le fichier existant est conservé. Vérifier également l'affichage à différentes échelles DPI et la lecture des partages en compte standard.
