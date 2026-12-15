# LinkShare 0.1.1 user guide

[Français](LISEZMOI.md)

Run LinkShare.exe from the extracted folder on Windows x64 with the .NET 10 Desktop Runtime. Keep the DLLs beside the executable. Close older versions and back up %LOCALAPPDATA%\LinkShare before upgrading. The interface uses French labels.

## Inventory

The first launch imports inventaire.xml into inventaire.db in the same directory. The original XML stays intact. If import fails, fix the XML and restart. Changes after import are stored only in SQLite and will not appear in version 0.1.

Under **Postes**, enter a client, site and DNS name or IP. Double-click a site in **Clients et sites** to filter the list. **Tous les postes** clears the filter. Removing a row affects only the local inventory. Data is stored locally in plain text. Client filters do not isolate access.

## Shares and copying

**Partages locaux** lists local folder shares except special shares. Windows permissions may restrict the detailed list.

In **Transferts**, drop individual files and select an existing folder such as \\server\share. Check the path before clicking **Copier sans écraser**. Windows session permissions apply. An interruption may leave a .partial file.

## Two-computer check

Copy a non-sensitive file to a writable test share. Compare Get-FileHash results on both computers. Copy again to confirm that the original stays intact. Check display scaling and share visibility as a standard user.
