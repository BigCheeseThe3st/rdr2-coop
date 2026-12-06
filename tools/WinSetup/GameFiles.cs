// What the Windows installer (RDR2CoopSetup.exe, RDR2CoopSetup.cs) and the version manager
// (RDR2CoopManager.exe, tools/WinManager) both need to know about a PC: where the game is, and a file's
// SHA-256. One copy, compiled into both, so the two can't come to disagree about which folder is the game's.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Win32;

static class GameFiles
{
    // Every folder with RDR2.exe that Steam, the Rockstar Games Launcher or Epic knows of (one may come twice).
    public static IEnumerable<string> FindGames()
    {
        var dirs = new List<string>();
        // Steam: every library in libraryfolders.vdf.
        foreach (var steam in new[] { Reg(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"),
                                      Reg(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath") })
        {
            if (steam == null) continue;
            dirs.Add(steam);
            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    dirs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        var found = dirs.Select(d => Path.Combine(d, "steamapps", "common", "Red Dead Redemption 2")).ToList();
        // Rockstar Games Launcher.
        found.Add(Reg(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Rockstar Games\Red Dead Redemption 2", "InstallFolder"));
        // Epic Games Launcher manifests.
        string epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (Directory.Exists(epic))
            foreach (var item in Directory.GetFiles(epic, "*.item"))
            {
                string text = File.ReadAllText(item);
                var m = Regex.Match(text, "\"InstallLocation\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success && text.Contains("Red Dead Redemption 2")) found.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
        return found.Where(d => d != null && File.Exists(Path.Combine(d, "RDR2.exe")));
    }

    static string Reg(string key, string value)
    {
        try { return Registry.GetValue(key, value, null) as string; } catch (Exception) { return null; }
    }

    public static string Sha256(string path)
    {
        using (var s = File.OpenRead(path)) return Hex(SHA256.Create().ComputeHash(s));
    }

    public static string Hex(byte[] b) => string.Concat(b.Select(x => x.ToString("x2")));
}
