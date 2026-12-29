# Relucent

A Windows app that keeps your Roblox accounts in one list and opens as many of them as you want, side by side.

![The accounts page](screenshot.png)

*The accounts in the picture are made up.*

- Sign in on Roblox's own login page, or paste a cookie
- Sort accounts into groups and launch a whole group at once
- Put every account in the same server
- Memory saver that slims down the windows you're not looking at

Docs: [relucent.pro/docs](https://relucent.pro/docs). Help: [discord.gg/relucent](https://discord.gg/relucent).

Download it from [relucent.pro](https://relucent.pro) or from [Releases](https://github.com/relucentpro/relucent/releases/latest). It's the same file in both places and there's no installer. Windows may warn you the first time you open it, because the file isn't signed.

The download is built from the code in this repository. You can also build it yourself.

## Build the app

You need Windows 11 and Roblox from roblox.com. There's nothing to install for the build, because the compiler comes with Windows and the app uses no packages.

1. Download this repository (Code > Download ZIP) and unzip it.
2. Open PowerShell in that folder.
3. Run:

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe app\Relucent.csproj
```

You get `app\bin\Relucent.exe`. A warning with the code MSB3644 is fine.

## Where your accounts are

Everything is in `%LOCALAPPDATA%\Relucent` on your PC:

| File | What's in it |
| --- | --- |
| `accounts.dat` | Your accounts and their sign-in cookies, encrypted for your Windows login |
| `accounts.dat.old` | The previous version of that file, encrypted the same way |
| `settings.json` | Your settings and the games you used last. The games are encrypted, because they can include private server invites |
| `open.json` | Which Roblox windows belong to which account, encrypted |
| `undo.json` | Your own Roblox settings and where Roblox is on your PC, so they can be put back |
| `pictures` | Avatars and game icons |
| `browser` | The sign-in window's temporary data. Relucent deletes it when you close the window, and tries again at the next start if that didn't work |
| `relucent.log` | Errors, for when something breaks. Cookies, links and folder paths are left out |

Relucent never sees your password. You type it on Roblox's page and Relucent keeps the cookie Roblox hands out afterwards.

The encryption is the one built into Windows (DPAPI). It makes the file useless on another PC. It doesn't stop a program that already runs on your PC under your login.

Never send anyone your cookie, a private server link or that folder, not even someone who says they're helping you with Relucent.

## What it connects to

The app talks to `roblox.com` and loads pictures from `rbxcdn.com`. There's no Relucent server, no account and no tracking in it. The Discord button opens your normal browser.

The sign-in window is a real browser. If you click a link to another site in it, it opens that site, as long as it's https.

If you want to check that yourself:

| Look at | For |
| --- | --- |
| `app/Roblox/Api.cs` | Every request the app sends itself |
| `app/Core/AccountStore.cs`, `app/Core/Files.cs` | How accounts are saved and encrypted |
| `app/Browser/BrowserWindow.xaml.cs` | The sign-in window |
| `app/Roblox/Launcher.cs`, `app/Roblox/MultiInstance.cs` | How Roblox gets opened more than once |
| `app/Roblox/RobloxSettings.cs` | The Roblox settings the memory saver changes and puts back |

## What it does to Roblox

Relucent doesn't change Roblox's program files and doesn't put anything inside the running game. What it does touch, and only while the memory saver is on:

- Your Roblox settings file. Frame rate, graphics quality and window size get changed while an account starts, then yours are put back.
- Roblox's own folder. With "Lowest graphics" on, Relucent writes a small settings file there, `ClientSettings\ClientAppSettings.json`, while an account starts, and removes it afterwards. If you already have that file, you get your version back.

It only opens a copy of Roblox where every program file is signed by Roblox, or by Microsoft for the parts Roblox takes from there. If another program changed yours, Relucent skips that copy.

Roblox doesn't officially support having several windows open, so use it at your own risk. Some games also have their own rules about alts.

## License

You can use, change and share Relucent for free, as long as you don't make money with it and you keep the copyright notice. Selling it, or anything built from it, isn't allowed. The full terms are in [LICENSE](LICENSE) (PolyForm Noncommercial 1.0.0).

Relucent is not made by, connected to or endorsed by Roblox.
