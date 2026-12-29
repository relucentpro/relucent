using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;

namespace Relucent
{
    static class Install
    {
        public const string PlayerExe = "RobloxPlayerBeta.exe";
        const string PlayerDll = "RobloxPlayerBeta.dll";
        const string Publisher = "Roblox Corporation";
        const string LibraryPublisher = "Microsoft Corporation";

        public static readonly string Root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox");

        public static string Folder { get; private set; }
        public static string Version { get; private set; }
        public static int ModifiedCopies { get; private set; }

        public static string MissingMessage
        {
            get
            {
                return ModifiedCopies > 0
                    ? "Every copy of Roblox on this PC was changed by another program. Install a fresh one from roblox.com."
                    : "Roblox isn't installed. Get it from roblox.com first.";
            }
        }

        public static bool Find()
        {
            string original = null;
            int modified = 0;
            foreach (string folder in GetInstalledCopies())
            {
                string changedFile = FindChangedFile(folder);
                if (changedFile == null)
                {
                    original = folder;
                    break;
                }
                modified++;
                Files.Log("Skipped a changed copy of Roblox: " + Path.GetFileName(folder) + " (" + changedFile + ")");
            }
            Folder = original;
            Version = original == null ? "" : GetVersion(original).ToString();
            ModifiedCopies = modified;
            return original != null;
        }

        static IEnumerable<string> GetInstalledCopies()
        {
            var roots = new[]
            {
                Path.Combine(Root, "Versions"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Roblox\Versions")
            };
            string registered = GetRegisteredVersion();
            return roots.Where(Directory.Exists)
                .SelectMany(Directory.GetDirectories)
                .Where(folder => File.Exists(Path.Combine(folder, PlayerExe)))
                .OrderByDescending(folder => Path.GetFileName(folder) == registered)
                .ThenByDescending(folder => GetVersion(folder).Revision);
        }

        static string GetRegisteredVersion()
        {
            using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(@"roblox-player\shell\open\command"))
            {
                return key == null ? null : key.GetValue("version") as string;
            }
        }

        static Version GetVersion(string folder)
        {
            string text = FileVersionInfo.GetVersionInfo(Path.Combine(folder, PlayerExe)).FileVersion ?? "";
            Version version;
            return System.Version.TryParse(text.Replace(" ", "").Replace(',', '.'), out version) ? version : new Version();
        }

        static string FindChangedFile(string folder)
        {
            if (!File.Exists(Path.Combine(folder, PlayerDll))) return PlayerDll;
            string changed = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Where(file => HasExtension(file, ".exe") || HasExtension(file, ".dll"))
                .FirstOrDefault(file => !IsTrusted(file));
            return changed == null ? null : changed.Substring(folder.Length + 1);
        }

        static bool IsTrusted(string file)
        {
            if (!Signature.IsValid(file)) return false;
            string name = Path.GetFileName(file);
            string signer = GetSigner(file);
            bool isPlayer = name.Equals(PlayerExe, StringComparison.OrdinalIgnoreCase) || name.Equals(PlayerDll, StringComparison.OrdinalIgnoreCase);
            return signer == Publisher || signer == LibraryPublisher && !isPlayer;
        }

        static bool HasExtension(string file, string extension)
        {
            return file.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
        }

        static string GetSigner(string file)
        {
            try
            {
                var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
                return certificate.GetNameInfo(X509NameType.SimpleName, false);
            }
            catch (CryptographicException)
            {
                return "";
            }
        }
    }
}
