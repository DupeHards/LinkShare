# LinkShare 0.2 user guide

[Français](LISEZMOI.md)

Run LinkShare.exe from the extracted folder on Windows x64 with the .NET 10 Desktop Runtime. Keep the DLLs beside the executable. Close older versions and back up %LOCALAPPDATA%\LinkShare before upgrading. The interface uses French labels.

## Pair computers

1. Open **Réseau → Activer le réseau** on both machines. Networking starts disabled. Enable it only on trusted networks. Only one listener can run per computer.
2. On the same IPv4 network select a discovered row. Across a VPN or router, enter a reachable IP address or DNS name manually.
3. Compare screens or use a trusted channel. On A enter the 32 characters shown in **Mon identité** on B and click **Associer**. Repeat in reverse. Discovery alone does not establish identity.
4. Wait for **En ligne · TLS**. To revoke trust, select the computer and click **Révoquer**. Authenticated presence should disappear on both sides, although discovery can still list it.

Discovery broadcasts a stable public fingerprint in clear text every five seconds on UDP 47826. This makes the instance recognizable. Entries expire after 16 seconds and usually stay within the subnet. Presence checks use TCP 47826 in both directions and TLS 1.2 or 1.3 with pinned certificates. Pairing grants no file permissions. Check addresses, codes, routes and firewall profiles if needed.

Windows protects the profile key in identity.bin. Associations in peers.json apply across all clients in that profile. Pair the same code again to change its address. To renew a five-year certificate, disable networking, back up and remove identity.bin, restart, revoke the old identity and pair again.

## Inventory

The first launch imports inventaire.xml into inventaire.db in the same directory. The original XML stays intact. If import fails, fix the XML and restart. Changes after import are stored only in SQLite and will not appear in version 0.1.

Under **Postes**, enter a client, site and DNS name or IP. Double-click a site in **Clients et sites** to filter the list. **Tous les postes** clears the filter. Removing a row affects only the local inventory. Data is stored locally in plain text. Client filters do not isolate access.

## Shares and copying

**Partages locaux** lists local folder shares except special shares. Windows permissions may restrict the detailed list.

In **Transferts**, drop individual files and select an existing folder such as \\server\share. Check the path before clicking **Copier sans écraser**. Windows session permissions apply. An interruption may leave a .partial file.

## Two-computer check

Copy a non-sensitive file to a writable test share. Compare Get-FileHash results on both computers. Copy again to confirm that the original stays intact. Check display scaling and share visibility as a standard user.
