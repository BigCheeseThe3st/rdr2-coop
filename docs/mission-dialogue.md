# Story Mission Dialogue Sync Outside Cutscenes

**Components:** `src/Net/MissionDialogue.cs`, `src/Net/MissionDialogueData.cs`, `src/Mod/MissionDialogue.cs`

## 1491.50 Script Research Findings

Across all 74 SP story mission records in Rockstar's decompiled `1491.50` scripts (`init_all_sp.c` `func_282`), outside-cutscene dialogue uses the same RAGE scripted conversation pipeline:

1. **Per-mission audio GXT text block (`<shortCode>AUD`)**:
   - `init_all_sp.c` assigns a 4-character short code in `Global_1835011[i /*74*/].f_8` (for example: `winter1` -> `WNT1`, `winter2` -> `WNT2`, `mudtown3` -> `MUD3`).
   - Missions request `<shortCode>AUD` (e.g., `WNT1AUD`) via `HUD::TEXT_BLOCK_REQUEST`. Without loading this text block in the guest's game, `START_SCRIPT_CONVERSATION` plays voice audio without localized subtitles.
2. **Scripted speaker table (`struct<98>`, `24 * 4 + 2` slots)**:
   - Every mission registers conversation speakers via `AUDIO::ADD_PED_TO_CONVERSATION` alongside a `struct<98>` table in the mission script's memory (`buf[base] == 24`, 24 entries of stride 4 `{ pedHandle, speakerName[24] }`, and count `1..24` at `buf[base + 97]`).
3. **Conversation playback (`CREATE_NEW_SCRIPTED_CONVERSATION` + `START_SCRIPT_CONVERSATION`)**:
   - Triggered with short root identifiers such as `WNT1_APPROACH`, `WNT1_AMBUSH`, `WNT1_BANT`.

## How Sync Works

1. **ID-only wire protocol (`NoticeKind.Dialogue = 30`)**:
   - The host NEVER sends raw localized text strings.
   - Instead it sends identifiers only:
     ```
     play <root> <textBlock> <line>
     spk <speakerName> <@|entityId>
     ...
     stop <root>
     ```
   - `@` identifies the host's own character (`PLAYER_PED_ID()` on host -> host stand-in ped on guest).
   - NPC speakers are mapped via `OwnedWorld.IdOf(pedHandle)` -> entity ID in world snapshots (`MirrorWorld.HandleOf(id)` on guest).
   - Because each guest resolves `<textBlock>` locally with `HUD::TEXT_BLOCK_REQUEST`, an English host and a Russian/Ukrainian guest each see subtitles in their own game language and hear native 3D voice audio from the matching peds.
2. **Low-overhead host detection (`MissionDialogue.HostTick`)**:
   - Reads the active mission's `[24 /*4*/]` speaker table and dynamic `uParam0->f_1406[i /*41*/].f_22` conversation roots (using per-mission `FrameworkBase` offsets in `MissionDialogueData`) every second.
   - Scans pre-extracted and dynamic roots every 250 ms via `AUDIO::_IS_SCRIPTED_CONVERSATION_CREATED` and `AUDIO::IS_SCRIPTED_CONVERSATION_PLAYING || AUDIO::_IS_SCRIPTED_CONVERSION_ONGOING` (without blocking on `_IS_ANY_CONVERSATION_PLAYING`), reads `GET_CURRENT_SCRIPTED_CONVERSATION_LINE(root)`, and broadcasts updates (`ResendEveryMs = 2500`).
3. **Strict guest eligibility (`MissionDialogue.GuestTick`)**:
   - Active ONLY when `[Gameplay] MissionDialogue=Yes`, the guest is in the host's story without an active swap, `_party.IsMember`, `_party.Near`, and **no cutscene is active** (`!Cutscenes.Playing && !MissionProbe.InMissionScene`).
   - Guards `ADD_PED_TO_CONVERSATION` against dead/missing ped handles and stops any mod-started scripted conversation when a cutscene starts or on leave/stop.

## What Cannot Work (and Why)

1. **`PLAY_PED_AMBIENT_SPEECH*` one-off barks**: Ambient speech natives do not go through `CREATE_NEW_SCRIPTED_CONVERSATION` or `<shortCode>AUD` roots, so they are not reported by `IS_SCRIPTED_CONVERSATION_PLAYING` and cannot be reconstructed by root ID alone.
2. **Unmapped or out-of-range speakers**: If a mission triggers scripted lines for a speaker who is not currently mirrored within the guest's `MirrorWorld` snapshot radius (or a ped only created inside a non-shared script moment), `ADD_PED_TO_CONVERSATION` cannot bind that ped; the remaining mapped peds still bind normally.
3. **Mid-conversation late join / line precision**: `SKIP_TO_NEXT_SCRIPTED_CONVERSATION_LINE` advances sequentially when joining mid-conversation (`line > 0`). If multiple rapid lines occurred before the guest entered `Near` range or while `<shortCode>AUD` streamed in, playback may start a line ahead/behind before completing naturally.
4. **Ambient / non-story scripts**: Scripts not listed in `init_all_sp.c`'s story table (`MissionDialogueData`) do not have pre-extracted roots and are left untouched.
