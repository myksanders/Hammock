# Install and update

[← Hammock guide](README.md)

## Which file to download

Hammock's releases are on the project's GitHub page under **Releases**. Open the newest one and, under
**Assets**, download the file for your computer:

| Computer | Download | |
|---|---|---|
| Windows (64-bit) | `Hammock-win-Setup.exe` | Recommended. Installs Hammock for you and adds it to the Start menu. |
| | `Hammock-win-Portable.zip` | A copy you unzip anywhere (for example a USB stick). It updates itself too. |
| Mac with Apple silicon (M1 and later) | `Hammock-osx-Setup.pkg` | Recommended. |
| | `Hammock-osx-Portable.zip` | Unzip and run. |
| Linux (64-bit) | `Hammock.AppImage` | Make it executable (`chmod +x Hammock.AppImage`), then run it. |

Macs with Intel processors aren't supported yet. The other files in the list (`.nupkg`, `releases.*.json`)
are for Hammock's own updates: you don't need them.

## The first time you open it

Hammock's installers aren't signed yet (that comes before Hammock is offered to other people), so your
computer is cautious the first time:

- **Windows** shows "Windows protected your PC". Click **More info**, then **Run anyway**. It asks only once.
- **macOS** may say the installer "can't be opened because it is from an unidentified developer". Right-click
  (or Control-click) the file, choose **Open**, then **Open** again. If that isn't offered, open
  **System Settings → Privacy & Security** and click **Open Anyway** near the bottom.

## Updates

An installed Hammock keeps itself up to date:

- When Hammock starts, it asks GitHub whether a newer version is out. Nothing is downloaded unless you say so.
- If there is one, a bar appears under the top bar: "Hammock 0.17.0 is available. You have 0.16.0", with
  **Update and Restart** and **Later**.
- **Update and Restart** downloads the new version, saves your project, installs the update and reopens
  Hammock with the same project. If the project can't be saved (say, the folder was moved), Hammock doesn't
  restart and tells you why: your changes stay open.
- **Later** hides the bar. A version that was downloaded but not restarted into installs the next time
  Hammock starts.
- **Help → Check for Updates…** checks whenever you like and always answers: up to date, update available,
  or why it couldn't check.
- To stop the check when Hammock starts, open **Edit → Preferences** (Ctrl+K) and untick **Check for
  updates when Hammock starts**.

![The update bar](images/update-bar.png)

Good to know:

- Only copies installed from a Setup file (or the Portable zip of a release) can update themselves. A copy
  from an older plain zip, or from a test build, says so when you check: install from the Setup file once.
- Your projects are never inside the app, so installing, updating or removing Hammock doesn't touch them.
- A project made or opened by a newer Hammock won't open in an older one (it says "It was saved by a newer
  version of Hammock"). Older projects upgrade by themselves when a newer Hammock opens them.

## If Hammock crashes

Your work is saved as you go, so at most the last few seconds are lost. Hammock also writes down what went wrong:

1. Open Hammock again and choose **Help → Show Crash Log…**. It opens the folder that holds `crash.log`.
2. Send that file along with a few words on what you were doing.

The log holds the error, the version of Hammock and of your system, and where in Hammock's code it happened. It has none of
your cards or designs, though an error about a file can name that file.

## Uninstalling

- **Windows:** Settings → Apps → Installed apps → Hammock → Uninstall.
- **macOS:** drag Hammock from Applications to the Bin.
- **Linux:** delete the AppImage.
