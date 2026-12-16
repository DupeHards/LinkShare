# LinkShare 1.0.0 user guide

[Français](LISEZMOI.md)

Run LinkShare.exe from the extracted folder on Windows x64 with the .NET 10 Desktop Runtime. Keep the DLLs beside the executable. Close older versions and back up %LOCALAPPDATA%\LinkShare before upgrading. Choose **Auto**, **Français** or **English** at the bottom of the sidebar. Auto follows the Windows display language at startup and when selected. French variants use French. All other languages use English. The app saves the choice in %LOCALAPPDATA%\\LinkShare\\language.txt and updates the current screen immediately.

Share administration, permission levels, pending batches and confirmations appear in the main window. Windows file pickers and system messages follow your system settings.

## Install or update 1.0.0

This Windows x64 release is **unsigned**. Use only files from the [GitHub release](https://github.com/DupeHards/LinkShare/releases/tag/v1.0.0) and follow your organization's security policies. Keep Windows protections enabled.

Windows may show installer build 1.0.1.1 to allow upgrades from the 1.0.1 preview. The release version is v1.0.0.

1. Install .NET Desktop Runtime 10 x64. Close LinkShare and back up %LOCALAPPDATA%\LinkShare. For the optional server, stop the process and back up its configuration, keys and data folder separately.
2. Choose **one format**. The EXE installs for the machine with a Start menu shortcut. The MSI deploys the same files for managed installation. For portable use, extract the complete ZIP into a new folder and run LinkShare.exe. Neither installer activates the service or server.
3. For unattended installation run `msiexec.exe /i LinkShare-1.0.0-win-x64.msi /qn /norestart` or `LinkShare-1.0.0-win-x64.exe /quiet /norestart` as administrator. Use the same format for upgrades. Remove through Windows Installed apps. User profiles and the separately deployed service remain available.
4. Open GitHub under **Updates** and download the package and SHA256SUMS.txt. Paste the 64 characters from the matching line, then select **Verify file**. Do not install on mismatch. Before first use, you can also run `Get-FileHash .\LinkShare-1.0.0-win-x64.exe` in PowerShell. This detects content differences without authenticating the publisher.
5. To roll back, remove this release, reinstall the earlier version and restore its profile backup. Disable Explorer integration before moving the program and enable it again afterwards.

During an SMB copy, **Cancel copy** stops the current operation and keeps previously completed files. Incomplete temporary files are removed.

## Optional central server

With no configuration, LinkShare and the Windows service operate locally. The server receives diagnostic reports and manages monitoring permissions. Transferred files and passwords stay off the server.

### Prepare the server

1. Install ASP.NET Core Runtime 10 x64 on the host. Place the Server folder in a protected location. Use a dedicated account with read access to the server private key and write access to the data directory. The console server runs while its process remains open.
2. Use separate certificates with private keys and explicit enhanced key usage. The server needs **Server Authentication** in Local Computer → Personal. Each operator needs **Client Authentication** in Current User → Personal. Each agent needs **Client Authentication** in Local Computer → Personal with private key read access for LocalService.
3. Run `.\Certificates.ps1` for the user and `.\Certificates.ps1 -Machine` for the computer from the package root. Verify the 64-character SHA-256 fingerprints through an independent channel. Trust relies on exact fingerprints, validity dates and purpose. LinkShare does not validate the PKI chain, DNS name or revocation lists. Explicitly revoke compromised fingerprints.
4. Copy Server/server.example.json to a private server.json. Set Listen to a local interface IP (127.0.0.1 for loopback only), Port, ServerPin and BackupKey using the output of `.\Server\LinkShare.Server.exe --key`. Under Clients, map each exact profile name to its initial administrator certificate fingerprint. Keep an offline copy of the key and restrict access to server.json and its adjacent data directory containing live plaintext state.
5. Run `.\Server\LinkShare.Server.exe "C:\LinkShareConfig\server.json"` with your chosen path. Limit network access to authorized computers. Restart after config changes. Replace the owner's fingerprint in the file to rotate the initial administrator. When renewing the server certificate, update ServerPin on all clients as well.

### Connect computers

Under **Central server**, select the correct client in the sidebar and enter the HTTPS address (for example https://server.example:47829), server fingerprint and operator fingerprint. **Refresh** saves these settings on success. **Forget connection** removes local settings. The dashboard shows the latest report per reporting agent and flags delays over 35 minutes. Refresh to see new reports.

Enter a fingerprint and label, then select **Agent** (submit only), **Reader** (dashboard) or **Administrator** (access, audit and backups). For client certificate rotation, authorize and test the new certificate before revoking the old one. Grants apply to one space and do not change Windows permissions. Expiry is recorded after first use.

For each agent, use Group Policy to set the Central string value under `HKLM\SOFTWARE\Policies\LinkShare` in the 64-bit registry view. Replace the placeholders using that computer’s own certificate fingerprint.

```json
{"Url":"https://server.example:47829","ServerPin":"SERVER_SHA256","ClientPin":"AGENT_SHA256","Client":"Local"}
```

The next diagnostic uses this configuration. Transmission failures generate event 802. Remove the value to resume local-only operation. Missed reports are not replayed.

### Audit and recovery

The server keeps 2,000 operations per client and displays the latest 250. AES-256-GCM protects .lsb archives. An hourly check creates a snapshot if none exists for the UTC day and keeps the most recent 60. **Back up** creates one immediately. Copy archives off the host regularly.

Select a snapshot and choose **Restore diagnostics**. A safety snapshot is created first. Restoration replaces reports for still-authorized agents and merges audit entries while preserving current permissions. After server loss, recover the original configuration and key, recreate verified grants and place the archives in the client’s data subfolder (SHA-256 of its UTF-8 name). Windows private keys and user files require separate backups.

## Windows service and Group Policy deployment

The optional LinkShareAgent starts automatically as LocalService. Without a signed-in user it records the agent version, Windows uptime, free system disk space and SMB service status. Reports go to the Application log at startup, every 15 minutes and on request (source LinkShareAgent, event 800, error 801).

### Pilot installation

1. Install .NET Desktop Runtime 10 x64. Extract the complete ZIP into a write-protected location and verify the source of the package and script. The package is unsigned. Follow your domain signing policy.
2. Obtain the 64 characters from SHA256.txt on the trusted copy. In Windows PowerShell 5.1 x64, run `.\Deploy.ps1 -ManifestHash HASH -VerifyOnly` in the extracted folder, replacing HASH. Run again as administrator without `-VerifyOnly` to install the agent. The hash covers the agent file manifest. It does not authenticate the deployment script or its origin.
3. In **Windows service**, leave the computer blank for this PC. Select **Status**, then **Latest report**. Check the timestamp. For another computer enter a DNS name or IPv4 from the active client inventory. The current Windows account needs appropriate rights and remote access to the Service Control Manager and Application log. LinkShare inventory and pairing grant no permissions.
4. Restart the pilot computer. Before sign-in, use another authorized workstation to verify automatic startup, request diagnostics and confirm a new report appears.

### Deployment and updates

- Publish each release in a separate directory readable by computer accounts and writable only by trusted administrators. Keep Deploy.ps1, Manifest.txt and AgentPayload together. Ensure that networking and the runtime are available at startup.
- Link the GPO to a pilot OU first. Under **Computer Configuration → Policies → Windows Settings → Scripts (Startup/Shutdown) → Startup → PowerShell Scripts**, assign the UNC path to Deploy.ps1 and set `-ManifestHash HASH` using the approved value in the GPO. Do not fetch this value dynamically from the share at boot.
- Change the path and hash together for updates. At boot, identical packages keep the running process. New packages are checked before switching. If startup fails the script attempts to restart the previous version. To roll back, reassign the previous path and hash.
- Remove the installation assignment before running `.\Deploy.ps1 -Uninstall` as administrator or as a startup script. Version folders under Program Files, event source and logs are retained.
- The script installs only the agent. LinkShare.exe remains portable. Transfers requiring consent, interactive share management and personal drive mappings remain in the user session. The agent accepts no arbitrary commands.

## Clients, sites and equipment

Close LinkShare and back up %LOCALAPPDATA%\LinkShare before upgrading. The first launch copies computers from the legacy SQLite inventory into separate client databases. Later edits stay in the new databases. The Local profile retains the shared 0.6 identity, pairings, queues and history. Its name gets a suffix if Local already exists.

1. In **Clients and sites**, add or select a client and open it. Check the active name in the sidebar. Switching stops networking. Enable networking and pair computers again in each new profile.
2. Add a site even if it is empty. Renaming updates its equipment. Move all equipment before removing a site.
3. In **Equipment**, enter a site, DNS name, IP or SMB path, type and optional label. Change a row’s site to move it. For shares, prepare the mapping to fill in the Network drives page.
4. Combine search terms with an exact site and a type filter. Select **All clients** to broaden the search. Open the relevant client before editing.
5. Export JSON to a new file to save only the active client’s sites and equipment. To import, open or create a client with the same name. Identical rows are skipped. Conflicting addresses at the same site cancel the entire merge. Protect the plain text file as it may contain network paths.

Profiles separate data within LinkShare. Anyone using the same Windows account can open any profile. Mapped drives belong to the session and shares belong to the machine. Language is shared. JSON excludes keys, pairings, permissions and history.

## Deploy network drives

1. Run LinkShare 1.0.0 in each user's normal Windows session. Drives mapped in an elevated session may be invisible in regular Explorer. For remote deployment, enable networking and pair the computers. Local mapping works with LinkShare networking disabled.
2. Open **Network drives** and enter a path such as `\\server\team`, or copy one from Local shares. Each target must be able to reach the SMB server with its own share and NTFS permissions. LinkShare does not send passwords.
3. Pick D through Z or leave the letter blank. Automatic assignment reuses the same mapping or searches from Z down to D on each target. Select **Reconnect at sign-in** to save the mapping in the Windows profile.
4. Select this computer or multiple paired computers, click **Map drive** and check the inline confirmation. Each remote user approves the share and letter before any change. Check each result. Conflicts preserve existing drives. Disconnect and remap to change persistence.
5. To **Disconnect**, enter the matching letter and path. Click a local mapping to fill the fields. Disconnecting also removes the reconnect setting without deleting server files or forcibly closing open files.

The per-computer queue and results are stored in %LOCALAPPDATA%\LinkShare\drives.json. Deferred requests resume when both apps are open, networking is enabled and the peer authenticates. Select a row for details or **Cancel pending**. If the result is unknown after a drop, check the target before using **Retry**. To reconnect an unavailable saved drive, select its entry and map it again when the server is reachable.

## Manage local SMB shares

1. Select **Local shares**. This manages the current machine regardless of the client filter. If permissions are insufficient, close the app and run LinkShare.exe as administrator for the operation. Return to a standard session afterwards.
2. **Import local shares** records existing configurations in a local catalog and saves a dated snapshot. A read failure stops the import. The list always shows live Windows shares. Special shares are excluded.
3. Choose **+ New**. Enter a share name, an existing folder on a fixed local drive and a Windows user or group. Enter COMPUTER\\name or DOMAIN\\name and click **Resolve**. Check the security identifier. Active Directory requires domain connectivity. Select Read, Change or Full control. **Create share** grants only that account the initial SMB permission and leaves NTFS unchanged.
4. Select a share to edit its description or permissions. **Apply SMB** and **Apply NTFS** replace explicit allow entries for the selected account on that layer. Removing them preserves deny entries, inherited rules and group rights. The NTFS inheritance option applies to inheriting descendants. Replacing an existing inheritable rule can also remove rights from descendants.
5. Enter a user for **Effective access**. Windows Authz estimates share and root folder permissions and shows their intersection. Group resolution, logon tokens, policies and individual file permissions may change actual access. Test with the target account. Use groups to assign permissions.
6. **Remove share** disconnects clients and keeps the folder and files. To rename or relocate a share, create a new one. Reserved names and names ending in $ cannot be edited.

**Export configuration** saves the selected configuration as JSON. Before a change or deletion, LinkShare saves a snapshot under %LOCALAPPDATA%\\LinkShare\\SMB for the account running the manager. **Open backups** opens this folder. Snapshots contain names, paths, descriptions, connection limits and root SMB and NTFS security descriptors in SDDL. Keep them private. They do not include file contents or child permissions. Automatic restore is not included.

## Manage transfers

- **Queue** — While a batch is running, select more items and choose **Add to queue**. Click the counter to see upcoming batches. Batches run in order, with up to four recipients at once. The queue stays in memory for this session.
- **Pause** stops outgoing data and subsequent batches. **Resume** resumes the TLS session. Approval, preparation and final verification can continue during a pause.
- **Total limit in KiB/s** sets the shared upload limit. Enter 1024 for 1 MiB/s or 0 for unlimited, then click **Apply**.
- **Reconnection** — After a drop, LinkShare retries after 5 and 10 seconds. The recipient confirms again. If needed, resend the same unchanged selection in the same order from the same computer. Check the destination first if final confirmation was lost.
- **Storage** — Completed blocks remain unencrypted in %LOCALAPPDATA%\LinkShare\reprises. Allow space for the batch on both the profile drive and the destination. Verification or detected corruption clears the cache. To remove abandoned partial transfers, disable networking, then use **History → Clear resume cache**.
- **History** shows the last 500 direct transfer results from historique.db, including refusals. Bytes shows the intended batch size.
- **Windows integration** — In History, configure session notifications and select **Enable context menu** for the current user. Keep the app in a fixed folder. In Explorer, select **Send with LinkShare**, under Show more options if needed. This prepares a selection without sending it. Remove the menu entry before moving the app. Windows notification settings apply.

## Send files and folders directly

1. Use version 1.0.0 on both computers and pair them as described below.
2. In **Direct transfer**, drop items onto the blue area or use **Files** and **Folder**. Folders include hidden files.
3. Select paired recipients and click **Send**. LinkShare calculates SHA-256 hashes and sends relative paths, sizes and hashes before approval.
4. Each recipient has 170 seconds to accept and choose a destination. Refusing does not affect other recipients. Each computer handles one incoming batch at a time.
5. Check progress, average speed and remaining time per computer. Final confirmation means every file was verified and saved in a new dated LinkShare subfolder. Check that folder before retrying if confirmation was lost.

Each batch supports 10,000 entries, 64 levels and 4 MiB of metadata. Links, junctions and duplicate paths are rejected. An abrupt shutdown may leave a .partial folder. Received files never open automatically.

## Pair computers

1. Open **Network → Enable networking** on both machines. Networking starts disabled. Enable it only on trusted networks. Only one listener can run per computer.
2. Select the row on A to populate the address and code for B. For manual pairing enter the DNS name or IP and the 32 characters shown under **My identity** on B. Use **Copy my code** to share the value.
3. Compare all 32 characters on B before confirming **Pair**. Repeat on B for A. Discovery alone does not establish identity.
4. For a saved entry choose **Test**. Only **Online · TLS** confirms connectivity. If TCP is refused, check the address and enable networking on B. If TLS remains unconfirmed, check that each active profile has saved the other computer’s code. For a mismatch verify identities before revoking. **Clear** empties the form without revoking access.

Discovery broadcasts a stable public fingerprint in clear text every five seconds on UDP 47826. This makes the instance recognizable. Entries expire after 16 seconds and usually stay within the subnet. Presence checks use TCP 47826 in both directions and TLS 1.2 or 1.3 with pinned certificates. Pairing grants no file permissions. Check addresses, codes, routes and firewall profiles if needed.

Windows protects the profile key in identity.bin. Each client has its own peers.json. Pair the same code again to change its address. To renew a five-year certificate, disable networking, back up and remove identity.bin, restart, revoke the old identity and pair again.

## Shares and copying

**Local shares** lists local folder shares except special shares. Windows permissions may restrict the detailed list.

In **SMB copy**, drop individual files and select an existing folder such as \\server\share. Check the path before clicking **Copy without overwriting**. Windows session permissions apply. An interruption may leave a .partial file.

## Two-computer check

Copy a non-sensitive file to a writable test share. Compare Get-FileHash results on both computers. Copy again to confirm that the original stays intact. Check display scaling and share visibility as a standard user.
