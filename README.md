# LinkShare

**File transfers and SMB management for Windows**  
**Transfert de fichiers et gestion des partages SMB sous Windows**

[Download v1.0.0 · Télécharger](https://github.com/DupeHards/LinkShare/releases/tag/v1.0.0) · [English guide](https://github.com/DupeHards/LinkShare/blob/v1.0.0/LISEZMOI.en.md) · [Guide français](https://github.com/DupeHards/LinkShare/blob/v1.0.0/LISEZMOI.md) · [Source v1.0.0](https://github.com/DupeHards/LinkShare/tree/v1.0.0)

> **v1.0.0 · Unsigned release / Version non signée**  
> Windows x64 · .NET Desktop Runtime 10 · English / Français

| Download | English | Français |
| --- | --- | --- |
| [**EXE**](https://github.com/DupeHards/LinkShare/releases/download/v1.0.0/LinkShare-1.0.0-win-x64.exe) | Install on one PC | Installer sur un poste |
| [**MSI**](https://github.com/DupeHards/LinkShare/releases/download/v1.0.0/LinkShare-1.0.0-win-x64.msi) | Deploy across managed PCs | Déployer sur un parc informatique |
| [**ZIP**](https://github.com/DupeHards/LinkShare/releases/download/v1.0.0/LinkShare-1.0.0-win-x64.zip) | Extract and run without installation | Extraire et lancer sans installation |
| [SHA256SUMS.txt](https://github.com/DupeHards/LinkShare/releases/download/v1.0.0/SHA256SUMS.txt) | Check file integrity | Vérifier l’intégrité du fichier |

**Upgrading?** Use the same package type. Windows may show installer build 1.0.1.1 so the previous 1.0.1 preview can be upgraded.

**Mise à jour** — Gardez le même format. Windows peut afficher le numéro technique 1.0.1.1 pour permettre la mise à niveau de la préversion 1.0.1.

## English

LinkShare lets you send files and folders directly between Windows PCs and manage shared folders across multiple sites. You can use it without a central server.

- **Transfer files** over an encrypted connection. Recipients approve each transfer. Interrupted transfers can resume, and LinkShare checks file integrity with SHA-256.
- **Manage Windows shares** and SMB or NTFS permissions. Map network drives on one PC or several paired computers.
- **Organize equipment** by client and site. Search inventories and import or export configurations.
- **Monitor computers** with the optional Windows service and central server. Review diagnostics, manage certificate-based access and back up reports.

### Send your first folder

1. Install .NET Desktop Runtime 10 x64 and choose one LinkShare package above. For the ZIP, extract all files before running `LinkShare.exe`.
2. Open **Network** on both PCs and enable networking. Select the other PC, compare its full code with **My identity** on its screen, then confirm **Pair** on both PCs.
3. Once both show **Online · TLS**, open **Direct transfer**, select the destination and send a folder. The recipient chooses where to save it.

Already paired? Select the saved computer and click **Test** to check the connection.

## Français

LinkShare permet d’envoyer des fichiers et des dossiers directement entre PC Windows et de gérer les dossiers partagés de plusieurs sites. Vous pouvez l’utiliser sans serveur central.

- **Transférer des fichiers** sur une connexion chiffrée, avec accord du destinataire, reprise après interruption et vérification de l’intégrité par SHA-256.
- **Administrer les partages Windows** et les autorisations SMB ou NTFS. Monter des lecteurs réseau sur un ou plusieurs postes associés.
- **Organiser les équipements** par client et par site. Rechercher dans les inventaires, importer ou exporter les configurations.
- **Superviser les postes** avec le service Windows et le serveur central facultatifs. Consulter les diagnostics, gérer les accès par certificat et sauvegarder les rapports.

### Envoyer un premier dossier

1. Installez .NET Desktop Runtime 10 x64 et choisissez un seul des trois formats ci-dessus. Pour le ZIP, extrayez tous les fichiers avant de lancer `LinkShare.exe`.
2. Sur les deux PC, ouvrez **Réseau** et activez-le. Sélectionnez l’autre poste, comparez son code complet avec **Mon identité** sur son écran, puis confirmez **Associer** de chaque côté.
3. Lorsque les deux postes affichent **En ligne · TLS**, ouvrez **Envoi direct**, sélectionnez le destinataire et envoyez un dossier. Le destinataire choisit où l’enregistrer.

Les postes sont déjà associés ? Sélectionnez le poste enregistré et cliquez sur **Tester** pour vérifier la connexion.

---

**Source code / Code source**  
The default branch still contains the original prototype. To build v1.0.0, use the [v1.0.0 tag](https://github.com/DupeHards/LinkShare/tree/v1.0.0) with the .NET 10 SDK and run `.\build.ps1` on Windows x64.

La branche par défaut contient encore le prototype initial. Pour compiler la version publiée, utilisez le [code de la v1.0.0](https://github.com/DupeHards/LinkShare/tree/v1.0.0) avec le SDK .NET 10 et lancez `.\build.ps1` sous Windows x64.
