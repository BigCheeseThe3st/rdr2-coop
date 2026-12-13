RDR2 Co-op - Windows version (with the installer)
=================================================
1. Unpack this zip anywhere (not inside the game folder).
2. Double-click RDR2CoopSetup.exe. It finds the game (Steam, Rockstar or Epic),
   installs ScriptHookRDR2 (downloaded from dev-c.com, checksum-checked) if
   it's missing, then the co-op mod with its own .NET (nothing else to
   install), and asks your name and whether you host. An older copy of the mod (scripts\RDR2Coop.dll)
   is removed; your settings are kept.
   Windows may warn that the app is from an unknown publisher (it isn't
   signed): click "More info" then "Run anyway". The source is on GitHub.
   If you usually host and have enRage 0.9.7.1 (Nexus mod 10967), put its
   official zip in this folder first (or have it installed in the game): the
   installer offers the unofficial enRage co-op patch (enrage-coop-patch
   folder; see README-ENRAGE-PATCH.txt). The mod's own loader runs enRage, so
   the installer switches ScriptHookRDR2DotNet off (ScriptHookRDRDotNet.asi.off).
3. Start the game and load a story save.
   Host: press F10 twice, Session tab, "Copy my join code", and send the code
   to your friends. Friends: copy the code, then F10 twice, Session tab,
   "Join with the code I copied" (or Direct join to type it). No IP, port
   forwarding or password needed.

Run RDR2CoopSetup.exe again to change settings or to uninstall.
Install by hand instead: README-PLAYERS.txt.
