RDR2 Co-op - Windows version (with the installer)
=================================================
1. Unpack this zip anywhere (not inside the game folder).
2. Double-click RDR2CoopSetup.exe. It finds the game (Steam, Rockstar or Epic),
   installs ScriptHookRDR2 (downloaded from dev-c.com, checksum-checked) if
   it's missing, then the co-op mod with its own .NET (nothing else to
   install), and asks your name, the server, its port, the room password and
   whether you usually host. An older copy of the mod (scripts\RDR2Coop.dll)
   is removed; your settings are kept.
   Windows may warn that the app is from an unknown publisher (it isn't
   signed): click "More info" then "Run anyway". The source is on GitHub.
   If you usually host and have enRage 0.9.6 (Nexus mod 10967), put its
   official zip in this folder first (or have it installed in the game): the
   installer offers the unofficial enRage co-op patch (enrage-coop-patch
   folder; see README-ENRAGE-PATCH.txt). The mod's own loader runs enRage, so
   the installer switches ScriptHookRDR2DotNet off (ScriptHookRDRDotNet.asi.off).
3. Load a story save; a subtitle says when you've joined.

Run RDR2CoopSetup.exe again to change settings or to uninstall.

Another version: double-click RDR2CoopManager.exe (once the mod is installed).
It lists every version of the mod since 0.8.0, shows which one is in your
game, and puts in the one you pick: a newer one, an older one when a beta goes
wrong, or "Go back" to the one you had before. Close the game first. Only
downloads signed with the mod's release key are installed; your settings and
save backups stay. It replaces the whole mod (loader and .NET too), so it also
does what "download the zip / run the installer again" asks for. Friends and
the server need a version with the same protocol number as yours: it says so
when the one you pick differs. Downloads are kept in
%LOCALAPPDATA%\rdr2-coop\versions ("Clear" in the window empties it).
Server for your group: see "RUNNING THE SERVER" in README-PLAYERS.txt (the
server folder is included). Install by hand instead: README-PLAYERS.txt.
