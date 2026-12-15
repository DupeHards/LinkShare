# LinkShare 0.7 user guide

[Français](LISEZMOI.md)

Run LinkShare.exe from the extracted folder on Windows x64 with the .NET 10 Desktop Runtime. Keep the DLLs beside the executable. Close older versions and back up %LOCALAPPDATA%\LinkShare before upgrading. Choose **Auto**, **Français** or **English** at the bottom of the sidebar. Auto follows the Windows display language at startup and when selected. French variants use French. All other languages use English. The app saves the choice in %LOCALAPPDATA%\\LinkShare\\language.txt and updates the current screen immediately.

Share administration, permission levels, pending batches and confirmations appear in the main window. Windows file pickers and system messages follow your system settings.

## Clients, sites and equipment

Close LinkShare and back up %LOCALAPPDATA%\LinkShare before upgrading. The first launch copies computers from the legacy SQLite inventory into separate client databases. Later edits stay in the new databases. The Local profile retains the shared 0.6 identity, pairings, queues and history. Its name gets a suffix if Local already exists.

1. In **Clients and sites**, add or select a client and open it. Check the active name in the sidebar. Switching stops networking. Enable networking and pair computers again in each new profile.
2. Add a site even if it is empty. Renaming updates its equipment. Move all equipment before removing a site.
3. In **Equipment**, enter a site, DNS name, IP or SMB path, type and optional label. Change a row’s site to move it. For shares, prepare the mapping to fill in the Network drives page.
4. Combine search terms with an exact site and a type filter. Select **All clients** to broaden the search. Open the relevant client before editing.
5. Export JSON to a new file to save only the active client’s sites and equipment. To import, open or create a client with the same name. Identical rows are skipped. Conflicting addresses at the same site cancel the entire merge. Protect the plain text file as it may contain network paths.

Profiles separate data within LinkShare. Anyone using the same Windows account can open any profile. Mapped drives belong to the session and shares belong to the machine. Language is shared. JSON excludes keys, pairings, permissions and history.

## Deploy network drives

1. Run LinkShare 0.7 in each user's normal Windows session. Drives mapped in an elevated session may be invisible in regular Explorer. For remote deployment, enable networking and pair the computers. Local mapping works with LinkShare networking disabled.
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

1. Use version 0.7 on both computers and pair them as described below.
2. In **Direct transfer**, drop items onto the blue area or use **Files** and **Folder**. Folders include hidden files.
3. Select paired recipients and click **Send**. LinkShare calculates SHA-256 hashes and sends relative paths, sizes and hashes before approval.
4. Each recipient has 170 seconds to accept and choose a destination. Refusing does not affect other recipients. Each computer handles one incoming batch at a time.
5. Check progress, average speed and remaining time per computer. Final confirmation means every file was verified and saved in a new dated LinkShare subfolder. Check that folder before retrying if confirmation was lost.

Each batch supports 10,000 entries, 64 levels and 4 MiB of metadata. Links, junctions and duplicate paths are rejected. An abrupt shutdown may leave a .partial folder. Received files never open automatically.

## Pair computers

1. Open **Network → Enable networking** on both machines. Networking starts disabled. Enable it only on trusted networks. Only one listener can run per computer.
2. On the same IPv4 network select a discovered row. Across a VPN or router, enter a reachable IP address or DNS name manually.
3. Compare screens or use a trusted channel. On A enter the 32 characters shown in **My identity** on B and click **Pair**. Repeat in reverse. Discovery alone does not establish identity.
4. Wait for **Online · TLS**. To revoke trust, select the computer and click **Revoke selected**. Authenticated presence should disappear on both sides, although discovery can still list it.

Discovery broadcasts a stable public fingerprint in clear text every five seconds on UDP 47826. This makes the instance recognizable. Entries expire after 16 seconds and usually stay within the subnet. Presence checks use TCP 47826 in both directions and TLS 1.2 or 1.3 with pinned certificates. Pairing grants no file permissions. Check addresses, codes, routes and firewall profiles if needed.

Windows protects the profile key in identity.bin. Each client has its own peers.json. Pair the same code again to change its address. To renew a five-year certificate, disable networking, back up and remove identity.bin, restart, revoke the old identity and pair again.

## Shares and copying

**Local shares** lists local folder shares except special shares. Windows permissions may restrict the detailed list.

In **SMB copy**, drop individual files and select an existing folder such as \\server\share. Check the path before clicking **Copy without overwriting**. Windows session permissions apply. An interruption may leave a .partial file.

## Two-computer check

Copy a non-sensitive file to a writable test share. Compare Get-FileHash results on both computers. Copy again to confirm that the original stays intact. Check display scaling and share visibility as a standard user.
