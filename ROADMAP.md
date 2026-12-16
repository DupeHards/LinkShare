# Feuille de route de LinkShare

L'objectif est de transférer des fichiers et d'administrer les partages SMB de plusieurs clients et sites depuis Windows. La v0.3 introduit l'envoi direct entre postes associés. La v0.5 ajoute la gestion des partages du poste local.

La v0.7 sépare les inventaires, associations et historiques par client. Elle permet de rechercher dans plusieurs sites et d’échanger les sites et équipements par JSON. Les droits Windows restent gérés par Windows.

## Versions

| Version | Objectif et critères de validation |
| --- | --- |
| 0.1 | Prototype WPF, inventaire XML, clients et sites, partages locaux, sélection et glisser-déposer vers SMB. |
| 0.1.1 | Séparer Desktop, Core et Tests. Migrer vers .NET 10 et SQLite, préserver le XML, moderniser la navigation et automatiser les contrôles Windows. Valider sur deux PC. |
| 0.2 | Découvrir les postes sur le réseau local, ajouter une IP ou un DNS sur réseau routé ou VPN, afficher la présence, gérer identité unique, appairage et chiffrement. |
| 0.3 | Envoyer directement fichiers et dossiers à plusieurs postes. Accepter ou refuser, choisir la destination, afficher progression, débit et temps restant, vérifier l'intégrité. |
| 0.4 | Pause et reprise, historique, file d'attente, débit global, notifications et menu Envoyer avec LinkShare. Valider sur deux PC avec une coupure réseau réelle. |
| 0.5 | Importer, créer, modifier et supprimer des partages. Gérer les droits SMB et NTFS, groupes Active Directory, droits effectifs et sauvegarde des configurations. |
| 0.5.1 | Interface française et anglaise, détection Windows, préférence mémorisée et navigation dans une seule fenêtre. |
| 0.6 | Monter des lecteurs sur les postes autorisés, choisir les lettres, gérer les conflits, la reconnexion, les déploiements groupés et différés. |
| 0.7 | Isoler les données par client, organiser sites et équipements, filtrer, rechercher, importer et exporter les configurations. |
| 0.8 | Déployer un service Windows avec démarrage automatique, administration autorisée sans session ouverte, installation GPO et mises à jour. |
| 0.9 | Centraliser supervision, rôles, certificats, journaux, sauvegarde et restauration avec un serveur facultatif. |
| 1.0 | Valider sécurité, performances et stabilité, signer les installateurs EXE et MSI, fournir mises à jour, guides et releases GitHub. |

## Validation de 1.0 RC1

La préversion non signée fournit trois formats x64, un contrôle SHA-256 manuel et deux guides. Le workflow teste les copies, le transport TLS, les rôles, la restauration, le service, le cycle SMB et les installateurs. Avant la version stable, signer avec un certificat éditeur, valider les mises à niveau, les politiques de domaine et les performances entre machines physiques, puis documenter les systèmes testés.

## Préversion 1.0.1

La version 1.0.1 intègre le correctif d’association testé sur deux postes. La sélection reste lisible et les contrôles distinguent les erreurs DNS, TCP et TLS. L’EXE et le MSI conservent leurs identifiants de mise à niveau. La signature éditeur reste à réaliser.

## Cibles et architecture

Tester Windows 10 et 11 x64 et Windows Server avec interface graphique. Documenter les éditions et versions effectivement validées avant diffusion. Le fonctionnement local doit rester possible sans serveur central.

Desktop porte l'interface et Core les règles communes. Depuis la v0.8, Agent assure le diagnostic hors session. Les administrateurs autorisés utilisent les services et journaux Windows. La GPO installe et met à jour l’agent. Depuis la v0.9, la page Serveur central regroupe les fonctions de supervision. Le serveur facultatif sépare les données par client et conserve les droits en vigueur lors de la restauration des diagnostics.

Suivre les tâches dans les issues, les regrouper par jalon de version et examiner chaque évolution par pull request. Ne pas publier de données clients dans les tests ou les tickets.

## LinkShare 1.0 · v1.0.0

La première version officielle reprend les fonctionnalités et le correctif réseau de la préversion 1.0.1. La version technique des installateurs Windows est 1.0.1.1 pour assurer la mise à niveau. La signature éditeur reste à réaliser.
