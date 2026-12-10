# Story Mission Objectives for Guests (1.0.1491.50 Research & Design)

Credit: Base objective/card syncing is ported from IceMunkz's PR #80 (`IceMunkz/rdr2-coop`, commit `a0008f4`), Erekle2909's fork (`af9cafc`, `39255fe`, `629b4b8`, `c1fc854`, `40d1326`), and zzyrrup's fork (`038b809`), extended with 1491.50 framework `f_5302`/`f_5303` localization and coverage.

---

## 1. How 1491.50 Story Missions Track Objectives

Inspection of the decompiled `1491.50` scripts (`winter1.c`, `winter2.c`, `winter4.c`, `mudtown3.c`, and all 79 scripts in `MissionProbe.Names`) shows that **75 of 79** story mission scripts share an identical Rockstar mission-framework struct passed by pointer into every mission helper as `cParam0` / `uParam0` (stored in a script static `uLocal_<BASE>` initialized via `func_4(&uScriptParam_0, &uLocal_<BASE>)` / `HAS_FORCE_CLEANUP_OCCURRED` in each script's entry function):

| Offset from `BASE` | Field (`winter1.c` / `winter2.c` / `winter4.c` / `mudtown3.c`) | Meaning in 1491.50 |
|---|---|---|
| `f_5302` | Objective GXT hash (`cParam0->f_5302 = MISC::GET_HASH_KEY(sParam1)`) | 32-bit lowercase JOAAT hash of the current objective GXT label (cleared to `0` on cleanup; updated right alongside `UILOG::_UILOG_SET_CACHED_OBJECTIVE` and `UILOG::_UILOG_ADD_OR_UPDATE_OBJECTIVE`). |
| `f_5303` | Framework objective blip (`cParam0->f_5303`) | Blip handle assigned solely from `MAP::BLIP_ADD_*` / helper wrappers (`0` or valid blip handle when active; removed via `MAP::REMOVE_BLIP`). |
| `f_5304..5306` | `Vector3` objective coordinate | Used for distance checks in follow/objective helpers (`func_1675` in `winter2.c`). |

- **Mission title label (`Global_1835011[i /*74*/].f_8`)**: `init_all_sp.c` populates the global story mission table (`StoryMissionTable = 1835011`, stride `74`). Slot `.f_3` holds the script name (`winter1`, `mudtown3`, ...) and `.f_8` holds the short text block / mission title GXT label (`WNT1`, `WNT2`, `WNT4`, `MUD3`, `MOB1`, ...).
- **Mission short text blocks**: In `init_all_sp.c` (`func_282`), every story mission declares its `<shortCode>` (`WNT1`, `WNT2`, `WNT4`, `MUD3`, ...). Mission scripts request `<shortCode>` (`func_296`) via `HUD::TEXT_BLOCK_REQUEST` for HUD/objective strings and `<shortCode>AUD` (`func_297`) for scripted dialogue subtitles.
- **Sample mission static bases (`1491.50`)**:
  - `winter1`: `BASE = 1553` -> objective hash at slot `6855` (`f_5302`), framework blip at `6856` (`f_5303`), plus mission blip static `1048?`, block `WNT1`. Example labels: `WNT1_BC_FLW_DCH`, `WNT1_BC_HTCH`, `WNT1_BARNM`.
  - `winter2`: `BASE = 991` -> objective hash at slot `6293`, framework blip at `6294`, block `WNT2`. PR #80 had no custom blip slot for `winter2`; adding `BASE + 5303` (`6294`) covers Javier/horse/wolf objectives automatically. Example labels: `WNT2_O_MOUNT`, `WNT2_O_DWOLVES`, `WNT2_O_KWOLVES`.
  - `winter4`: `BASE = 1934` -> objective hash at slot `7236`, framework blip at `7237`, plus `237,238,245`, block `WNT4`. Example labels: `WNT4_OBJ_BILL`, `WNT4_OBJ_FOLLOW`, `WNT4_MOVE_DYN`.
  - `mudtown3`: `BASE = 1367` -> objective hash at slot `6669`, framework blip at `6670`, plus `143,144?,231?,261?`, block `MUD3`. Example labels: `MUD3_O_RIDE`, `MUD3_O_STORE`, `MUD3_O_SEARCH`.
- **Remaining 4 story missions**: `guama1`, `finale3`, `beechers2_2`, and `dreamanim` do not use the standard `->f_5302` helper pattern (`dreamanim` has no `UILOG` objective calls at all). For those and all `rcm_*` scripts, `MissionCards` falls back to `UILOG::_UILOG_GET_CACHED_OBJECTIVE()`.

---

## 2. Crash-Safety Audit (`DOES_BLIP_EXIST` and Handle Extraction)

### Why the old `[Testing] ObjectiveScan` crashed (23 Oct / `MissionRecorder.cs:216`)
`ObjectiveScan` probed arbitrary integers across script memory and passed them to `MAP::DOES_BLIP_EXIST`. Passing unissued numbers/pointers disguised as blip handles to RAGE's blip pool triggered an uncatchable native exception in `ScriptHookRDR2DotNet` / RDR2.

### Why reading proven statics via `MissionMap.Handle` is safe
1. **No arbitrary scan**: `HostTick` only reads script static slots generated offline by `tools/make-objective-table.py` from `1491.50` (`ObjectiveData.Lines`, 96 missions: 75 story missions + 21 story `rcm_*`).
2. **Audit of `f_5303` and `ObjectiveData.cs` slots**:
   - Across all **75** framework missions, `->f_5303` has **0 non-blip writes** (only `0`, `MAP::BLIP_ADD_*`, or blip-returning helper functions).
   - Across all **93** PR #80 entries (**294** static slots), auditing `1491.50` declarations and writes showed all flagged items were zero-initializations (`{ 0 }`), `MAP::BLIP_ADD_*` return values inside helper structs (`finale2` `vLocal_1371[i /*3*/].f_0`, `smuggler2` `vLocal_2104.f_1`), or companion/blip wrapper calls (`train_robbery3` `iLocal_123`, `odriscolls4` `iLocal_208`). Slots shared with entity/companion blips keep the `?` suffix (`OffEntitiesOnly`), so attached entity blips are filtered via `_IS_BLIP_ATTACHED_TO_ANY_ENTITY`.
3. **Lower-half handle extraction (`MissionMap.Handle`)**: RDR2 script VM 8-byte slots preserve upper-32-bit native return scratch leftovers on 1491.50 (confirmed in `MissionProbe.cs` startup check and Erekle2909 `629b4b8`: `braithwaites2` held `0x8402` as `0x1A400008402`). The game scripts themselves only pass the lower 32 bits (`int`) back to `DOES_BLIP_EXIST` / `REMOVE_BLIP`. `MissionMap.Handle(ulong)` extracts `(int)(uint)v` and rejects `<= 0` or `>= 0x1000000`.
4. **Stale handles**: When a mission calls `MAP::REMOVE_BLIP(&blip)`, the native zeroes the lower 32-bit slot (`0`) so `MissionMap.Handle` immediately returns `0` before `DOES_BLIP_EXIST` is ever called. Even if another native kept an already-freed blip ID (`0 < h < 0x1000000`), it is a valid prior pool handle checked with `DOES_BLIP_EXIST` (exactly as the mission scripts themselves guard every access).
5. **No blip-iterator native on 1491.50**: Checked `api/Api/RDR2.Native/NativeDecl.cs` (`class MAP`): RDR2 1491.50 has no GTA V-style `GET_FIRST_BLIP_INFO_ID` / `GET_NEXT_BLIP_INFO_ID` native; probing known statics is therefore required.
6. **Exception & bounds guards**: `MissionObjectives.Read` checks `ScriptMemory.Check`, verifies `last < Math.Min(sp, size)` before reading, and wraps the read path in `try/catch`, disabling objectives for the session with one log line on any failure.

---

## 3. Architecture & Localization

- **Wire Notices** (`src/Net/Protocol.cs`):
  - `NoticeKind.Objective = 49`: `goal <x> <y> <z> [<radius>]` (one line per goal, up to 4; empty clears; repeats every 5 s for late joiners).
  - `NoticeKind.MissionCard = 50`:
    - `mission <script> <titleLabel or ->`
    - `title <fallback title>` (optional)
    - `objlabel <textBlock or -> <label>` (ID-only objective GXT label when resolved from `f_5302` without dynamic `~1~`/`~a~` placeholders)
    - `objective <fallback text>` (sent only when `objlabel` is unavailable or uses format placeholders like `~1~ of ~2~`).
- **Host -> Guest Language Localization (`src/Mod/MissionCards.cs`)**:
  - When `f_5302` resolves via `ObjectiveLabelData.Lookup(mission, h, out hasPlaceholder)` with `!hasPlaceholder` and `HUD.DOES_TEXT_LABEL_EXIST(lbl)`, the host broadcasts ID-only `objlabel <block> <label>` (`Objective = ""`).
  - The guest (e.g., running Russian localization while host runs English) requests `card.ObjectiveBlock` via `HUD.TEXT_BLOCK_REQUEST`, waits up to 3 s if still streaming, resolves `HUD.GET_FILENAME_FOR_AUDIO_CONVERSATION(card.ObjectiveLabel)` in their own client language, and frees the loaded block via `HUD._TEXT_BLOCK_DELETE` on switch/clear.
  - Because `mission <script> <titleLabel>` also carries the mission title GXT label from `Global_1835011`, the mission name is localized on the guest too.
  - `_UI_FEED_POST_MISSION_NAME` / `_UI_FEED_POST_OBJECTIVE` remain avoided intentionally (they require raw script-allocated structs and pointers where a mismatch is an uncatchable access violation); output goes through `CoopScript.Say`.
- **Guest Map Marker & GPS Route (`src/Mod/MissionObjectives.cs`, `src/Mod/Waypoints.cs`)**:
  - Draws yellow `<host>'s objective` blips (`BLIP_STYLE_OBJECTIVE`) and, when `Radius > 0`, `BLIP_STYLE_AREA` radius circles.
  - `Objectives.Route` gives priority order: guest's own map waypoint > host's active mission objective (nearest) > host's map waypoint (suppressed while hosting or running own story mission). Moves `< 10 m` update coords in-place without rebuilding the GPS multi-route.
- **Settings (`RDR2Coop.ini`, `src/Mod/SettingsTab.cs`)**:
  - `[Gameplay] GuestObjectives=No` by default; `Yes` turns it on (`MissionObjectives` toggle in F10 > Settings: *"Host's mission objective (marker, route, text)"*)
  - `[Gameplay] MissionCard=No` by default; `Yes` turns it on (`"Host's mission name and objective"`)

---

## 4. What Is Not Covered

- **Blips stored purely in local stack variables or non-static globals**: missions outside the 96 covered scripts or transient helper blips never assigned to a static or `f_5303` are not read (`objectives: no marker slots known...`).
- **Radius of native area/volume blips on host**: `MAP` natives on 1491.50 do not expose `GET_BLIP_RADIUS`, so live host reads send point coordinates (`Radius = 0`) unless a sender/test specifies a radius.
- **Objectives on moving enemies/allies `< 15 m` from host**: entity markers already sync via `Blips.cs`; `Objectives.Pick` intentionally ignores `< 15 m` point markers (`Radius == 0`) so the host's own horse/wagon saddle blip is not treated as a destination.
- **Guest interaction completion**: guests cannot press host-side scripted mission prompts (`talk`, `pick up`, `open`).
