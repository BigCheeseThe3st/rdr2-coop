# Co-op menu changes

The menu remembers the open tab, each tab's selected row and scroll position, and the Games filter until the mod reloads. It follows a row through label changes and reordered game listings. If a row disappears, the selection stays near its old position. An empty search in progress preserves the previous selection.

Left and Right change switches, characters, outfits, Online parts, numbers and vehicle mode in place. Lists wrap and numbers stop at their limits. Enter still flips a switch, opens a picker or accepts typed input. Character pickers start at the current choice. In the Online parts picker, Up/Down previews, Left/Right jumps ten, Enter keeps the preview and Esc restores the saved look. The parent menu resumes after selection or cancellation.

Q/E and Tab still navigate tabs. Left/Right also navigate tabs on action and text rows. Controller directions, A/B and LB/RB use the same menu commands. In Games, F/X searches and R/Y refreshes. Esc or the configured menu key closes the main menu.

Changes use the existing INI keys and values. Update rates, smoothing, retask interval and vehicle mode now apply live. Hosting and join preferences still apply at the next host or join. Address, port, key bindings, update checks and mission recording retain the Insert or restart notice. Online clothing still requires a full game restart if it was not loaded at startup. Session restrictions remain in place. No network message or protocol changes.

## In-game screenshot checklist

Capture each tab with a selected row. The dark panel, active tab underline, row highlight, single help line, key caps and scroll indicator are shared. On switches, check both the red track with the thumb on the right and the grey track with the thumb on the left. The text also reads On or Off. Use sample data and obscure join codes, addresses, paths and player identifiers.

### Session

- [ ] Server browser · Direct join · Join with copied code · Host a game or Stop hosting
- [ ] Mission party, visible to the host · Copy my join code or Join code copied, with the value on the right
- [ ] Update to [version] when available · Support the mod (ko-fi.com/rdr2_coop)
- [ ] Contextual rows when available — Watch or Stop watching a partner · Emote · Ping where I'm looking · Give money to a partner · Take a seat at, Leave or Your move at the poker table · Achievements with pending count

### Character

The narrower left panel leaves the character visible. Capture both the main rows and the open pickers.

- [ ] **Appearance** — Appear as · Outfit. Show Your own character, a character with multiple outfits, and the Type a model name... entry. Change an outfit and reopen the menu on that row.
- [ ] **Restart notice** — Restart the game to load Online clothes. Selecting an Online model through the picker also shows the Restart the game prompt when clothing is unavailable.
- [ ] **Online character, upper rows** — Head · Upper body · Lower body · Eyes · Hair · Beard (Online man only) · Hat · Glasses · Mask · Neckwear
- [ ] **Middle rows** — Necktie · Shirt · Vest · Suspenders · Coat (open) · Coat (closed) · Poncho · Cloak · Gloves · Belt
- [ ] **Lower rows** — Belt buckle · Gun belt · Trousers · Skirt (Online woman only) · Chaps · Boots · Spats · Accessories
- [ ] On a removable part, show As it came, None and a numbered piece. Open the preview list, cancel, switch tabs and return to check the same scrolled position.

### Games

- [ ] Search in progress · no games or no matches · filtered list with the Filter line
- [ ] Game name with player count and Local, Online, Full or Other version on the right. Include the selected game's help and Find/Refresh keys.

### Settings

All 71 rows are listed in menu order. The 49 switches include both log preferences. Capture one or more views per group, including a group boundary and a scrolled view. Select a restricted row in a session and a restart-required row to show their help.

