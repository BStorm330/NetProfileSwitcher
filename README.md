# NetProfile Switcher

Save IPv4 settings (IP address, subnet mask, gateway, DNS, and adapter) as named profiles, then switch an adapter between them in one click. It's built for field work: plugging straight into a PLC, switch, camera or other device, then getting back on DHCP afterwards.

It's one portable `.exe` for Windows 10 and 11. There's no installer and no .NET to install.

## Features

- **Profiles:** static IP or DHCP, optional gateway, static or automatic DNS, notes, and an optional "remembered" adapter.
- **One-click apply:** double-click a profile, press Enter, or click **Apply to adapter**.
- **Live adapter view:** status, link speed, MAC address, DHCP or static, IP/mask, gateway, DNS and DHCP server. It refreshes on its own when adapters are plugged in or settings change.
- **Unplugged adapters:** these show their *saved* settings, and you can still apply profiles to them.
- **Export / import:** export one profile, a selection, or all of them to **CSV** (opens in Excel) or **JSON**. Import from CSV, JSON, or **Simple IP Config's `profiles.ini`**. You get a preview first and choose what to do about duplicate names.
- **Automatic backup:** after every change, a copy of all profiles goes to a folder you choose. Pick a OneDrive, Google Drive or Dropbox folder and you have an off-PC backup.
- **Tray menu:** apply any profile from the system tray. You can also minimize or close to the tray.
- **Desktop shortcuts:** a shortcut can apply a profile without opening the window.
- **Tools:** release/renew DHCP, flush DNS, and open Windows Network Connections.
- **Self-update:** *Help > Check for updates* downloads the newest GitHub release and swaps the exe in place.
- **Activity log:** *View > Activity log* (Ctrl+L) shows every command run and what Windows replied.

## Using it

1. Run `NetProfileSwitcher.exe`. Windows asks for admin rights, because changing IP settings needs them.
2. Pick the adapter at the top.
3. Fill in a profile and click **Save profile**. Or click **Copy from adapter** to save the adapter's current settings.
4. Select a profile and click **Apply to adapter**.

Tips:
- Type `/24` or `24` in the subnet box and it becomes `255.255.255.0`. If you leave the subnet empty, it fills in `255.255.255.0` for you.
- Leave the gateway blank for a direct cable to a device.
- Tick **Remember adapter** to tie a profile to one adapter. Choosing the profile then selects that adapter, and tray or shortcut applies go to it.

### Where profiles are stored

`profiles.json` and `settings.json` sit **next to the exe**, so the whole thing is portable on a USB stick. If that folder can't be written to, they go to `%APPDATA%\NetProfileSwitcher` instead. Each save also keeps the previous version as `profiles.json.bak`.

### Backup and restore (new PC, dead laptop…)

1. Go to *File > Backup & options*, click **Use OneDrive** (or **Browse…** to pick any synced folder), and click **OK**.
2. From then on, every change writes `NetProfileSwitcher-<PC name>.csv` to that folder. Each PC gets its own file, so several PCs can share one folder.
3. On a new PC, download the exe, then use *File > Import profiles…* and pick the backup file.

### Moving over from Simple IP Config

Use *File > Import profiles…* and choose Simple IP Config's `profiles.ini`. It's usually next to the old exe, or in `%LOCALAPPDATA%\Simple IP Config\`. Names, IPs, DNS, adapter names and memos all come across.

### CSV format

```
Name,IpMode,IpAddress,SubnetMask,Gateway,DnsMode,DnsPrimary,DnsSecondary,Adapter,Notes
Office DHCP,DHCP,,,,DHCP,,,Ethernet,Back to normal
Direct to device,Static,192.168.1.50,255.255.255.0,,Static,,,Ethernet,No router
```

- `IpMode` and `DnsMode` are `DHCP` or `Static`. If they're missing, a row with an IP address is treated as static.
- Import doesn't care about column order. It understands common header names (`IP`, `Subnet`, `Router`, `DNS1`, `Interface`, `Memo`…) and also reads `;`-separated files saved by European Excel.
- See [`docs/profiles-template.csv`](docs/profiles-template.csv) for a template you can fill in Excel and import in bulk.

### Command line

```
NetProfileSwitcher.exe --apply "Profile name" [--adapter "Ethernet 2"] [--quiet]
NetProfileSwitcher.exe --tray
```

`/set-config "Profile name"` works too, so shortcuts from Simple IP Config keep working once you point them at this exe. *Tools > Create desktop shortcut for profile* builds a shortcut for you.

## How settings are applied

The app runs Windows' own `netsh` (from System32), using the adapter's **interface number** rather than its name, so names with spaces, brackets or other languages can't break the command. After applying, it **reads the saved settings back from Windows** to confirm they took, so it doesn't depend on English error text. When switching back to DHCP, it first removes any leftover static default gateway.

## Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test tests/NetProfileSwitcher.Tests
dotnet publish src/NetProfileSwitcher -c Release -o publish
```

The single-file exe ends up in `publish\NetProfileSwitcher.exe`.

## Releasing an update

1. Commit your changes and push them to `main`.
2. Tag the commit and push the tag:

   ```powershell
   git tag v1.0.1
   git push origin v1.0.1
   ```

3. GitHub Actions builds, tests and publishes a Release with the exe attached. Each copy of the app finds it via *Check for updates* (and once a day at startup, if that's turned on).

The update check looks at the repository named in `UpdateRepository` in `src/NetProfileSwitcher/NetProfileSwitcher.csproj`. Change it there if the GitHub user or repository name differs.

## Notes

- The exe isn't code-signed, so the first run of a downloaded copy may show "Windows protected your PC". Click *More info > Run anyway*.
- Only IPv4 is handled (one address per adapter), like the tool that inspired it.
- Disabled adapters don't appear in the list. Enable them in Windows Network Connections (*Tools* menu) first.

## Credits

Inspired by [Simple IP Config](https://github.com/KurtisLiggett/Simple-IP-Config) by Kurtis Liggett. This is an independent re-implementation in C#/.NET; no code from that project is used.

## License

MIT, see [LICENSE](LICENSE).
