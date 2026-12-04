<img src="Envigma.Wpf/Assets/logo-256.png" alt="Envigma's icon: an Enigma cipher rotor with an E at its hub" width="96">

# Envigma

*env* + *Enigma*: your environment variables, kept a mystery, and encrypted when they travel.

A small Windows tool (.NET 10, WPF) for the **user environment variables** that hold tokens and secrets,
such as the deploy tokens that scripts and Claude Code read. You can:

- see which variables you have, and check whether a name exists (type it in the search box);
- add a variable, give it a value (typed, pasted or **generated**), change it, delete it;
- **copy** a variable to a new name with the same value and notes (say, a second test setup), or
  **rename** it: the copy is written first, then the old one is deleted;
- show a value for 15 seconds, or **copy** it without it landing in the clipboard history;
- note **where each value is used** (projects, installations, servers) and add notes;
- **export** variables to an encrypted file for a colleague, who **imports** it with Envigma;
- **clear the clipboard and the clipboard history** with one button.

It needs no administrator rights: user variables live under `HKEY_CURRENT_USER\Environment`.

## What "safe" means here

Envigma keeps **no copy of any value**. It reads a value from Windows only at the moment you show, copy or
export it, and its notes file (`%APPDATA%\Envigma\variables.json`) holds names, "used in", notes and dates,
never values.

The values themselves stay where Windows keeps every user variable: as plain text in the registry, and in the
environment of every program you start. Any program running as you can read them, as it could before.
Envigma manages them; it is not a vault.

What it adds:

| | |
|---|---|
| **Hidden by default** | Values show as dots. *Show* reveals one for 15 seconds, and meanwhile the window is left out of screenshots and screen sharing (Teams and Zoom show it black). |
| **Clipboard** | *Copy* marks the data so Windows keeps it out of the clipboard history (Win+V) and the cloud clipboard (`ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory = 0`, `CanUploadToCloudClipboard = 0`, the flags password managers use). The value comes off the clipboard after 30 seconds, or when Envigma closes. |
| **Clear clipboard** | Empties the clipboard and asks Windows to clear the clipboard history, for copies made elsewhere (browser, chat, mail). Windows keeps pinned items. |
| **Fingerprint** | Each value shows its length and a fingerprint: the first 4 bytes of the SHA-256 of the trimmed value, as 8 hex digits. Two people compare fingerprints to check they hold the same value without showing it. |
| **Shared values** | A warning when two of your variables hold the same value, because a new value in one leaves the old value in the other. |

### Fingerprint without Envigma

```powershell
$v = [Environment]::GetEnvironmentVariable('NAME', 'User').Trim()
-join ([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($v))[0..3] | ForEach-Object { $_.ToString('X2') })
```

## After a change

Envigma writes the registry and tells Windows that the environment changed (the same `WM_SETTINGCHANGE`
broadcast `setx` sends). **Programs you start afterwards** get the new value. **Programs already running**,
such as the Claude app, Visual Studio, VS Code and open terminals, keep the environment they started with until
you restart them.

The broadcast runs in the background, because on some machines windows that answer slowly make it take many
seconds. After you close Envigma, its process may stay a few seconds longer to finish it.

## New secrets

*Generate* makes 32 random bytes (the operating system's cryptographic generator) in one of three forms:

- **Base64**: 44 characters (the form of the existing deploy tokens); may contain `+` and `/`, and ends with `=`.
- **Base64url**: 43 characters, only letters, digits, `-` and `_`. A double-click selects all of it.
- **Hex**: 64 characters.

When you change an existing value, Envigma offers the form of the current one.

## Export and import

*Export for a colleague* encrypts the chosen variables, with their "used in" and notes, into a
`.envigma` file. Envigma proposes a passphrase such as `k7mq-9xtr-4pbz-w2nd` (four groups of four
characters without lookalikes such as `l`/`1` or `o`/`0`, about 79 bits). Case, spaces and dashes don't count
when it is typed in, so it survives being read out on the phone.

**Send the file and the passphrase different ways**: the file by mail, the passphrase by phone or another
messenger. Anyone who gets both can read the values.

*Import* (or drop the file on the window, or open it with `Envigma.exe file.envigma`) asks for the
passphrase and shows each variable before anything changes:

- **New on this computer**: ticked.
- **Already here with the same value**: nothing to do.
- **Different here**: shows both fingerprints; replaced only if you tick it.

The file's "used in" and notes fill in only what you haven't noted yourself.

### File format (version 1)

JSON with a plain header and an encrypted part:

```json
{
  "format": "Envigma export",
  "version": 1,
  "kdf": "PBKDF2-HMAC-SHA256",
  "iterations": 600000,
  "salt": "<16 random bytes, base64>",
  "nonce": "<12 random bytes, base64>",
  "tag": "<16 bytes, base64>",
  "data": "<AES-256-GCM ciphertext, base64>"
}
```

- Key: PBKDF2-HMAC-SHA256 of the passphrase (lower case, without whitespace and dashes, Unicode NFC), 600,000
  rounds, 32 bytes.
- Cipher: AES-256-GCM. The associated data is `Envigma export|1|PBKDF2-HMAC-SHA256|<iterations>|<salt>`, so a
  change to the header makes the import fail.
- The decrypted part is JSON: `from`, `exportedAt` and `variables` (`name`, `value`, `usedIn`, `notes`). Names
  are encrypted too.

Everything comes from .NET itself (`Rfc2898DeriveBytes.Pbkdf2`, `AesGcm`); there are no NuGet packages.

## Projects

| Project | |
|---|---|
| `Envigma.Core` | Registry store, notes file, generator, fingerprint, export file. No UI. |
| `Envigma.Wpf` | The window (`Envigma.exe`). Theme from IISDeploy, so both tools look the same. |
| `Envigma.Tests` | xUnit tests for the Core. Registry tests use a throw-away key under `HKCU\Software`, never the real environment. |

## Build and publish

Building needs the .NET 10 SDK. Running the published exe needs nothing.

The publish profile is part of the repository
(`Envigma.Wpf/Properties/PublishProfiles/FolderProfile.pubxml`), with the same settings as IISDeploy's: Release,
win-x64, **self-contained**, **single file**. The single-file details (native WPF libraries inside the exe,
compression, symbols embedded) are in `Envigma.Wpf.csproj`, so they apply to every publish.

**Visual Studio:** right-click *Envigma.Wpf* → *Publish…* → *FolderProfile* → *Publish*.

**Command line:**

```powershell
dotnet test
dotnet publish Envigma.Wpf -p:PublishProfile=FolderProfile
```

Either way you get one file, `Envigma.exe` (about 70 MB), in
`Envigma.Wpf\bin\Release\net10.0-windows10.0.19041.0\publish\win-x64\`. It carries its own .NET runtime: copy it
anywhere and run it on a machine without .NET installed. Windows 10 1809 or later; hiding the window from screen
capture needs Windows 10 2004. On its first start the exe unpacks WPF's five native libraries to
`%TEMP%\.net\Envigma`; that takes a moment once.