- [ ] **Co-op** — Your name · Your game's name · List my game online · Ask my router to open the port · Prefer to host the story · Check for updates · Keep appearance in missions
- [ ] **Visuals** — Names over players · Partners' aiming and shots · Partners' horses stay put · Partners' stance · What partners carry · Partners' wet or dirty clothes · Partners sitting and leaning · Menu in the game's fonts
- [ ] **Gameplay, mission rows** — Shared slow motion · Pause for everyone · Host's mission markers on my map · Call the host to a mission marker · Host's mission objective (marker, route, text) · Host's mission name and objective · See the host's cutscenes · Mission dialogue outside cutscenes · Story dialogue at any distance
- [ ] **Gameplay, world rows** — Shared explosions and fire · Shared fist fights · Shared lasso · Shared NPC talk · Crimes count for who did them · Shared doors · Shared trains · Step back for mini-games
- [ ] **Gameplay, story and experimental rows** — Play in the host's world · Join from chapter 1 or a mission · Guest story achievements (experimental) · Guest achievements: dry run · My own missions as a guest · Split up (experimental) · Companions (experimental) · Hand NPCs over (experimental) · My story saves folder
- [ ] **Convenience** — Text chat · Partners' waypoints · Party list · Ride double · Pings · Give money · Scoreboard · Watch a partner when down · Emotes (wave, tip hat...)
- [ ] **Testing** — Send my logs · Record missions (betas, testers)
- [ ] **Network** — Join by address · Port · Player updates per second · World updates per second · Smoothing (ms) · Stand-in retask interval (ms) · Wagons and boats (glide or drive)
- [ ] **Keys** — Co-op menu and status · Revive a partner · Watch the next partner when down · Chat · Nemeses (guests) · Mission party · Ride double · Keep the party list on screen · Ping · Emote menu · Scoreboard · Server browser

### More and shared pickers

- [ ] **More** — Switch to stable or Try the beta · Pick a version with the current version on the right · Try the fixes beta or Switch to the fixes beta · Beta logs or Co-op logs. Availability depends on build and session. The logs switch shares its state with Send my logs.
- [ ] **Shared picker** — Capture any list with the red selection bar and bottom input hints, plus a timed notice if available. Capture the keyboard and controller hints, and check the plain font with Menu in the game's fonts off.

## Files

| Files | Changes |
| --- | --- |
| `src/Mod/ServerBrowser.cs`, `src/Mod/Ui.cs`, `src/Mod/PickList.cs` | Navigation, row layout, switches, game search results, controller input and popup focus |
| `src/Mod/SettingsTab.cs`, `src/Mod/OnlineWardrobe.cs` | Grouped settings, inline editing, character choices and live previews |
| `src/Mod/CoopScript.cs`, `src/Mod/LogSender.cs`, `src/Mod/Updater.cs`, `src/Mod/Achievements.cs` | Menu actions, shared log consent, selected-row help and applying changes |
| `src/Mod/OwnedWorld.cs`, `src/Mod/MirrorWorld.cs`, `src/Net/Interpolator.cs`, `src/Net/WorldLogic.cs` | Live rate and smoothing changes that preserve existing snapshots |
| `src/Net/MenuCursor.cs`, `tests/NetTests.cs` | Selection memory, value helpers, tests for navigation, choices, settings coverage and live smoothing |
| `UI_CHANGES.md` | Change summary and capture list |

## Verification and remaining work

- The .NET 9 mod built with zero warnings and errors. A local smoke test using a copy of the shipped INI exercised the settings rows, arrow and Enter edits, refresh, reopening, tab changes and picker return.
- Mono and .NET 9 each passed 176 tests, including the new menu tests. All 15 core tests passed. The sandbox denied local sockets, causing six relay cases to fail on each runtime and preventing the built-in relay from starting. The Python suite passed 22 of 23 tests. Its local HTTP test also needs a socket.
- `./build.sh` stopped with curl exit 6 while fetching the missing `lib/ScriptHookRDRNetAPI.dll`. The full build, .NET Framework mod and socket tests remain unverified. Run the unchanged script with the dependency available and local sockets enabled.
- No in-game rendering or physical controller test was possible here. Check the screenshots above, especially text alignment with both fonts, the clothing preview and the restart flow.
