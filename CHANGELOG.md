# RDR2 Co-op - changelog

Servers and players must run the same protocol version; when it changes, update
the server's relay.py together with the mod.

## 0.9.3-beta.19 (beta, 2 Jan 2027) - protocol 14
**Not fully tested:** found in players' logs and the game's own scripts, not tried in game yet.
- **Your own trains on the host's tracks (guests).** In beta.18's logs most of a guest's own trains still stayed after the
  mod asked the game five times to remove them. Two changes: the mod now keeps your game's own trains switched off the
  whole time you're in the host's world (over 30 of the game's missions and events can switch them back on when they end),
  and when none of the host's trains is there yet, it clears yours the way the game's own missions do. A train of yours
  that turns up while one of the host's is showing may still stay until it drives off (#159).
- **More in the log:** which way each of your own trains was asked to go, and how many of the host's trains were there.

## 0.9.3-beta.18 (beta, 1 Jan 2027) - protocol 14
**Not fully tested:** not tried in game yet.
- **Poker at a partner's table uses only the game's own poker.** For the first guest who tried it, the game's poker screen
  hadn't loaded after 6 seconds, and the mod switched to its own text panel for the rest of the game. That panel is gone.
  The mod now asks for the screen the way the game does and keeps waiting for it; until it's there you see your two cards,
  the cards on the table and the game's buttons. Whether the screen comes up now isn't proven yet.
- **Updating in game now brings the whole mod.** Until now the update inside the game replaced the mod and one loader file;
  anything else in the RDR2Coop folder needed the download from GitHub. From this version the next updates bring every file
  of the mod, or change nothing if one of them can't be replaced. Your settings and backups aren't touched. Restart the
  game when it asks you to.
- **Your own trains on the host's tracks (guests, beta.17).** Beta.17 asked the game once to remove a train of your own and
  then left it, marked in a way that kept it standing there. In its logs that was every one of 27 trains. The mod now
  looks again a second later, asks up to five times, and hands a train that still stays back to the game (#159).
- **More in the log:** how the game answers when asked for its poker screen, and which files an update changed.

## 0.9.3-beta.17 (beta, 31 Dec 2026) - protocol 14
**Not fully tested:** found in players' logs, not tried in game yet.
- **Trains and crashes (guests, stable too).** In players' logs a guest's game stops unusually often in the first seconds
  after the host's train appears. While the host's world shows, the mod clears away your own game's wagons and trains, and
  it took trains apart one carriage at a time; it could do the same to the carriages of the host's train. A train of your
  own now goes as a whole, before the host's train comes, and the host's train is left alone. Whether this was the cause
  of those crashes isn't proven yet: logs from this beta will show it.
- **More in the log:** each train's carriages, which of your own trains were removed, and why the game's poker screen
  didn't come up at a partner's table.

## 0.9.3-beta.16 (beta, 30 Dec 2026) - protocol 14
**Not fully tested:** found in players' logs, not tried in game yet.
- **Your own story loading again and again, and your new saves disappearing (guests, stable too).** On some PCs Windows
  lets the mod write files in the game folder but not delete them. The mod then never noticed that you had left the
  host's story: it put your own story back every half a minute (every few seconds while connected), and moved your new
  saves aside as if they were the host's. Leaving now ends properly there. Saves that were moved are not deleted: they're
  in the game folder, in RDR2Coop\backup, in the "saves-..." folders under "host-world". On the first start with this
  version it can happen one last time.
- **A partner who sits, leans or does something with their hands.** The game then says they hold a "weapon" that can't be
  shown, and the mod kept trying to put it in their hand, three times a second. It now leaves their hands empty after
  three tries, until they hold something else (#97).
- **More in the log:** when the end of a join had to be noted another way, and when a weapon is left out.

## 0.9.3-beta.15 (beta, 29 Dec 2026) - protocol 14
**Not fully tested:** not tried in game yet.
- **Names over people in the host's enRage world can be switched off (guests).** When the host plays with enRage, guests
  see the names of nemeses and of people the host has met over their heads, and nothing turned that off. New: F10 twice >
  Settings > "Names over enRage's people". It works right away. The names also stay off the screen during cutscenes now.
- **Your own money, horse and items as a guest are kept more reliably.** While you're in the host's story, the mod keeps a
  copy of them every two minutes, in case the game crashes. If another program (an antivirus, for example) had that file
  open, the copy was skipped until the next round. It now tries again after 15 seconds. Found in a player's log.
- **More in the log:** how many people have a name tag, and what kind of weapon it is when a partner's weapon can't be
  shown in their hand.

## 0.9.3-beta.14 (beta, 28 Dec 2026) - protocol 14
**Not fully tested:** not tried in game yet.
- **Poker together: just sit down.** When the host plays at one of the story's poker tables, walk up and sit down as you
  always do (or press Y), and you're in the host's game. Before, that started a separate game on your own, and joining was
  hidden in the co-op menu. You take one of the card players' chairs, they get up, and you play with the game's own cards,
  poker screen and buttons instead of our text panel. You play with that seat's chips, not your own money. Hold the
  leave button to get up. The host needs this version too for the chairs to match.
- **45 seconds of black screen after leaving a host (guests whose own story is still in the first mission).** The mod
  kept the screen black until the mission's first cutscene started, but the cutscene only starts once the picture is
  back. The picture now comes back after about 10 seconds and the cutscene follows. For a few seconds before it (up to
  about 40) you may see the snow or be able to move: that's normal, wait for it (#156). Found in players' logs.
- **More in the log:** what the game was doing when the picture came back.

## 0.9.3-beta.13 (beta, 27 Dec 2026) - protocol 14
**Not fully tested:** found in players' logs, not tried in game yet.
- **People far away vanished for nothing in busy places (guests, beta.11 and beta.12).** Since beta.11 a full game makes
  room for missing people near you. While the other player was on foot, it also counted their waiting horse as missing,
  though you could see it: someone far off was removed for it every few seconds, and other people came in later (#153).
- **Someone right next to you could still be missing in a crowded town (guests).** Only people more than 80 m away made
  room, and in a town there may be none. People off your screen now make room from 40 m; anyone you can see still stays
  up to 80 m away. The mod also notices more often that the game is full (#153).
- **More in the log:** how many of the people who made room were off screen.

## 0.9.3-beta.12 (beta, 26 Dec 2026) - protocol 14
**Not fully tested:** found in players' logs, not tried in game yet.
- **The shared story could switch itself off for a whole session (host or guest).** When the mod restarted during a game
  (Insert, an update, "Try the beta") while you had "Appear as" on, it could take your game for a different version and
  stop sharing the story: the guest stayed in their own world, cutscenes and missions didn't match, or a mission ran
  twice. It now looks again until the game has caught up with your character (#154).
- **A guest could get stuck between two stories.** After the mod restarted while you were in the host's story, or when
  someone else became the host, your own story was meant to come back, but it never did while you stayed connected, and
  you couldn't join the new host's story either. It now comes back, and then you join the host as usual (#155).
- **More in the log:** how long the game took to catch up with your character, and which host you changed from and to.

## 0.9.3-beta.11 (beta, 25 Dec 2026) - protocol 14
**Not fully tested:** found in players' logs, not tried in game yet.
- **People near you could be invisible in busy places (guests).** The game has room for about 150 people, and a host can
  send more. Your game made them in the order they came, so once it was full, someone right next to you could be missing
  while people far away were shown. Now the farthest ones (more than 80 m away) make way for missing ones nearby; mission
  people, enemies and people marked on the map come first and are never removed (#153). You may see someone far off
  disappear.
- **More in the log:** when the game is full, how many people are missing, how near the nearest one is, and who was
  swapped for whom.

## 0.9.3-beta.10 (beta, 25 Dec 2026) - protocol 14: the Christmas present
**Not fully tested:** found in players' logs, not tried in game yet.
- **The game crashed when a partner took cover (0.9.1-beta.5 to 0.9.3-beta.9, 0.9.2 and 0.9.2.1 too).** Your game put
  their character into cover too, and that crashed it, often within seconds: worst in the first mission's shootout and
  against the O'Driscolls, but in any fight. A partner in cover is now shown crouching there instead (#44). Staying on
  an older version? Everyone sets F10 twice > Settings > "Partners' stance" to off.
- **A partner's horse was made again and again on your screen (beta.9 only).** While a partner rode, your game deleted
  their horse and made a new one many times a second: the horse flickered, the partner fell off it or rode on foot, and
  the game could stutter. A logging change in beta.9 caused it. The horse is now made once and kept.
  (Szybowiec404 found the same cause and sent a fix with a test, #151: thank you.)
- **Joining the host's story when the game is in a protected folder** (Program Files, some other drives): Windows didn't
  let the game write its backup of your saves there, so you stayed in your own story ("your saves couldn't be backed
  up"), every time. The backup now goes to your own AppData\Local\RDR2Coop folder when the game's folder can't be
  written; everyone else's stays where it was. Your own mission medals are kept there too. The log says which folder.
- **Co-op switched itself off while joining a friend (saves not in Documents).** When your saves aren't in the usual
  Documents folder (moved Documents, OneDrive), the mod searches for them when you join a host. On a slow disk that took
  5 to 44 seconds: the game froze, and the mod was stopped for not answering, with co-op dead until Insert. The search
  now runs in the background and the join waits for it ("joining after the search for your saves").
- **A setting that can't be saved says what to do:** when Windows won't let the game change scripts\RDR2Coop.ini, the
  message now gives the steps instead of "Access to the path ... is denied".
- **More in the log (for bug reports):** when a partner gets off their horse and it waits for them, when that horse stops
  waiting (they got back on, or it went, and after how long), and why a guest at the host's mission marker did or didn't
  ask the host over, and why the host's "press Y to join them" went away. Nothing else changes.
- **More in the log for two reports:** when someone in the host's world dies, the host's log now says who or what killed
  them and whether they belong to the running mission (#150: a mission character died though nobody shot him), with the
  number the guest's log uses for the same person. And for "I can't hear my friend shoot": how many of a partner's shots
  arrived, how many were fired on your screen, and why the rest weren't.

## 0.9.3-beta.9 (beta, 18 Dec 2026) - protocol 14: one last Christmas beta
**Not fully tested:** not tried in game yet.
Movement now works the way RAGECOOP-V (the GTA V co-op mod, MIT licence) keeps people in step:
- **People and horses are drawn where they are now, not where they were.** Copies were drawn about a tenth of a
  second in the past on purpose (to smooth uneven updates), plus the network delay; they're now drawn that far ahead
  along the way they're going.
- **Pulled into place every frame instead of jumped.** A copy moves at the host's speed plus a pull towards where it
  should be, stronger the further off it is; its walk or run only gives the animation. It turns halfway each frame.
- **Jumped only when the error adds up:** a copy a little off for a long time, or far off for a moment, is put in place;
  a stumble isn't. In view, walking round things still gets its chance first.
- **People sitting in a wagon or on a horse aren't moved on their own** any more, which pulled them out of their seats.
- **Copies that never appeared (#144, Szybowiec404):** most people and animals in random encounters were invisible to
  guests, with only their red marker on the map. A copy not drawn 2 s after it's made gets its outfit again, and a
  random outfit of its kind after 4 s. The log says how often.
- **Log only: how many far jumps players could see.** The once-a-minute desync line now says how many of the
  copies jumped to catch up were in view; most happen out of sight (far away or behind you), where nobody sees them.
- **Log only: joining a host far away.** The log now says when the move next to the host didn't hold (the game put you
  back where your own save left you, so the mod switched between your world and the host's until a second move), and
  every switch to the host's world says how far away the host was.
- **Log only: a partner's horse on your screen.** The log now says when your copy of a partner's horse is made again
  (and why: it vanished, they changed horse, or it was too far from theirs), when it can't be made, and when your copy
  of the partner falls off it while they're still riding (players saw a friend's horse throw them and sink into the
  ground on one screen only).

## 0.9.3-beta.8 (beta, 15 Dec 2026) - protocol 14
**Not fully tested:** built from bug reports, not tried in game yet.
From grosterr's write-ups #125 and #126 (thank you), and Szybowiec404's #143:
- **Log only: when a copy of the host's people can't be made.** Guests' logs show the game refusing to create copies
  of the host's people and animals, sometimes for minutes (NPCs missing on the guest's screen), while it holds 150
  people, its limit. The log line now says what fills it at that moment: the people around you, the copies, your own
  hidden people that still exist and everyone the mod made.
- **Guests hearing cutscene lines twice (#125):** a guest's copy of the host's cutscene kept speeding up or slowing down to stay in step, and changing speed mid-line doubled the audio. It now plays at normal speed unless it's more than 3 s out.
- **Mission dialogue and ride-double stop as soon as a host cutscene starts loading (#125),** not only once it plays: no dialogue over the cutscene, and a guest sitting behind someone gets off first.
- **NPC copies get off their horse when the host's NPC does (#126),** instead of staying mounted.
- **Fleeing people and animals stop what they were doing at once (#126),** instead of finishing a sitting or grazing animation before running.
- **Wagons in missions (#143):** our invisible stand-in driver gives up the driver's seat when the host's driver arrives. It kept it, and the copies after fought over seats thousands of times (Uncle falling off in "Polite Society, Valentine Style").

## 0.9.3-beta.7 (beta, 14 Dec 2026) - protocol 14
**Not fully tested:** built from player logs, not tried in game yet.
- **Copies no longer jitter in place.** Some copies of the host's people were put back in place every frame (up to
  3,000 times a minute in beta.6 logs) because the move didn't hold. A copy is now jumped at most once a second and
  runs to catch up in between. The log names the copy jumped most each minute and its state, to find the cause.
- **Busy NPCs keep doing what they do.** Copies of people sitting, smoking or working were told once; if anything
  interrupted them they just stood there (about 4 in 10 times in beta.6 logs). They're now told again every 3 s.

## 0.9.3-beta.6 (beta, 14 Dec 2026) - protocol 14
**Untested:** not tried in game yet.
- **NPCs stuck behind something only in the guest's game now walk round it.** A copy that stopped short (a cart, a
  crate, a door or another person in the way) was jumped forward after 1.5 s. When it's in view, the game's own
  pathfinding now walks it round first, for up to 5 s; it's only jumped if that gets it nowhere. Out of view it's
  still put straight in place.
- **A desync line in the log every minute:** how far behind the host's people their copies are (average and worst),
  how often copies were jumped, how often pathfinding helped, and how often copies of busy people (sitting, working)
  are really doing it. Logs from betas now show whether desync got better or worse.

## 0.9.3-beta.5 (beta, 14 Dec 2026) - protocol 14
**Untested with real players** (tested with a fake host on one PC).
- **NPCs riding horses follow more smoothly for guests.** A copied rider sat on its horse while the mod gave orders to
  the horse, which a ridden horse mostly ignores: it stood still, fell behind and was jumped forward every few seconds.
  The rider is now told where to ride, and the horse only gets the catch-up jumps when it's truly stuck. In a test
  (a host NPC riding a circle) the jumps dropped to about a third.
- **Hosts no longer send birds and fish** (except mission ones). They fly or swim where a copy can't follow, so their
  copies kept jumping, and they took places from people in the 192 the host sends.
- The log now says whether a jumped copy was a person, an animal or a ridden horse.

## 0.9.3-beta.4 (beta, 13 Dec 2026) - protocol 14
**Untested: a crash fix found in the logs, not yet tried in a real session.**
- **Fix (untested): crashes while showing the host's world to a guest.** Most of the game crashes left in 0.9.2 and
  the 0.9.3 betas happened while the mod was creating a copy of one of the host's people or animals. The mod let go
  of the person's model the moment the person was created, then gave them an outfit: the game could already have
  unloaded what the outfit needed. The model is now kept until the person is fully set up, the way the game's own
  scripts do it. When the game has no room left for more people, the mod now waits 5 s before trying any copy again,
  instead of retrying every model on its own. The log records each step of making a copy, so any crash left there
  shows exactly where.
- Stable 0.9.2's other main crash (the game closing when the mod stopped while you used "Appear as") was already
  fixed in 0.9.3-beta.1.

## 0.9.3-beta.3 (beta, 13 Dec 2026) - protocol 14
- **Online characters now act in story cutscenes.** With "Appear as" set to an Online character (or any other
  model), you used to stand still while the cutscene played around you: the mission gives the player their part only
  after the scene has loaded, and the game then turns down a body that isn't Arthur's (or John's). The mod now gives
  you the part as soon as the scene is made, which the game accepts, so your character plays Arthur's part. The scene
  puts Arthur's beard and hair on whoever plays him, so your character is dressed again once the scene starts and
  again when it ends.
- **The Character tab's camera follows what you're changing**, like Online's creator: it moves in front of you and
  frames your head (hat, hair, glasses...), upper body (shirt, vest, coats...), legs (trousers, belts, chaps...),
  feet (boots, spats) or your whole character (Appear as, outfit), gliding as you move through the rows and staying
  on the part while its preview list is open. The game's own camera comes back when you leave the tab.

## 0.9.3-beta.2 (beta, 13 Dec 2026) - protocol 14
- **A tidier, easier F10 menu** (from Rahhmi's suggestions): every on/off setting is a clear On/Off switch, settings
  are grouped under headings, and one help line explains the selected row. The menu reopens on the tab and row you
  left. Left and Right change a value straight away (switches, characters, outfits, Online parts, numbers), no Enter
  needed. Network rates and smoothing apply without a restart. Saved settings are unchanged.
- **The log now shows what the mod costs per frame** (average and worst every 5 minutes, and any single frame over
  16 ms), so lag reports can be checked.
- **enRage 0.9.7.1 support** (enRage co-op patch 0.6.0): the co-op link now works with the newest enRage (Systems
  tab, presets, PDOR support and the rest), with everything the patch did for 0.9.6. Hosts: update enRage to 0.9.7.1
  from its Nexus page. enRage 0.9.6 still runs, but without the co-op link.

## 0.9.3-beta.1 (beta, 13 Dec 2026) - protocol 14
- **Fix: guests can hurt and kill mission enemies.** Many story missions make their people take damage only from
  the player, so a guest's shots, passed to the host's game as the guest's, did nothing there: only the host could
  kill them. Now a guest hit that does nothing is applied as the host's, and a guest's finishing blow always kills.
  The log says when this happens ("guest hit on ...").
- **Fix: in-game updates now update the loader too.** Updating from the F10 menu only replaced the mod's dll, so the
  loader's features (Online characters' clothes without an unlocker, the model fake that keeps story missions working
  while you appear as someone else) never reached players who updated in game. Now an update also replaces
  RDR2Coop.asi when it changed, and a mod that finds an older loader at start fetches its own once. Either way the
  game asks for one restart.
- **Fix: falling through the world with "Appear as" set to your own character.** Picking yourself (e.g. Arthur as
  Arthur) still swapped your body for a fresh copy, again at every cutscene; the host fell through the world in
  missions. Picking your own character now changes nothing.
- **Possible fix: train doors.** A guest's copy of a train kept the game's default door locks, so mission trains
  (the train robbery) stayed shut for everyone but the host. Guests' train copies are now unlocked. Untested.
- **From grosterr (#134-#137, each tested by him with two players):**
  - **Fewer jumping copies in cutscenes:** a guest's area owner no longer flips between players several times a
    minute while the host is in a cutscene or a fade (each flip removed and spawned again every copy). A change away
    from the host must last 3 s.
  - **Cutscenes:** guests get every part of an intro cutscene when the host's list changes a second in, and an
    empty follow-on list no longer leaves a black screen.
  - **Join question:** the "bring back your money, horse and items? Y/N" question that held a join is now a panel
    on screen with a countdown, and F10 says "answer Y or N first".
  - **Story talk anywhere** ([Gameplay] StoryTalkAnywhere, off by default): hear the story's conversations wherever
    you are in the party.
  - The log says what caused slow motion (weapon wheel, satchel, Dead Eye).
- **Simpler installers:** they ask only your name and whether you'll host (join codes carry the address and
  password). A player who isn't hosting and has no address set is told how to host or join, instead of the game
  trying to connect to itself.
- Guides updated for join codes (README, player guide, Windows readme).
- **Fix: the F10 menu stopped working after a join address that couldn't be found.** Typing a name or a mistyped
  address in Direct join said "couldn't find ..." and then "Co-op error: NullReferenceException", and F10 did
  nothing until Insert or a restart. Now you stay "not in a game" with the menu working, as after "Stop hosting".
  The same goes for the new installers' "no address set" start, which would otherwise have left the menu off.
- **Fix: Insert (or the game closing) while appearing as another character** threw "Illegal call to Script.Wait()
  outside main loop" and skipped the rest of the mod's clean-up (partners' stand-ins, copies, doors, the mission
  party). The clean-up now runs; you go back to your own character if the game still has its model loaded, and
  the log says so if it doesn't.
- **Windows setup unpacked into the game folder** used to act as the uninstaller ("Remove RDR2 Co-op from your
  game? Press Enter"). It now says to unpack the zip somewhere else and run it from there, and changes nothing.
  Only the "RDR2Coop Uninstall.exe" copy in the game folder removes the mod.

## 0.9.2 (stable, 12 Dec 2026) - protocol 14
Stable: everything from 0.9.1-beta.36 to beta.39 below, plus:
- **Character tab in F10:** "Appear as", the outfit, and every part of an Online character (hair, beard, hat, shirt,
  coat and the rest) now have their own tab, next to Session. Each part is a row: Enter, scroll to see the pieces on
  you, Enter keeps one. (They used to be under Settings, inside a popup.)
- **Restart notice:** picking the Online man or woman now pops up "Restart the game now to enable full customisation"
  (their clothes load when the game starts), and the Character tab says so at the top until you do.
- **Join with the code I copied:** a new Session row joins with the join code on your clipboard, so you can paste
  the code a friend sent you instead of typing it.

## 0.9.1-beta.39 (beta, 12 Dec 2026) - protocol 14
- **Fix: hosting after beta.38 cleared your password.** The game's server needs a room password, so beta.38 hosts
  couldn't host. Now, with none set, the mod makes one and keeps it. You never type it: the join code carries it, so
  a friend with your code goes straight in, and nobody without the code can.
- **Copy your join code:** F10 twice > Session > "Copy my join code" puts it on the clipboard to paste to friends.
- Session's "Direct join" row now says it takes a join code or an address.

## 0.9.1-beta.38 (beta, 12 Dec 2026) - protocol 14
- **Join codes:** a host is now told a 16-character code like K7QX-2MRT-9PLA-B3CD (on screen when hosting starts, and
  in F10's status line). A friend picks Session > Direct join and types the code instead of an IP. It works without port forwarding, UPnP or
  "Public": the room list turns the code into the host's address and the mod connects them as usual. The same host
  keeps the same code while their internet address stays the same. Direct join still takes an address too.
- **The online games list is for show:** it shows who's playing, but you join a game with the host's join code
  (Session > Direct join), not from the list. Games on your home network still join from the list.
- **Saved passwords cleared, once:** passwords saved from old games made joins fail with "wrong password" even when
  nobody meant to set one. The first time this version runs, it clears them (and says so in game if there was one).
  Set a new one when you host if you want one.

## 0.9.1-beta.37 (beta, 12 Dec 2026) - protocol 14
- **Crash fix, part two:** beta.35's search for nearby people crashed less, but a few games still crashed while
  making the "volume" or "itemset" for it (the new log lines named the exact call). The mod now makes one of each and
  moves it, instead of making and deleting new ones several times per tick. If the game won't move them, it goes back
  to the old way and the log says so. Not tested in game yet.
- The version picker (F10 > More) also lists stable 0.9.0.1.
- **Online characters work without an unlocker:** pick "Online man" or "Online woman" in "Appear as" and restart the
  game: the mod's loader has the game load the Online character packs Rockstar already allows for Director Mode.
  Nothing is replaced on disk, and Online-only content (scripts, audio) stays off: that's what breaks story missions
  with the file-replacing unlockers (no need for one any more). [Coop] OnlineClothing=No turns it off.
- Online characters are now dressed the way Rockstar's own Online character creator does it (reset, body type, then
  each piece), so they have a full body and face: before, even with an unlocker, parts could be missing or float.
  Head, upper and lower body and eyes default to their first piece; each list starts with the game's named pieces.

## 0.9.1-beta.36 (beta, 11 Dec 2026) - protocol 14
- **Online characters** (Rahhmi's idea): "Appear as" now has **Online man** and **Online woman** (the game's own
  Online character bodies). Make it your own in F10 > Settings > "Online character: change your look": head, upper and
  lower body, eyes, hair, beard, and every piece of clothing (28 parts, about 12,500 pieces from the game's Online
  wardrobe). Scroll a part to see each piece on you, Enter keeps it, Esc puts back what you had. Your partners see
  it too.
- **"Appear as" in story missions (new, please test):** whoever you appear as (an Online character, John, anyone),
  the game's own scripts are now told you're your story character. So the game stops swapping you back, and story
  missions and cutscenes no longer need to make you yourself first. Tried in camp: no flip-back, camp works as usual.
  Not yet tried through a whole mission or cutscene: if one breaks, turn off F10 > Settings > "Appear as: in story
  missions too" and send your log.

## 0.9.1-beta.35 (beta, 11 Dec 2026) - protocol 14
- **Fewer crashes:** 27 of the last 28 crashes on betas 30 to 33 happened while the mod looked for the people
  around a point (a game "volume" and "itemset"). Matching the other player's people to ours made one such search
  per person, so a busy mission scene made dozens every tick. Now it's one search per frame, and each search checks
  that the game really gave it a volume and an itemset before using them (it falls back to the game's own list).
  If a crash still happens there, the log now names the exact game call.

## 0.9.1-beta.34 (beta, 11 Dec 2026) - protocol 14
- **Pause for everyone (#114):** opening the map (M) or the journal (J) now pauses every player's game too, the same
  as Esc. Before, only Esc and P were watched, so a pause through the map reached no one.
- **A game address that can't be found** (a typo, or a room whose host went offline) no longer throws an error inside
  the game: the screen says it couldn't find that address. It showed up 320 times in players' logs.
- Version picker: F10 twice > More > "Pick a version" installs any version
  from 0.9.0 on, newer or older (signed by the mod, like an update; your
  settings stay). Handy for going back to a version that worked better.

## 0.9.1-beta.33 (beta, 10 Dec 2026) - protocol 14
- The new guest features are now on by default: the host's mission
  objectives on your map and the mission name and objective text (beta.32),
  and guest story achievements (beta.26; still in dry run, so they're only
  logged, not unlocked). Players who updated in game had them off.
- Photo mode keeps every player's game paused while the photographer moves
  the camera (the game stops the mod's updates then, so the pause used to lapse
  after 3 seconds). (#131)
- Appear as another character (John, Sadie, Dutch...): you now wear that
  character's own outfits, with their hair and hat, instead of a random set
  of clothes. Pick one in F10 > Settings > "Appear as: outfit"; your partners
  see it too. (The game's wardrobe and shops only dress your story character.) (#131)
- Dual wielding shows: when you hold a gun in each hand, your partners see
  both, instead of one gun and an empty left holster. Partners need this beta
  too; older versions still see the one gun. (#131)

## 0.9.1-beta.32 (beta, 10 Dec 2026) - protocol 14
Pull request #130 by grosterr (from IceMunkz's #80, with Erekle2909's and
zzyrrup's work). Not yet tested with two players for the map markers.
- Guests can see the host's mission objectives: yellow markers and areas on
  the map, and a GPS route to the nearest one. F10 > Settings "Host's mission
  objective". Off by default.
- Guests see the mission's name and each objective as text, in their own
  game language. F10 > Settings "Host's mission name and objective". Off by
  default.

## 0.9.1-beta.31 (beta, 10 Dec 2026) - protocol 14
- Stable 0.9.0 players joining a beta host now get the host's story world
  again. Since beta.26 they silently stayed in their own story, so the host
  seemed to be "in another world", with different NPCs and missions (found
  from artic's report).
- When a guest's save folder can't be found, the game now says so and that
  they stay in their own story (before, the friend just seemed to be "in
  another world" with no message).

## 0.9.1-beta.30 (beta, 10 Dec 2026) - protocol 14
- Players who joined through the relay no longer lose their place in the
  session during a long loading screen or while paused (#127, found by
  grosterr).
- If your saves are in OneDrive and OneDrive isn't running, joining the
  host's story now tells you to start OneDrive and join again (before, you
  just stayed in your own story with no message).

## 0.9.1-beta.29 (beta, 10 Dec 2026) - protocol 14
Three more pull requests by grosterr (#122, #123, #124), each fixing a
reported problem. They're tested solo, but not yet with two players.
- Guests no longer hear the same mission conversation start over and over
  when their copy finishes before the host's (#122).
- Guests see the whole intro cutscene of a mission instead of 6 seconds
  and a black screen (#123, fixes #117).
- Guests who join through the relay get the mission party invite: the host
  asks again until everyone has answered, also after someone reconnects
  (#124, fixes #118).
- F10 shows how joining is going: "Connecting: trying directly...", then
  "getting through the routers..." or "using the relay...", and once
  connected, which way it got through ("connected through the relay").
- "A pause pauses everyone" now works for the pause menu too (it only
  worked for photo mode: the game stops the mod while its pause menu is
  open, so the pause was never sent). Partners see "<name> paused the
  game" until you close the menu. Untested in game.
- Hosts: a crash some of you hit while riding near Valentine or when a
  roadside encounter starts now leaves a more exact note in the log
  (which check of the nearby people it was on). Not fixed yet; this is
  to find it. Please keep log sending on.

## 0.9.1-beta.28 (beta, 9 Dec 2026) - protocol 14
- Easy uninstall: installing or updating now puts "RDR2Coop Uninstall.exe"
  in the game folder. Double-click it, press Enter, done. Uninstalling also
  cleans up leftovers from in-game updates.
- Simpler installer messages: if Windows blocks a change, it says exactly
  what to do in three short steps.
- Untested on Windows.

## 0.9.1-beta.27 (beta, 9 Dec 2026) - protocol 14
- Installer: uninstalling or updating no longer fails with "needs
  administrator rights" when you already are one. It now clears read-only
  files before removing them, waits for you to close the game if it's
  running, and when Windows still refuses, says why (the game or launcher
  holding the file, Windows "Controlled folder access" or an antivirus)
  and how to remove the mod by hand.
- Uninstalling keeps your save backups (RDR2Coop\backup) instead of
  deleting them.
- This installer can also uninstall 0.9.0 and older versions.
- Untested on Windows.

## 0.9.1-beta.26 (beta, 9 Dec 2026) - protocol 14
**Untested community pull requests.** This beta brings in four pull requests
by grosterr (#110 to #113) so more players can try them. None of them has had
a two-player test in game yet: expect rough edges, and send logs.
- Mission dialogue for guests (#113): in a mission party, story, stranger,
  side and camp conversations outside cutscenes (such as riding talk) play
  in the guest's game too, with subtitles in their own game language.
  F10 > Settings: "Mission dialogue" (on by default).
- Join from Chapter 1 or a running mission (#112): a guest whose own save
  is in Chapter 1 or in a story mission can now join. Their own mission is
  ended behind the fade and their saves are backed up first.
  F10 > Settings: "Join from chapter 1 or a mission" (on by default).
- Smoother joins, leaves and host changes (#111): they wait for a safe
  moment (not during a cutscene, loading or death), F10 shows what a join is
  waiting for, and stray positions outside the map are kept in bounds.
- Guest story achievements (#110): off by default. When switched on it
  starts in a dry run that only logs which achievements would be awarded.
- Older versions can still play with this one.

## 0.9.1-beta.25 (beta, 9 Dec 2026) - protocol 14
- First step towards guests hearing mission dialogue: during story missions,
  stranger missions and encounters, the game now writes to the log which of
  the mission's conversations is playing and its line. Nothing changes in
  play yet: the logs tell us whether this works in every mission before
  guests get subtitles, then voices.
- Untested in game.

## 0.9.1-beta.24 (beta, 9 Dec 2026) - protocol 14
- The mod's online services (game list, joining without port forwarding,
  the relay, beta logs) now use the mod's own address, list.rdr2coop.com.
  Some internet providers block the old workers.dev address: their players
  saw "Online list unavailable: The operation has timed out" and got stuck
  on "Calling" when joining. If the new address can't be reached either,
  the mod switches back to the old one for that session by itself.
- Players on older versions still use the old address and meet the same
  game list, so everyone can keep playing together while updating.
- Untested in game.

## 0.9.1-beta.23 (beta, 9 Dec 2026) - protocol 14
- The co-op menu's Session tab is a proper start page: Server browser (the
  Games tab), Direct join (type the host's address, then the password),
  Host your own game here / Stop hosting (closes your game to partners until
  you host or join again; the next game start hosts as usual), then your
  partner actions.
- The game list is only looked up when you open the Games tab (or press R),
  not every time F10 opens: opening the menu sends nothing over the network.
- "Support the mod" moved from the More tab to the end of the Session tab.
  The installer's last screen mentions the Ko-fi page too. Tips stay optional
  and buy nothing.

## 0.9.1-beta.22 (beta, 9 Dec 2026) - protocol 14
- Installer: when it can't download ScriptHookRDR2 (some PCs can't reach
  dev-c.com: "The remote name could not be resolved"), it no longer stops
  with "Something went wrong". It uses the zip if you've already saved it in
  Downloads or next to the installer; otherwise it tells you where to get
  it in your browser and waits for you to press Enter to try again.

## 0.9.1-beta.21 (beta, 9 Dec 2026) - protocol 14
- Installer: always asks which game folder to install to. It used to pick the
  only copy it found without asking, so a leftover copy (or an old launcher
  entry) on C: won even when the game is on another drive. Type or drag in
  any folder with RDR2.exe (or RDR2.exe itself); a wrong folder asks again
  instead of closing the installer.

## 0.9.1-beta.20 (beta, 9 Dec 2026) - protocol 14
- Guests' games could crash in a firefight when an enemy died in the host's
  game: the guest's copy of that enemy was told to die and, in the same
  moment, given its health back, every frame, so it never fell and the game
  finally crashed. Copies now die once; one that still won't fall after 3 s
  is removed (it doesn't come back while it stays dead). Thanks grosterr for
  the report (#116). Not tested in game.
- Crash logs ("crash trace:") now name which copied person the mod was
  spawning, dressing, arming or killing when the game crashed.

## 0.9.1-beta.19 (beta, 8 Dec 2026) - protocol 14
- Takes back beta.18's "Appear as Arthur or John sticks on your own screen":
  making the game treat a guest as John crashed the mod in a loop, failed
  Arthur's missions for that guest over and over, and reset clothes to
  Arthur's. Appear as works as in beta.17 again (partners see your pick).

## 0.9.1-beta.18 (beta, 8 Dec 2026) - protocol 14
- Appear as Arthur or John now sticks on your own screen too: the game treats
  you as that character (it used to switch you back after a second), so you
  can play as the real playable John, and use the barber and the tailor as
  him. Your partners and the host's world still know who you really are. A
  save made while you're the other character keeps that character in your own
  save. Not tested in game.

## 0.9.1-beta.17 (beta, 8 Dec 2026) - protocol 14
- Shopkeepers, barbers and the townsfolk you meet (the war veteran, Thomas
  Downes...) were invisible to guests, though you could hear them, so guests
  couldn't buy, get a haircut or talk to them. Guests now keep their own,
  visible and usable, and the host's copy of that person isn't shown on top.
  From a suggestion in #suggestions. Not tested in game.
- Photo mode pauses everyone, like the pause menu: "<name> is taking a photo".
- Crash logs: when the game crashed inside the mod, the log was meant to say
  what the mod was doing ("crash trace:"), but a bug stopped it from ever
  writing that line. Fixed.

## 0.9.1-beta.16 (beta, 8 Dec 2026) - protocol 14
- Slow motion "no one's": Dead Eye could still start in some games although
  it was switched off for the session (players' logs showed it minutes later).
  The switch-off is now kept on all the time, and if Dead Eye starts anyway
  outside story missions it ends at once (its meter is emptied). Story missions
  that need Dead Eye are left alone. Not tested in game.

## 0.9.1-beta.15 (beta, 7 Dec 2026) - protocol 14
- Slow motion is everyone's or no one's: F10 > Settings > "Slow motion:
  everyone's". On (as before): when any player's game slows (Dead Eye, the
  weapon wheel...), every player's game slows with it. Off: nothing slows
  anyone's game: the weapon wheel and menus don't, and Dead Eye is switched off
  for every player while in a session (it comes back when you leave or turn the
  setting on). The host's choice applies to every player, whoever triggers it
  (players on older versions follow their own). Not tested in game.

## 0.9.1-beta.14 (beta, 7 Dec 2026) - protocol 14
- In-game update with the game in Program Files (the Rockstar Launcher's usual
  folder): it failed with "Access to the path ... is denied", because only an
  administrator may change files there. Now Windows asks for administrator
  approval and the update goes in when you click Yes. Installs on an older
  version need this beta installed once with RDR2CoopSetup.exe first.

## 0.9.1-beta.13 (beta, 7 Dec 2026) - protocol 14
- Getting into wagons: people in the other game's wagons now walk up and climb
  in on your screen instead of appearing in their seat (when they're close and
  the wagon is still; far off, moving, or stuck after 6 s they're put in their
  seat as before). From a suggestion in #suggestions. Not tested in game yet.
- Appear as on yourself: the game still puts your own character back a second
  later on some installs; this beta keeps the chosen model loaded while you wear
  it and logs more, to find out why. Your partners see your pick either way.

## 0.9.1-beta.12 (beta, 7 Dec 2026) - protocol 14
- Appear as: in some games the game kept switching you back to your own
  character every second, so you flickered between the two and dropped your
  weapon each time. If the game puts your own character back twice within
  10 seconds of the switch, you now stay yourself (with your outfit) and
  partners still see the character you picked. The log says why ("appear as:"
  lines). Not tested in game yet.
- Windows installer: started from inside the zip without unpacking it, it
  stopped at "Installing" with "could not find a part of the path". It now
  says at once to unpack the whole zip first (right-click > Extract All) and
  changes nothing.

## 0.9.1-beta.11 (beta, 6 Dec 2026) - protocol 14
- Appear as: F10 > Settings > Appear as is now a list to scroll through (Dutch,
  Sadie, Charles, John and the rest of the gang, plus "Type a model name..."),
  and it takes effect at once.
- You now see yourself as that character too, not just your partners. For story
  missions and cutscenes you're your own character again (they're made for
  Arthur or John), with your outfit back, and the chosen one comes back
  afterwards. Animal models are still shown to the others only. The log says
  "appear as:" at each change. Not tested in game yet.

## 0.9.1-beta.10 (beta, 6 Dec 2026) - protocol 14
- F10 > Settings now has every setting players use, not just the on/off ones:
  - Appear to others as (AppearAs), join by address (server and port), your
    story saves folder.
  - Play in the host's world, your own missions as a guest, and the
    experimental ones (split up, companions, hand NPCs over). These touch
    story saves, so they only change while you're not in a session.
  - Update checks, the menu font, sending logs (betas) and the betas' mission
    recorder.
  - Every key: the co-op menu (F10), revive, chat, ping and the rest. Type a key
    name like F7, T or NumPad5.
  - The network values (send rates, smoothing, wagons and boats).
  Each row says when it takes effect, and a value that isn't valid is refused
  instead of saved. Not tested in game yet.

## 0.9.1-beta.9 (beta, 6 Dec 2026) - protocol 14
- Partners' guns (#97): when a partner held a gun that YOUR story hasn't
  unlocked yet (the Double-Action, the LeMat and others you buy or find later),
  the game refused it to their stand-in, so in your game they kept the default
  revolver or empty hands: no aiming shown, and their shots didn't look or sound
  like theirs. The stand-in now gets the partner's gun whatever your story has
  unlocked. If it still doesn't show, the log now says why ("stand-in weapons:
  ... not in hand"). Not tested in game yet.

## 0.9.1-beta.8 (beta, 5 Dec 2026) - protocol 14
- Running into a partner no longer knocks them over in your game only (#103):
  their stand-in can't be bumped down by players any more. When they really
  fall, you still see it. Not tested in game yet.

## 0.9.1-beta.7 (beta, 5 Dec 2026) - protocol 14
Not tested in game yet.
- Missing mod files: when a file of the mod's own .NET runtime is gone from the
  RDR2Coop folder (an antivirus, or a copy that didn't finish), joining a host's
  world failed with the same error every few seconds. The game now says which
  file is missing and to run RDR2CoopSetup.exe again (or copy the whole RDR2Coop
  folder from the zip); the log says "install: ... is missing".
- Crashes: when the game crashes the mod inside one of its own calls ("External
  component has thrown an exception" in scripts\RDR2Coop.Core.log), the log
  now says which steps the mod went through just before ("crash trace:"), so
  these crashes can be tracked down.
- A malformed shared-world packet can no longer use up memory.

## 0.9.1-beta.6 (beta, 4 Dec 2026) - protocol 14
- Fewer crashes in story cutscenes (#101): the beta's mission recorder (it read
  each mission's memory for the logs) is now off unless you ask for it
  ([Testing] RecordMissions=Yes). With it on, about 1 in 12 story cutscenes
  ended in a crash (154 of 1,832 in three days of logs); with it off about 1 in
  75. Utopia 2, Mudtown and others.
- Partners' guns (#97): their stand-in kept the game's default revolver and
  flipped back to it, so you saw the wrong gun (or none) and no aiming. It now
  holds only the gun they hold. The log says "stand-in weapons:" when it acts.
  Not tested in game yet.

## 0.9.1-beta.5 (beta, 4 Dec 2026) - protocol 14
Two fixes by IceMunkz (community fork, github.com/IceMunkz/rdr2-coop), thank you!
Not tested in game yet.
- Doors (#45): a door that's open in the host's game now swings open on guests'
  screens too, instead of only being unlocked and staying shut; a door locked in
  a guest's game that no script holds in the host's (a mission or robbery let go
  of it) is unlocked there too. The log says which doors it changed.
- Cover (#44): partners' stand-ins now take cover where they do, facing the same
  way, and leave it when they do. Players on older versions just don't see it.

## 0.9.1-beta.4 (beta, 4 Dec 2026) - protocol 14
- Saves in another folder: joining a host's story needs your own saves (they're
  backed up while you're away). The mod only looked in Documents\Rockstar
  Games\Red Dead Redemption 2\Profiles; now it also looks in the other usual
  places (OneDrive, a moved Documents folder, Saved Games, AppData, the game
  folder) and says in the log where it found them. Still not found: set
  [Gameplay] SaveFolder= in scripts\RDR2Coop.ini to the folder with your saves.
- Partners (and NPCs) no longer walk on the spot against a door or anything else
  that's only in your game until they're far behind: after 1.5 s stuck they're
  moved to where they really are (#98).
- Crash fix (#99): the beta's mission recorder crashed the game at the start of
  the MUD3B_MCS1 cutscene ("Mudtown" mission) every time; that mission is no
  longer recorded. Stable 0.9.0 never had this.

## 0.9.1-beta.3 (beta, 4 Dec 2026) - protocol 14
Two fixes on top of beta.2. Not tested in game yet: please keep sending logs.
- Two PCs on the same home network both hosting on the same port (27460) kept
  taking the "join without port forwarding" line from each other every few
  seconds, so friends often couldn't get in, or reached the other game. Now
  the first one leaves it to the other and says so on screen: to host both,
  give one a different Port in scripts\RDR2Coop.ini (e.g. 27461).
- Windows installer: if the two room passwords don't match (or come out
  empty, as some keyboards type nothing into the hidden prompt), it asks
  once more with the password shown as you type, instead of repeating.

## 0.9.1-beta.2 (beta, 3 Dec 2026) - protocol 14
- Same as beta.1, with more detail in the log when an NPC dies on a guest's
  screen but not the host's (seen mostly in random encounters: robberies,
  ambushes, prison wagons): what killed it, which game script owns it, fire,
  vehicle, distance. A body the host's game stands back up is now logged as
  that, not as a death. Nothing else changes; please keep sending logs.

## 0.9.1-beta.1 (beta, 3 Dec 2026) - protocol 14
Bigger gunfights for guests, and anyone's pause pauses everyone. Not tested in
game yet: please send logs (and #bug-reports) if anything is off.
- Guests now get up to 192 of the host's NPCs (was 48), from up to 424 m away
  (was 120 m): in a big shootout or a busy town the guest sees every enemy, not
  only the nearest 48. Uses more upload for the host (about 4x in a big fight).
  Ideas from a community fork.
- Mission enemies fight guests too: a story mission's enemies (and its people
  who dislike you) attack the guest on the guest's screen before the fight
  reaches them, so guests can take part in mission gunfights. Mission allies
  never turn on guests. NPCs in a fight are sent first.
- A body that's dead in the host's game no longer jumps back up on the guest's
  screen when the host's game reports it alive for a single moment; it needs
  two readings in a row.
- Pause: ANY player's pause menu now pauses every game ("<name> paused the
  game"), not only the host's. Players on 0.9.0 still only follow the host's.
  [Gameplay] HostPauseForAll=No (or F10 > Settings) turns it off for you.

## 0.9.0 (stable, 3 Dec 2026) - protocol 14
The betas 0.9.0-beta.8.6 to 8.14 as the new stable version. New for stable players:
- Join without port forwarding: friends can join a host whose router has no UPnP or whose
  provider shares one internet address (CGNAT); the mod opens a path through both routers, or
  goes through a relay when it can't. No settings to change.
- F10 > Settings: change the everyday settings in game (shared slow motion, host pause, name
  tags, chat, waypoints, your name...), saved to scripts\RDR2Coop.ini.
- The host's pause menu pauses everyone ("The host paused the game"). [Gameplay]
  HostPauseForAll=No turns it off.
- One download: RDR2-Coop-<version>.zip holds everything (Windows RDR2CoopSetup.exe, Linux
  setup.py, the server, the enRage co-op patch).
- Fixes: a typo in Port/HostPort/Server no longer stops the mod at start; F10 never shows an
  empty or 0.0.0.0 join address; clearer "online list unavailable" messages (and a retry);
  settings writes stay in their own section.

## 0.9.0-beta.8.14 (beta, 3 Dec 2026) - protocol 14
- A typo in scripts\RDR2Coop.ini no longer stops the mod from starting: a Port
  or HostPort that isn't a real port (like 220044) or a Server of 0 / 0.0.0.0
  used to end in "start failed" in the log with no co-op at all. The mod now
  says which setting was wrong ("settings:" line in the log) and uses the usual
  value instead (port 27460, Server 127.0.0.1).
- Hosting: when the router opens the port but doesn't say your internet address
  (often a second router in front of it), F10 no longer shows "friends join
  :27460" or "0.0.0.0:27460". It says the address is unknown and what to do;
  with joining without port forwarding (beta 8.10+) friends still get in.
- Not tested in game.

## 0.9.0-beta.8.13 (beta, 2 Dec 2026) - protocol 14
- F10 > Settings: a new tab for the everyday settings. Enter flips an on/off setting
  (shared slow motion, host pause, name tags, chat, waypoints...) and it works at
  once; your name and your game's name are typed in, and they and the hosting
  options (list online, router port, prefer to host) apply when you next join or
  host. Everything is saved to scripts\RDR2Coop.ini as before.
- One download: RDR2-Coop-<version>.zip now holds everything (Windows
  RDR2CoopSetup.exe, Linux setup.py, the server, the enRage patch). The separate
  Windows/Full/Server/Linux-Installer/enRage-Patch/ScriptHookDotNet zips are gone.
- Settings file writes stay inside their own section: turning off Chat or Ping no
  longer risks changing the Chat or Ping key under [Keys].

## 0.9.0-beta.8.12 (beta, 2 Dec 2026) - protocol 14
- F10 menu: "Support the mod" now just points to the Ko-fi page.

## 0.9.0-beta.8.11 (beta, 2 Dec 2026) - protocol 14
- The host's pause menu pauses everyone: while the host has the pause menu
  open, every player's game pauses too and says "The host paused the game", so
  nobody's world runs on without the others (a player's idea). Players run on
  again when the host closes the menu (or after 3 s without word from the
  host). [Gameplay] HostPauseForAll=No turns it off. Not tested in game.

## 0.9.0-beta.8.10 (beta, 2 Dec 2026) - protocol 14
- Joining without port forwarding: friends can join your game even when your
  router has no UPnP or your provider shares your internet address (CGNAT).
  The mod connects you through your routers by itself, or through a relay
  when the routers can't be connected. Rooms behind CGNAT are now listed in
  the Games tab too. The host and the friends joining all need this beta.
  Your log says which way each join went ("join:" and "rendezvous:" lines).
  Not tested in game; tested on a real network through the relay.
- When the online list or a log upload fails, the message now says the real
  reason instead of "see inner exception", and the list tries once more.

## 0.9.0-beta.8.9 (beta, 2 Dec 2026) - protocol 14
- Shared slow motion: when one player's game slows down (Dead Eye, the weapon
  wheel...), every player's game slows with it, so nobody's world runs ahead.
  It replaces beta.8.5's "no slow motion", which couldn't stop Dead Eye.
  [Gameplay] SharedSlowMotion=No turns it off (the old NoSlowMotion line does
  nothing now). Players on older versions don't share it. Not tested in game:
  your logs tell us how it goes ("slow motion:" lines).

## 0.9.0-beta.8.8 (beta, 1 Dec 2026) - protocol 14
- Story missions sync better: Companion play (a guest playing one of the mission's
  companions on the host's screen, new in beta.8.6) is now OFF unless you switch it
  on ([Gameplay] CompanionPlay=Yes). If your RDR2Coop.ini already says
  CompanionPlay=Yes from an earlier beta, set it to No.
- Fixed an error in the host's cutscene read ("IndexOutOfRange" in the log) that
  skipped the rest of that tick during some story cutscenes.

## 0.9.0-beta.8.7 (beta, 29 Nov 2026) - protocol 14
- Real bullets for the people you share: a partner's stand-in and a copied NPC
  now fire actual (harmless-to-you) bullets — tracer, crack and impacts where
  they land — instead of a muzzle flash and a borrowed carbine sound. What they
  hit is still decided only by the shooter's own game.
- NPCs fight in every game ([Gameplay] Brawling): an NPC brawling with a
  player — fists, knives, and animal attacks too — now has its copies fight
  that player (or their stand-in) everywhere, instead of the copy politely
  standing there. While you watch someone else's area your own melee defence
  is lowered, so a copy's swings don't hurt you twice (only the owner's game
  decides the hurt). Animal combat aims are shared as well.
- NPC health is shared: a hurt NPC's copies limp and weaken like the real one
  (before, a copy always looked and fought at full health).
- Lasso works across games ([Gameplay] Lasso): a lassoed NPC shows on the rope
  in every game, and your lasso on a copy catches the real NPC in the owner's
  game; letting go frees it there too.
- Greet, antagonize and defuse reach the real NPC ([Gameplay] Talk): doing one
  at a copy is passed to the owner's game, where the real NPC reacts (three
  insults and it may start a fight), and the copy turns to face you. Please
  test: how well the game tells us you greeted a copy is still being checked —
  if a greeting never lands, that's the known gap.
- NPC explosions reach everyone: dynamite an NPC throws in the owner's game
  now shows (and sounds) in the followers' games — before, it only hurt them
  out of thin air.
- Copied NPCs on horseback keep their weapons: a mounted copy now holds and
  fires its gun instead of riding unarmed.

## 0.9.0-beta.8.6 (beta, 29 Nov 2026) - protocol 14
- NPCs a guest knocks out stay down for everyone: a choke-out or clubbing of a
  copy is relayed to the owner's game, which knocks out the real NPC (before,
  the owner's NPC just stood there). Mission allies are still protected.
- Returning NPCs keep their identity (entity ids are held for two minutes after
  an NPC leaves the stream), so a rider going round the block no longer makes
  guests tear down and rebuild its copy: less pop-in, and copied NPCs keep
  their look instead of a fresh outfit roll.
- Fewer pops in towns: when a guest's game already has the very person the
  owner's stream sends (same model, same spot), it binds its own as the copy
  instead of deleting it and spawning a new one.
- Companion play (new, please test): in the host's story missions, each guest
  in the mission party plays one of the mission's companions (Dutch, Bill...)
  on the host's screen — the companion rides, walks, aims and fires with the
  guest, and the mission still sees its own cast. [Gameplay] CompanionPlay=No
  switches it off.
- Entity migration (testing, off by default): with [Gameplay] Bubbles=Yes and
  EntityMigration=Yes on every game, an ambient person you brawl with is
  simulated by your own game while you're close, so fists, grabs and knockouts
  land without a network round trip. Mission NPCs never migrate.

## 0.9.0-beta.8.5 (beta, 21 Nov 2026) - protocol 13
- No slow motion (new, please test): the weapon wheel, the satchel, Dead Eye
  and other slow motion run at normal speed, so the game stays in step with
  your partners. Story cutscenes keep their own timing. [Gameplay]
  NoSlowMotion=No gives the game's own slow motion back. Not tried in a game
  before release: if something still slows down, the log says "slow motion
  still seen" with how much; send it with the log.

## 0.8.0 (15 Nov 2026) - protocol 13
- The 0.9.0 betas are now the stable version. Everything since 0.7.70 is in
  (see the 0.9.0-beta entries below for the details), mainly:
  - Guests play in the host's story (camp, missions, progress) with their
    own character, money, clothes and horse; their own saves are backed up and
    guarded, and their own story comes back when they leave. Switch it off
    with [Gameplay] HostWorld=No. Back up your saves before trying it
    (Documents\Rockstar Games\Red Dead Redemption 2\Profiles).
  - Story cutscenes and mission parties for guests, spectating a partner while
    you're down, bubbles (off by default), the party list, chat, waypoints.
  - The co-op loader for everyone, with ScriptHookRDRDotNet switched off when
    it sits next to it (restart once when asked).
  - Fixes: no more staying dead, the game's yes/no answers read correctly with
    third-party ScriptHook builds, no hidden enemies shooting guests, wagon
    and train copies, riding double.
- The log lists your other installed mods and your ScriptHookRDR2 version.

## 0.9.0-beta.8.4.9 (beta, 1 Nov 2026) - protocol 13
- Fixed in some players' games: the mod misread the game's yes/no answers, so
  every check came back "yes". You counted as dead while riding around,
  partners saw you as dead, and partners' copies could stand frozen in a
  T-pose.
- ScriptHookRDRDotNet is switched off when the mod finds it next to its own
  loader (renamed .off, then a restart). It ran scripts\ mods like enRage
  outside the co-op loader, without the co-op patch. Your scripts\ mods run
  through the co-op loader instead.
- The log lists other installed mods and the ScriptHookRDR2 version, so bug
  reports show them without asking.

## 0.9.0-beta.8.4.8 (beta, 31 Oct 2026) - protocol 13
- No more staying dead: when the game killed you and the mod couldn't bring
  you back down within 5 s, it let the game's own respawn go ahead but then
  held it back again straight away, every frame, so you stayed dead until you
  restarted the game (it often happened right after joining). The respawn now
  goes ahead.
- While you lay dead, people near you no longer die "by your hand": a dead
  player's game counted every NPC near them as killed by them, and the host's
  NPCs died too.
- Invisible enemies for guests: your own game's fights (a gang hideout, a
  random encounter, enRage's grudges) no longer go on hidden next to you in the
  host's world. enRage is switched off while you're a guest (it runs on the
  host) and comes back 30 s after you host or leave. People from your own game
  who fight you or are hostile to you are removed; the rest stay hidden.

## 0.9.0-beta.8.4.7 (beta, 31 Oct 2026) - protocol 13
- The switch to the mod's own loader finishes in one start for players who
  still had an older RDR2Coop.asi in the game folder: the game had that file
  open, so it couldn't be replaced and the switch needed a second start. The
  old file is now renamed (RDR2Coop.asi.old-...) and the new one put in place.

## 0.9.0-beta.8.4.6 (beta, 31 Oct 2026) - protocol 13
- Everyone runs the mod's own loader now: the old ScriptHookRDR2DotNet version
  switches itself over the first time it starts, then asks you to restart the
  game. Your settings stay, and enRage 0.9.6 keeps working with co-op.
- How the switch works: it downloads this version's loader (signed by the
  mod), puts RDR2Coop.asi and the RDR2Coop folder in the game folder, moves the
  old scripts\RDR2Coop.dll into RDR2Coop\backup and switches
  ScriptHookRDR2DotNet off (ScriptHookRDRDotNet.asi.off). The installers do the
  same for everyone, enRage hosts included, and no longer delete your save
  backups in RDR2Coop\backup when they update.
- A partner's wagon stays with them: its copy in your game is held within
  about a metre, one stuck behind something jumps back into place after a
  second (one fell 50 m behind on screen before), and a new copy appears on the
  ground, not in the air.
- A copied wagon keeps its horses (a guest saw the host's wagon drive along
  with no team).
- Guests in the host's story: when the game asks whether to bring back your
  money, horse and items from the last session, joining waits for your answer.
  Answering after you had joined brought back nothing. Your own story is also
  saved before you go back into the host's.
- The co-op menu no longer stops with "index out of range" when the server
  list refreshes while it's open.
- Closing the mod or pressing Insert no longer shows "Co-op error: The script
  was aborted".

## 0.9.0-beta.8.4.5 (beta, 30 Oct 2026) - protocol 13
- Riding double works with your mount key: you were thrown off a partner's
  horse within a second, because the key that sat you behind them is also the
  game's dismount on a horse.
- Guests in the host's camp no longer see every camp member twice (your own
  camp's people came back each time they started a new chore).
- No more duplicate trains: the host sends a train once all its carriages have
  loaded, and a guest's game removes an old copy's carriages with it.
- Seated people and partners at a piano no longer float in mid-air: where your
  game has no seat at that spot, they stand on the ground.
- After the game kills you outright and the mod brings you back, Esc and the
  map stay usable (needs testing).

## 0.9.0-beta.8.4.4 (beta, 30 Oct 2026) - protocol 13
- What a guest buys in the host's story comes home: every 2 minutes the mod
  keeps the guest's own money, horse and items, and autosaves the guest's own
  story on the way back. If the game crashed in the host's story, the next
  start asks (Y/N) whether to bring back what you had there.
- Party down: if nobody revives you in 3 minutes, you bleed out and the game's
  own death goes ahead (respawn, mission fail, bounty as usual). Before,
  lawmen who kept shooting at a downed player meant you stayed down for good.
  The "you're down" message counts down.
- Party down: after the game kills you outright and the mod brings you back,
  Esc, the map and the minimap no longer stay dead (needs testing).
- The co-op menu's text can use the plain font: set GameFont=False under
  [Visuals] in RDR2Coop.ini if the menu shows no text (a translation mod that
  replaces the game's fonts).
- A partner's boat floats on your water, not metres in the air, and a boat a
  guest drives follows the host's own water level in the host's game.
- F10 twice: every version offers the other ones (stable, the fixes beta, the
  beta), each with a line on what it is.

## 0.9.0-beta.8.4.3 (beta, 30 Oct 2026) - protocol 13
- enRage saves its world again: with the mod's own loader every enRage save
  failed ("Could not load file or assembly 'System.Security.Permissions'" in
  enRage's log), so its nemeses, grudges and history started over each time
  the game started. The loader now carries that library. Install the zip
  (the RDR2Coop folder): the in-game update only swaps the mod file.
- enRage 0.9.6 works with co-op (co-op patch 0.5.0, built in: put the official
  enRage 0.9.6 files in scripts\ as its own instructions say). enRage 0.9.5.2
  now runs without the co-op link: update enRage to 0.9.6.
- Party down: a host brought back from a death no longer sits behind the
  game's black respawn screen after being revived, and a guest is no longer
  told "the host is in a cutscene" and blocked from reviving them.

## 0.9.0-beta.8.4.2 (beta, 30 Oct 2026) - protocol 13
- Riding double holds at speed: the game threw the passenger off at a canter
  or in a turn; now you stay on until your partner gets off, and you still
  come off, tumbling, if their horse goes down or they're thrown.
- Partners' weapons show: their stand-in often stayed empty-handed with some
  weapons (the Cattleman, the M1899, the lasso); the mod now checks the weapon
  is really in its hand and tries again until it is.
- Guests in the host's story: if your connection drops, you stay in the
  host's story for 30 s (your saves stay protected) and catch up when it's
  back, instead of going to your own story and straight back in.
- Guests in the host's story: if the game or the mod restarted while you were
  being taken back to your own story, it now always finishes the job. Before,
  a guest could be left in the host's story with saving unprotected.
- When the host's story can't start because your save folder wasn't found,
  the log now says why.

## 0.9.0-beta.8.4.1 (beta, 29 Oct 2026) - protocol 13
- Switch between stable and the beta from the co-op menu: F10 twice > More >
  "Switch to stable 0.7.64" (on a beta) or "Try the beta" (on stable 0.7.64
  and later). It downloads that version's mod file, checks it's signed by the
  mod, and puts it in place; press Insert to load it. Your settings stay. Not
  offered while you're a guest in the host's story. Some beta features also
  need the beta's own download (the zip) the first time.
- Riding double: sitting behind a partner on their horse no longer throws you
  off after a second or two. Your game used to give their horse orders
  directly while you sat on it; it now steers their stand-in in the saddle, as
  the game does with a gang member and a passenger.
- Guests in the host's story: the camp's horses near a guest are hidden (the
  host's show instead) rather than removed, which the camp put straight back
  every second.

## 0.9.0-beta.8.4 (beta, 29 Oct 2026) - protocol 13
- Guests play in the host's story: about 8 seconds after a guest joins, the
  guest's game switches to the host's story (camp, missions, progress) with
  no Load Game, and keeps the guest's own character, money, clothes and
  horse. The host's changes follow live while you play. Your own saves are
  backed up first (RDR2Coop\backup) and guarded: anything the game saves
  while you're in the host's story is moved aside and your own save put back,
  and your own story comes back when you leave. New, so back up your saves
  (Documents\Rockstar Games\Red Dead Redemption 2\Profiles) before trying
  it. [Gameplay] HostWorld=No turns it off.
- Bubbles (new, off by default, please test): each game keeps running the
  world round its own player, and players near each other see each other's
  people, horses, wagons and trains alongside their own; nothing a guest is
  doing is wiped when the host rides up. Where two players' worlds overlap
  there's one crowd, one set of trains and one of each gang member (the
  host's). In the host's story missions guests near the host see the host's
  world only, as before. Every player needs [Gameplay] Bubbles=Yes, or the
  old shared area is used.
- Guests and horses: a horse from the host's world that a guest gets on is
  now the guest's to ride (it used to snap back to where it stood in the
  host's game), and a guest's own horse is no longer cleared away.
- Story missions know who's who: the mod reads each mission's own cast (story
  missions, stranger missions and random encounters) for its allies and
  enemies instead of guessing, and sends the mission's key people first.
- A simpler RDR2Coop.ini: it now says up front that you only need to set your
  Name and that the co-op menu (F10 twice, Games tab) joins and hosts games
  and fills in the connection settings for you. The rest is grouped
  (connection, hosting, extras) and the old [Games] section is gone. Existing
  ini files keep working as they are.
- A game's name typed into Server= (instead of the host's address) no longer
  switches co-op off: the mod looks for a game with that name and joins it with
  your Password, or tells you on screen to pick one in the Games tab.
- Story cutscenes for guests: in a mission party, when the host's game plays a
  story cutscene, each guest close by now watches the same cutscene in their
  own game instead of a black screen. The host's character is played by the
  host's stand-in and the people, horses and wagons by the copies a guest
  already sees; anyone the scene needs that the host's game doesn't share, the
  scene brings itself. It keeps time with the host's (it plays a little faster
  or slower to catch up). If a cutscene won't play in a guest's game, the
  black screen is back for that one. [Gameplay] Cutscenes=No turns it off.
- The co-op menu (F10 twice) in the game's own pause-menu style: the game's
  fonts and ink-brush panel, tabs at the top right switched with Q and E
  (Session, Games, More), the list on the left and what the chosen row does
  on the right, and the keys along the bottom. On an ultrawide screen it
  keeps to the middle instead of stretching across it. The party list hides
  while the menu is open.
- The mod's own card and dice tables, contests and scoreboard are gone from
  the menu: playing together is moving to the game's own mini-games, starting
  with its poker ("Take a seat at the host's poker table"). The partner
  actions (emote, ping, give money, watch a partner) are under Session.
- Mission recordings, to make story missions sync properly: with beta logs
  on, while a story mission runs in your game, the mod records how the
  mission's own script memory changes (which values are people, vehicles or
  map markers, who dies and who killed them, cutscenes and checkpoints) to
  scripts\RDR2Coop.missions.log, which goes up with your other beta logs.
  Game state only: nothing about you or your PC. It only reads, never writes,
  and needs the mod's own loader (the main download, not the
  ScriptHookRDR2DotNet build). [Testing] RecordMissions=No switches it off.
  Needs the new RDR2Coop.asi from the zip (the one-press update keeps the old
  loader, which can't do it: the log says so).
- NPCs a partner kills die in the host's game too, again. A partner who
  killed someone outright (fists, a finishing move, a big hit) told the host's
  game, but the host threw that message away since beta.8 (it looked like too
  much damage to be real), so the person lived on there, and on the partner's
  screen dropped, vanished and came back (the log scan: 47 times in one of Big
  Kitty's fights; "my friend kills them and they fall off the map"). Hits over
  1000 damage now count as 1000 instead of being dropped.
- In a story mission, the host's allies can't be hurt on partners' screens.
  The host's game ignores partners' hits on its allies (hurting one fails the
  mission), so on a partner's screen they only died and came back. The host
  now marks them, and partners' copies of them can't be hurt (as the host's
  own horse already was); they can be again if they turn on the players.
- A copy that dies on a partner's screen but lives in the host's game gets
  back up where it fell instead of vanishing and coming back somewhere else.
  The host's game decides who dies.
- First version (being tested): a partner plays at the game's OWN poker. The
  host sits at one of the story's poker tables the usual way (hold E). A
  partner within 10 m picks "Take a seat at <host>'s poker table" in the
  co-op menu and plays one of the card players' seats: the host's game gives
  them that seat's cards, and their moves replace the card player's (the
  game deals and plays everything else as usual). The partner sees their two
  cards, the stacks, the board and their moves; they play the seat's table
  chips, not their own money; 40 s without a move, or getting up on their
  turn, folds. Both players need this version. For testing:
  [Testing] PokerTrace=Yes records the game's poker to
  scripts\RDR2Coop.poker.log, and [Keys] PokerForceFold= makes the next card
  player to act fold.
- Loading a save no longer switches co-op off until the game restarts: the
  game restarts its scripts on a load, and the loader tried to start .NET a
  second time ("hostfxr_initialize_for_runtime_config failed: 0x1", "loader
  idle"), so F10, Insert and every co-op key stopped. It now starts .NET once
  and only starts the mod again. (In every 0.9.0 beta so far.)
- Insert no longer makes enRage warn "two copies of enRage" (pointing at
  System.Private.CoreLib.dll): the loader kept the old scripts in memory after
  unloading them, so enRage saw its own last copy. Insert now waits until
  they're gone before loading the scripts again (the loader log says whether
  they went).
- Poker at the game's own poker tables, together (first version, being
  tested): stand at one of the story's poker tables, open the co-op menu (F10
  twice) > Play cards or dice here > "Poker at this table". Partners within
  10 m join from their co-op menu as for any mod table. Everyone sits in the
  table's real chairs (the table's own card player moves out of a chair one of
  you takes), the cards on the table are the game's card models (the town's
  own deck), with face-down cards in front of everyone still in and the
  cards turned up at a showdown, and your own two cards show at the bottom of
  the screen with the game's card faces. The hand itself is the mod's poker,
  dealt by whoever opened the table (as on the mod's other tables): the
  game's own poker isn't started. The table's card players play too: the
  ones still in their chairs are your opponents (Card player 1, 2... in the
  panel; the host's game plays them), so you can play alone or with partners.
  A card player in a chair one of you takes stands up and walks off, and the
  game's own cards and chips on that table are hidden while yours are dealt.
  Money won from or lost to them is real, as at the game's own tables. Up to
  6 at a table (4 players at most).
- A new look for the co-op menu (F10 twice): a header with the version and
  who's in the session, the rows grouped under Session, Play together, More
  and Games, a bar on the chosen row, servers in columns (players, where, or
  why one can't be joined), and the keys along the bottom. Same keys and rows
  as before; the password and search screens match.
- Partners' dives show: diving into water, the sprinting dive and diving out
  of the way of a horse, wagon or train. The diver's game sends the dive and
  their stand-in makes it (a leap into the water or forward; dives away from
  the nearest wagon or horse), and a dive into water no longer makes the
  stand-in go limp mid-fall. Both players need this version. For testing, each
  log says once what the game called your first dive of each kind, and
  whether a partner's stand-in really made it.
- An enRage version the co-op patch doesn't fit is now said on screen once,
  20 s after the game starts ("enRage 0.9.5.3 isn't supported by the co-op
  patch yet (it needs enRage 0.9.5.2)"), not only in the log.

## 0.9.0-beta.8.1 (beta, 26 Oct 2026) - protocol 13
- Partners wear their own clothes again. Since 0.7.3 a partner always showed
  in the default outfit: a timer that limits how often clothes are rebuilt
  started at a value that never counted as "long enough ago", so their look
  was received but never put on (Buck's question; no "look applied" line in
  any player's log since 0.7.3).
- enRage with the co-op patch needs no installer any more: the patch comes
  with the mod (RDR2Coop\enrage-coop-patch) and the mod's loader applies it in
  memory when it starts the official enRage 0.9.5.2 from scripts\, leaving
  your enRage file as it is (and sets enRage's PauseWorld=False, as the
  installers did). A copy the installer already patched runs as it is;
  another enRage version runs without the co-op link and the log says why.
  enRage itself now runs in the mod's loader (tried in game, loads cleanly);
  its co-op link with partners isn't tested yet. Keep ScriptHookRDR2DotNet
  (ScriptHookRDRDotNet.asi) out of the game folder, or it runs enRage instead. This
  part comes with the zip, not the one-press update (a new loader and the
  RDR2Coop\enrage-coop-patch folder).
- The bundled .NET runtime no longer carries createdump.exe (it only writes
  crash dumps on request; Nexus quarantined uploads with it).
- People who stayed invisible for guests in busy towns (Valentine's
  townsfolk in players' logs) appear again: when the game refuses to make a
  copy, its model is tried again 5 s later instead of being given up for the
  session (a model slow to load gets another try a minute later). The log says
  how many people the game holds when it refuses.
- The hiding of a guest's own camp and side-quest people (beta.8) skips
  everything the mod made itself: copied wagons' drivers, carried bodies and
  pelts, partners' waiting horses and far ambushes no longer go invisible.
- Party down: everyone in a session can go down now, the host too, instead of
  dying. If the game kills a player anyway (a one-shot kill, a fall, fire) while
  a partner could still revive them, its respawn and death camera are held back
  and they're brought back where they fell, down. Only when every player is
  down does the game's own death happen (a story mission fails, the game
  respawns you). A death screen no longer counts as a cutscene, so partners
  don't get the black "in a cutscene" screen for it. If bringing a player back
  doesn't work within 5 s, the game's respawn goes ahead (nobody gets stuck).
  New in this beta and not yet tried with partners.

## 0.9.0-beta.8-r2 (Nexus repack of 0.9.0-beta.8) - protocol 13
- The same mod as 0.9.0-beta.8. The bundled .NET runtime no longer carries
  createdump.exe, a Microsoft helper that only writes crash dumps when asked
  to; the mod never uses it.

## 0.9.0-beta.8 (beta, 26 Oct 2026) - protocol 13
- A downed player no longer gets up by themselves when the host's cutscene
  ends (#10): the 10 s "fight's over" timer is paused while the host is in a
  cutscene or loading, and a downed player whose controls get handed back
  (the mission party after a cutscene) stays down. The log says when the
  timer pauses and resumes.
- An NPC a guest kills outright (a punch, a finishing move) dies in the host's
  game too, instead of getting back up (#9). The body stays down for up to 3 s
  while the host's game catches up. Knockouts aren't passed on yet; the log
  notes each one, for testing.
- Guests' shots count on mission enemies in the host's story missions (#8):
  only hits on allies (friendly NPCs and the host's own group) are dropped
  now, instead of everything not already fighting. The host's log says, once
  per NPC, whether a guest's hit was applied or ignored and why.
- While the host is in a cutscene, mission-party members see a black screen
  that says so ("<host> is in a cutscene - you'll join them when it ends"),
  drawn by the mod: the game's own fade hid the old subtitle (#23).
- Double NPCs at camp (#4, Hypnos and Shatter): a guest's game kept the people
  its own scripts made (the camp's gang, side quests' strangers) while also
  showing the host's copies of them, so everyone appeared twice from the moment
  a guest joined at camp. They're now hidden while the guest shows the host's
  world and come back when it stops ([Gameplay] OwnMissionsAsGuest=Yes keeps
  them); the log says how many.
- Beta logs that never arrived: a player who switched them on by typing
  SendLogs=Yes into RDR2Coop.ini had no install id, and the log store refused
  every upload (the store now accepts those too). The mod now makes the id
  whenever logs are on, and F10 shows whether they go out ("beta logs: on, last
  sent 3 min ago" or "on, but sending failed: ...").
- Double NPCs for guests (#4), two causes found in players' beta logs: a guest
  whose own save is already in a story mission (chapter 1 runs as one long
  mission) now gets a warning every 30 s to load a save outside a mission and
  rejoin; and every switch of a guest's game to its own world now says why in
  the log (host too far, host silent, an activity), for the short switches
  seen in Lothos's log.
- A ListServer= setting that isn't a web address (an IP address, "Yes") no
  longer breaks the online list with "Invalid URI": the mod uses its own list
  and says why in the log. ListServer is the room list, not your server.
- enRage runs on the mod's own loader (no ScriptHookRDR2DotNet needed): when
  ScriptHookRDRDotNet.asi isn't installed, the loader runs ScriptHookRDR2DotNet
  scripts from scripts\ itself, through two stand-in DLLs in RDR2Coop\ that
  point their types at the mod's API, plus Microsoft's event log library. The
  co-op link to enRage works again, since both now share one runtime. Checked
  offline: every method of enRage 0.9.5.2, official and with the co-op patch,
  compiles against it; not yet tried in game. Comes with the zip, not the
  one-press update (new files in RDR2Coop\).

## 0.9.0-beta.7 (beta, 25 Oct 2026) - protocol 13
- The server's join line names each player's mod version and build ("mod
  0.9.0-beta.7 net48"), so a session's logs show who ran what (older mods show
  as "older than 0.9.0-beta.7"). A guest whose game build doesn't match the
  script globals is told in its log that its own missions can't be blocked
  (bug #4: two sets of mission NPCs).
- A room that can't be listed online says why in plain words instead of the
  list server's raw reply, and a host whose provider shares their internet
  address (CGNAT) isn't announced at all: nobody could join it. Both point to
  the free dedicated servers in the Discord's #find-a-partner.

## 0.9.0-beta.6 (beta, 25 Oct 2026) - protocol 13
- Betas can send your co-op logs to the developer automatically, so bugs get
  looked at without a report: asked once in game (Y/N, 90 s), kept in
  [Testing] SendLogs= in RDR2Coop.ini, nothing is sent on No or without an
  answer. On Yes the end of scripts\RDR2Coop.log (and the loader's and host's
  logs) goes up a minute after the start, every 10 minutes, after an error and
  when the mod stops; addresses, server names and user folders are blanked
  first, player names stay. RDR2Coop.log says what was sent and when. The
  co-op menu has the same switch ("Beta logs: ...").
- Partners' aiming shows with whatever gun their stand-in is holding: after a
  weapon change the game can keep the previous gun in hand for a while, and
  the aim pose was refused until the two matched (xCappO's log).

## 0.9.0-beta.5 (beta, 25 Oct 2026) - protocol 13
- Partners' aiming shows again when they aim from the saddle or a wagon seat:
  the game reported their own horse or wagon as the thing aimed at, so the aim
  point sat on themselves and the other games refused it. The camera's line of
  sight is used then.
- A host in a cutscene or a loading fade keeps running the shared area for up
  to 3 minutes instead of 20 s: before, their guests' games switched to their
  own world during every mission cutscene and back after, which doubled the
  NPCs and made animals vanish and reappear (Kaz and xCappO's report).

## 0.9.0-beta.4 (beta, 25 Oct 2026) - protocol 13
- More diagnostics: when a partner's aim pose isn't shown, the log says why,
  once per weapon.

## 0.9.0-beta.3 (beta, 25 Oct 2026) - protocol 13
- Diagnostics in scripts\RDR2Coop.log for a report that a partner's aiming or
  hits don't show: what weapon each partner sends and when they aim, whether
  their stand-in got the weapon, hits sent and received, and copies that died
  in your game but not in the owner's.

## 0.9.0-beta.2 (beta, 25 Oct 2026) - protocol 13
- Everything from 0.8.0-beta.2.8 and 2.9 (joining online servers from the list
  fixed, no more T-posing partners) is in this build too.
- No .NET to install any more: the mod now loads itself (RDR2Coop.asi + an RDR2Coop
  folder with its own .NET 9) and needs only ScriptHookRDR2. On Linux/Proton the .NET
  Framework 4.8 step is gone. Unpack, run the installer (or copy the two items into
  the game folder) and play. Had the mod before? Delete scripts\RDR2Coop.dll: the
  installers do it; settings in scripts\RDR2Coop.ini are kept.
- enRage hosts keep the ScriptHookRDR2DotNet version (new optional download
  RDR2-Coop-ScriptHookDotNet-<version>.zip): the enRage link only works there for
  now. Only one version may be installed; with both, only the ScriptHookRDR2DotNet
  one runs and scripts\RDR2Coop.Core.log says so.
- The in-game update keeps working on both versions (press Insert to load it, as
  before); a change to the loader or the bundled .NET will say to download the zip
  again. The mod's logs are scripts\RDR2Coop.Host.log, RDR2Coop.Core.log and
  RDR2Coop.log.

## 0.8.0-beta.2.9 (beta, 25 Oct 2026) - protocol 13
- Partners' stand-ins no longer freeze in a T-pose (the 0.7.3 fix): with some
  outfits the game lists the clothes in a changing order, so the look was
  re-sent and the stand-in's clothes rebuilt every 2 s, which resets its pose.

## 0.8.0-beta.2.8 (beta, 25 Oct 2026) - protocol 13
- Joining a server from the online list works again: since beta.2.5, Enter on
  a listed server (dedicated ones included) opened the scoreboard instead of
  asking for the password. Servers found on your own network were fine.

## 0.8.0-beta.2.7 (beta, 25 Oct 2026) - protocol 13
- A guest's own story missions no longer start: standing at a mission marker as
  a guest (which the mission party does to you) used to start your own copy of
  the host's mission on top of theirs, so you saw two of every mission NPC.
  Only the host's story is the shared one; [Gameplay] OwnMissionsAsGuest=Yes
  brings a guest's own missions back.
- The mission party is now really on by default: the host's game starts it as
  soon as a second player is on the server, so nobody has to start one for a
  mission or a legendary animal (beta.2.6 still needed the host to start it, or
  a cutscene). The co-op menu row is now a switch: "Mission party: on (switch
  off)" / "off (switch on)". Money the host makes is shared with members only
  during a story mission (free-roam cash stays the host's).

## 0.8.0-beta.2.6 (beta, 25 Oct 2026) - protocol 13
- Mission party by default: when the host starts a mission (or a party from the
  co-op menu) everyone is in, no Y to press. Members close to the host follow
  as before (faded out for the host's cutscenes, put next to the host after).
  A member far from the host is asked before being moved: "going to <host> in
  30 s", N stays put for 5 minutes, Y goes at once, no answer goes after 30 s.
- You share the host's world (their people and animals) from 200 m instead of
  150 m, and keep it until 300 m instead of 250 m. Note the game itself only
  loads the world a few hundred metres around each player, so sharing can't
  reach much further than this: stay together for shared encounters.

## 0.8.0-beta.2.5 (beta, 25 Oct 2026) - protocol 13
- Groundwork for playing together: the co-op menu takes rows from features, a pick-list and a
  number prompt for them, the mod's cash helper, session stats, and switches in [Games].
- The co-op menu has a "Support the mod" row: every tip goes to the Wildlife Conservation Society.
- Scoreboard (co-op menu > Scoreboard, or a key: [Keys] Scoreboard=): everyone's kills (people/animals),
  times down, revives, money won and lost at the mod's tables and contest wins, top right under
  the party list. The game that runs an area counts the kills in it, so what you shoot in a
  partner's world counts for you. [Convenience] Scoreboard=No turns it off.
- Horse races (co-op menu > Start a contest > Race): the player who starts one sets a map waypoint as the
  finish and picks whether it's on horseback only; everyone within 60 m of them is in, a 10-second countdown,
  GO, and the first to the finish (within 15 m of it) wins. The finish is on your map and marked in the world;
  the standings top right show who's in with their times and how far the rest have to go. The race ends when
  everyone's in, a minute after the first finisher, or after 10 minutes; the winner is named for 15 seconds,
  and wins count on the scoreboard. Anyone can quit a race from the co-op menu: they come off everyone's
  standings and the race goes on without them (the starter calls it off for everyone). The starter's game
  only lets in partners it sees nearby, and a contest that goes wrong is called off for everyone rather
  than getting in the way of co-op. Partners need 0.8.0-beta.2.5 too; [Games] Race=No turns it off.
- Hunting contests (co-op menu > Start a contest > Hunting): the starter picks 3, 5 or 10 minutes, everyone
  within 60 m of them is in, and after the countdown whoever gets the most points for the animals they kill wins.
  The bigger the animal, the more: 1 for small game and birds, 2 for foxes, coyotes, turkeys and birds of prey, 3
  for deer and wolves, 5 for elk, cougars, panthers, black bears and alligators, 8 for grizzlies, bison and moose,
  15 for the legendary boar, bison and bull gator and the lion. Horses, dogs, cats, farm animals and people never
  count. Each kill pops up with its points; the standings top right show the time left and everyone's points, and
  at the end the winner and the biggest animal of the hunt are named for 15 seconds. What you shoot in a partner's
  world counts for you as on the scoreboard. Partners need 0.8.0-beta.2.5 too; [Games] Hunting=No turns it off.
- Watch a partner while you're down or dead: press F9 (or F10 twice > Watch <name>) and the camera
  follows them from behind, F9 again for the next partner, Esc to stop; you're back in your own view
  when you get up or respawn. Only partners close enough to see (their character is in your world) can
  be watched; not during story cutscenes or missions. Partners don't need 0.8.0-beta.2.5 for this;
  [Convenience] Spectate=No turns it off (F9 then teleports as before).
- Pings (co-op menu > Ping where I'm looking, or a key: [Keys] Ping=): marks the spot you look at, up to
  200 m away, for everyone: a marker on their map and a tall blue beam on the spot for 12 seconds, with
  "Arthur: look here (120 m)" and a short sound. You see your own in gold. One ping every 2 seconds, none
  during a story mission or at a card table. Partners need 0.8.0-beta.2.5 too; [Convenience] Ping=No turns it off.
- Give money (co-op menu > Give money to a partner): pick who, type how many dollars ($10,000 at most, and never
  more than you have), and it goes from your cash to theirs. If their game doesn't take it within 10 seconds
  (they left, are in a story mission or at a table, or are on an older version) it comes back to you; your game
  sends it again every 2 seconds meanwhile, so a lost packet doesn't send it back. Money a partner gives the host
  of a mission party isn't shared out as mission money, and gifts don't count as winnings on the scoreboard.
  [Convenience] GiveMoney=No turns it off.
- Emotes (co-op menu > Emote, or a key: [Keys] EmoteMenu=): wave, tip your hat, point, come here, clap,
  laugh, nod yes or wave it off, and your partners see your character do it. They're the game's own
  gestures, on the upper body, so you can keep walking or riding while you do one. Not in a cutscene or
  story mission, at a card table, while down or in a wagon. Partners need 0.8.0-beta.2.5 too; [Convenience]
  EmoteMenu=No turns it off.
- Card and dice tables to play against each other: co-op menu > "Play cards or dice here", pick the game and the
  stakes ($0.50 to $25), and the table opens where you stand. Partners within 10 m get "Join <name>'s <game> table"
  in their co-op menu; up to four sit down on the ground and the hands deal themselves. To each hand you bring up to
  50 times the stakes from your own cash (short of the stakes, you sit that hand out); when it's your move a list
  of moves opens by itself (Esc hides it, the co-op menu's "Your move at the table" brings it back, and after 45
  seconds the table moves for you). What you win or lose is paid in cash when each hand ends and counts on the
  scoreboard. "Leave the table" gets you up; so does walking more than 15 m off, going down or starting a
  mission, or sitting down at one of the game's own tables. Getting up mid-hand forfeits it (you still pay what
  you'd put in, however long the rest of the hand takes); if the player who opened the table gets up, it closes
  and they forfeit too: a hand that's then decided (one player left, or the house's hand at blackjack) is paid,
  any other hand being played is off. While you sit, co-op leaves you be as at the game's own tables (no mission
  party fades, F9 waits). Everyone at the table needs 0.8.0-beta.2.5; each game has its switch in [Games], and
  HighCard=Yes there adds a sample game to try it with.
- Liar's dice, the game from the first Red Dead, at the mod's tables (co-op menu > Play cards or dice here >
  Liar's dice): 2 to 4 players, five dice each that only you can see; the panel shows how many everyone has left.
  In turn you bid how many dice on the whole table show a face ("4 fives"), each bid higher than the last (more
  dice, or the same number of a higher face); ones are wild and count for any face, except when ones are bid.
  Instead of raising you can call "Liar!" (if the bid was too high the bidder loses a die, if not you do) or
  "Spot on" (if it's exactly right everyone else loses a die, if not you do). Then everyone's dice are shown,
  fresh ones are rolled and the loser starts the next round (the caller, after a right Spot on). Everyone puts
  the stakes in at the start and the last player with dice takes the pot; getting up mid-game loses you your dice
  and your stake. Your move's list offers the sensible bids (never ones: with nothing to make up for it, a bid on
  ones is the worst at its count), Liar! and Spot on; after 45 seconds the table makes the smallest raise for
  you. Everyone at the table needs 0.8.0-beta.2.5; [Games] Dice=No turns it off.
- Shooting contests (co-op menu > Start a contest > Shooting): pick 10 or 20 bottles and 30 or 60 seconds, and
  at GO a row of bottles stands on the ground 12 to 18 m ahead of where the starter stood, in the same places for
  everyone within 60 m of them. Everyone shoots their own bottles: each game stands its own, so you only see
  yours, and your partners' characters seem to shoot at nothing (they're breaking the bottles in their game).
  The standings top right show how many each of you has broken and the time left; the most bottles wins, a tie
  goes to whoever got there first, it ends at the time or once everyone has broken all of theirs, and wins
  count on the scoreboard. A story mission or cutscene takes your bottles away (what you broke still counts).
  Partners need 0.8.0-beta.2.5 too; [Games] Shooting=No turns it off.
- Dominoes at the mod's tables (co-op menu > Play cards or dice here > Dominoes): All Fives for 2 to 4 players
  with a double-six set, 7 tiles each for two and 5 each for three or four. Match an open end; the first double
  laid is the spinner, and once both its sides have tiles its top and bottom take them too. Whenever the open
  ends add up to a multiple of 5 you score that many; with nothing to play you draw from the boneyard, and pass
  once it's empty. Playing your last tile scores the others' pips (rounded to the nearest 5); when nobody can
  play, the fewest pips scores the difference. The first to 100 wins the stakes from each of the others. Only you
  see your tiles, each move in the list says what it scores, and after 45 seconds the table plays for you.
  Getting up mid-game forfeits it (with two players the other wins at once). [Games] Dominoes=No turns it off.
- Quick-draw duels (co-op menu > Start a contest > Duel): pick a partner standing within 20 m of you. After the
  countdown you both get "Holster and face <name>" and, three to five seconds later (a different wait each time),
  "DRAW!" with a short sound; until then neither of you can aim or fire. The first to put a shot into the
  other wins: each game times its own shot from its own DRAW, so a slow connection favours nobody. Fire too soon
  and you lose; nobody hits within 30 seconds and it's a draw. "DUEL vs <name>" top right says how it's going and
  who won (and how fast), the loser is knocked off their feet, and wins count on the scoreboard. Anyone else
  nearby just watches. Both of you need 0.8.0-beta.2.5; [Games] Duel=No turns it off.
- Blackjack at the mod's tables (co-op menu > Play cards or dice here > Blackjack): the player who opens the
  table deals and is the house (a round waits while they're short of the stakes). Each round everyone else bets
  1, 2 or 5 times the stakes or sits it out, then in turn hits, stands or doubles down (twice the bet, one more
  card); the dealer draws to 17 and stands on every 17, soft ones too, and a dealer's blackjack ends the round at
  once. Blackjack pays 3 to 2, a win pays even money and a tie gives your bet back. The house wins your losses
  and pays your wins from its own cash, but it never loses more than 10 times the stakes per player in a round
  (nor more than the cash it brought): past that every win is cut by the same share, and the table's panel says
  so. No splitting or insurance in this version. Get up mid-round and your hand stands: a losing hand still pays,
  a winning one gives your bet back. If the house gets up, everyone's hand stands and the dealer's plays out,
  paid as usual. Everyone at the table needs 0.8.0-beta.2.5; [Games] Blackjack=No turns it off.
- Poker at the mod's tables: Texas hold 'em against each other, 2 to 4 players. Pick Poker under "Play cards or
  dice here": the stakes are the big blind and the small blind is half of it; the dealer button moves round the
  table each hand. Each hand you bring up to 50 big blinds of your cash, and you can't lose more than that. On your
  move: check or call, raise (the smallest raise, twice that, the pot, or all in) or fold; after 45 seconds the
  table checks for you, or folds if there's a bet to call. All-ins get side pots, so you only win what you could
  cover, and at the showdown everyone still in shows their cards and the best five of seven wins; the panel names
  the winning hand. Only you see your own cards. Cards are written as two letters, rank then suit (As is the ace of
  spades, Td the ten of diamonds). Getting up mid-hand folds your hand (what you put
  in stays in the pot). Everyone at the table needs 0.8.0-beta.2.5; [Games] Poker=No turns it off.

## 0.8.0-beta.2 (beta, 25 Oct 2026) - protocol 13
- Betas now update in-game to the next beta (F10 twice > Update), and to the
  full 0.8.0 when it's out. 0.8.0-beta.1 can't see betas, so this one is a
  one-time manual install.
- Pausing no longer breaks the session. While the pause menu (or alt-tab, or a
  loading screen) was open the game couldn't tell the server it was still
  there, so after 10 s the server dropped you: the host lost the host role for
  good and their game then showed the partner's people on top of their own ("two
  of each NPC"), with the story, clock and weather now the partner's. Now the
  mod keeps your seat for as long as your game is running, frozen or not (a
  game that has hung keeps it too, until you close it): nobody is dropped or
  demoted, your partners just see you (and your NPCs, if your game runs the
  area) stand still, and if you stay paused for more than 20 s their games run
  their own surroundings until you're back. Shots and hogties they land on
  your NPCs meanwhile count when you're back; their explosions from that time
  don't go off in your game on resume, and NPC shots at your stand-in don't
  hurt you. If the server really did lose you (a dead connection for more than
  10 s) the mod says so and rejoins cleanly, and the player set up as the host
  (PreferHost=Yes) gets the host role back when they rejoin within two minutes,
  unless the player who stood in prefers hosting too (dedicated servers need
  this version's relay.py for that). NPC copies the mod lost track of are
  removed within a second. A partner still on 0.7.x is still dropped by the
  server when they pause.
- When the player whose game runs the area gets off their horse (their own or
  any other they rode), you no longer see that horse twice (their stand-in's
  horse waiting where they got off, and a copy of the real one): the waiting
  horse stands for it (new in 0.8.0-beta.1).

## 0.8.0-beta.1 (beta, 24 Oct 2026) - protocol 13
- "No UPnP router" should be rarer: the mod now asks for the router on every
  network adapter (a VPN or virtual adapter could swallow the question before),
  asks the router directly too, and asks twice. RDR2Coop.log says what answered.
- You see what your partners carry: a body or a hogtied person over their
  shoulder, a carcass or a pelt on their shoulder, and what's on their horse,
  ridden or waiting for them (the biggest thing, when it carries several). It's
  only a copy, for show (nothing to loot or skin), and a hogtied person shows as
  a limp body. Both of you need 0.8.0; [Visuals] Carrying=No in RDR2Coop.ini
  turns it off.
- Groundwork: players' poses, shots, aim, actions, what they carry and how wet
  or dirty they are travel with their position (older versions skip it), and
  RDR2Coop.ini has a [Visuals], [Gameplay] and [Convenience] switch for each
  new part.
- Your partners' clothes get wet when they've been in the water and muddy as
  they get dirty (clean again after a bath), and their character sits on
  benches and chairs, leans on rails, sits or kneels at the campfire and lies
  on a bedroll when they do, getting up when they do. Wear= and Emotes= in
  [Visuals] turn these off, both ways.
- The host's story missions are on the guests' maps: between missions, a
  yellow marker named "<host>'s mission" shows where each story mission the
  host can start begins ([Gameplay] Markers; guests on 0.7.x don't see them).
  In a mission party, a guest who gets to one first can call the host over:
  the host sees a prompt and only moves if he presses Y ([Gameplay]
  MissionSteps). The markers inside a
  mission the host is playing can't be shared (each mission keeps them to
  itself), and guests can't talk, open or pick things up for the host. The old
  marker scan ([Testing] ObjectiveScan), which crashed the game, is gone.
- The update check offers a release to players on its beta.
- A party list at the top right of the screen: everyone in the session with
  their health, DOWN when they need reviving, how far away they are and which
  way (N, NE...), and whether they're in a cutscene or far away. It shows for
  a few seconds when you press F10 and when someone joins, leaves or goes down;
  PartyList= under [Keys] in RDR2Coop.ini sets a key that keeps it on. It
  hides during cutscenes, in the pause menu and on the map. Partners on 0.7.x
  show without their health. [Convenience] PartyList=No turns it off.
- A partner's horse waits where they leave it: when they get off, it stays
  standing there (nobody else can ride it, and it doesn't kick), and when they
  come back they get on that same horse. It goes when they ride another horse,
  after 10 minutes unridden, or when they leave or ride out of range.
  Horses=No under [Visuals] in RDR2Coop.ini turns it off.
- Partners' names show over their heads when they're on screen within 40 m,
  smaller the further away they are; not during cutscenes or while the screen
  is black. Names=No under [Visuals] turns them off.
- Your partners' characters crouch when they crouch, jump when they jump,
  climb and vault after them (or are put up beside them if they can't
  follow), swim after them instead of drowning, and go limp when they're
  knocked over or fall a long way. Partners on older versions don't send
  how they move, so theirs don't crouch or jump. [Visuals] Stance=No in
  RDR2Coop.ini turns it off.
- Shared waypoints: set a waypoint on your map and your partners see it on
  theirs as "<your name>'s waypoint" (it goes when you clear it). The host's
  waypoint is also your GPS route whenever you haven't set one of your own;
  yours always wins. Waypoint=No under [Convenience] in RDR2Coop.ini turns it off.
- Your partners aim and fire in your game: their character raises its gun to
  where they aim (locked on or free aim, standing or walking), and each shot
  they fire shows a muzzle flash with a gunshot. Their shooting hits exactly
  as before; their character in your game only shows it and fires no bullets
  of its own. Partners need 0.8.0 too; [Visuals] Aiming=No turns it off.
- Your dynamite, fire bottles and fire or dynamite arrows go off in your
  partners' games too, not only in yours (explosive rounds should as well: not
  tried yet). Where your partner's game runs the area, the blast is real there:
  its people are hurt or thrown, and they know it was you. Everywhere else it
  is seen and heard. Your partners' explosions never hurt you, your horse or
  another player (the fire a fire bottle leaves still burns, like any fire), and
  in a story mission they don't hurt your allies either. Explosions=No in
  RDR2Coop.ini [Gameplay] turns it off.
- Crimes count for whoever did them ([Gameplay] Law): shoot someone in a
  partner's world and their game doesn't take the blame. If a witness saw you
  kill someone, or shoot or kill a lawman, your own game gives you the wanted
  level and bounty for it, in that region, and the lawmen there who saw it
  come after you. Wounding townsfolk, animals and horses don't count yet, and
  story missions keep their own law.
- Trains: every kind of train in the game now shows up for your partners. The
  mod knew 12 of the game's 85, so handcarts, the Saint Denis trolleys, mine
  carts and the story's own trains (Leviticus Cornwall's, for one) were left
  out; a train that matches none (cars uncoupled) shows as the nearest kind.
  A partner riding in an engine or a handcart sits in it in your game instead
  of running alongside, and if you take the driving seat of a train in a
  partner's world, their train keeps your speed, so everyone sees you drive it
  (not during their story mission; they need 0.8.0 too, or your train and
  theirs part ways). [Gameplay] Trains=No turns this off.
- Text chat: press T, type a message (up to 200 letters) and press Enter, and
  everyone in the session sees it with your name, on the left of the screen,
  for 10 seconds (partners need 0.8.0 too: 0.7.x doesn't show it). One message
  a second; it doesn't open during cutscenes. T is free in story mode
  ([Keys] Chat= picks another key, [Convenience] Chat=No
  turns chat off). Chat is written to RDR2Coop.log too, so it is in the logs
  you send with a bug report.
- Ride double: next to a partner on their horse, press F (the mount button) to sit
  behind them, and dismount to get off; you're also put down when they get off or
  leave. They see you sitting behind them (partners on older versions see you on
  foot beside their horse). RideDouble=No under [Convenience] turns it off;
  RideDouble= under [Keys] gives it a key of its own.
- Doors match where you share a partner's world: when their game locks a door,
  unlocks it or holds it open (a shop shut for the night, a mission door), yours
  does the same, and goes back to how your own game had it once you leave (it
  never locks one as you go). Open a door there, or kick one in, and it opens in
  their game too, except a locked door in their story mission: that one is theirs
  to open. A door never locks you inside a building: it locks once you're out.
  Crates, fences, tables and other things smashed there break in the other
  players' games too. [Gameplay] Doors=No in RDR2Coop.ini turns it off.
- Poker, blackjack, dominoes and five finger fillet work in co-op, in town and
  in camp: while you play, co-op leaves you be. The mission party doesn't fade
  you or bring you over to the host, you don't go down, F9 and the Y/N questions
  wait, the host's enRage sends nobody after you, the table's players stay put,
  and co-op's messages wait until you get up (keys you press still answer). The
  games' own fades no longer fade your partners, and the host's card winnings
  aren't shared as mission money. Partners see you sitting at the table, and F10
  shows "(playing poker)" by your name. MiniGames= in [Gameplay] turns it off.
- Mini-games and activities ([Gameplay] MiniGames): while you fish, play five
  finger fillet (or poker, blackjack, dominoes), do the epilogue chores (milking,
  mucking out, building), take a hotel bath, sit in the barber's chair or watch a
  show, co-op leaves your game alone: it runs the world around you itself (your
  fish and your opponents stay, nobody is cleared away), the mission party
  doesn't fade you out or bring you back to the host, and the host's clock waits
  until you're done (mini-games slow the clock down). Your partners get a line
  saying what you're doing ("Arthur is fishing"). A partner holding a fishing
  rod shows it, but readying a cast doesn't count as aiming and a cast isn't a
  shot. Arm wrestling and horseshoes aren't in story mode.
- The co-op menu's server list has a search: press F, type part of a name and
  Enter, and only matching games show (empty shows them all again).

## 0.7.2 (24 Oct 2026) - protocol 13
- The update check works: it couldn't reach GitHub ("Could not create SSL/TLS
  secure channel" in RDR2Coop.log), because the game's .NET only offers old
  TLS versions (seen under Proton, and possible on Windows); the mod now
  turns on TLS 1.2. 0.7.0 and 0.7.1 can't fetch this update themselves:
  install it the usual way once.
- The update puts the new mod where the old one is (it looked for a scripts
  folder inside the scripts folder: "Could not find a part of the path").

## 0.7.1 (24 Oct 2026) - protocol 13
- Your partners now see the weapon in your hand: draw a revolver, rifle, bow
  or lasso and it shows on your character in their game. Your shooting works
  exactly as before. Players on 0.7.0 or older don't send it, so they still
  look empty-handed.

## 0.7.0 (24 Oct 2026) - protocol 13
- Plays with 0.6.3 to 0.6.6 (same protocol); the time, weather, horse and
  map-marker parts need both players on 0.7.0.
- The mod tells you when a newer version is out, and F10 twice > "Update to x"
  installs it: it downloads that release's mod file, checks it is signed with
  the mod's release key (anything else is refused), and puts it in place;
  Insert or a restart loads it, your settings stay. UpdateCheck=No in
  RDR2Coop.ini turns it off. This version itself is installed the usual way.
- The map shows every partner wherever they are: a marker with their name
  follows them across the map (it was only there within 400 m, where their
  character is in your game).
- Time of day follows the host's game, and so does the weather while you're in
  the host's area (off on your own you keep your region's weather).
- Partners see your own horse as it is: breed, coat, saddle and tack.
- TraceJoins also logs around story cutscenes starting and ending.
- Tested 24 Oct with a fake partner through the prologue and Chapter 2: mission
  party with a member through a cutscene, host switching both ways mid-mission,
  horse look, clock and weather. The mission-marker scan stays off: it crashed
  again when a mission started (markers from the story data are next).

## 0.6.6 (24 Oct 2026) - protocol 13
- Fixed "System.OverflowException: Arithmetic operation resulted in an overflow
  at RDR2.Game.get_IsCutsceneActive()" every tick on Windows (it could work
  once, then fail on the next launch). That ScriptHookRDR2DotNet 2.2.0 check is
  broken (it reads the address of the game's cutscene slot as if it were the
  cutscene); the mod now only uses its own reading of it, which was already
  there. The build refuses the broken check from now on.

## 0.6.5 (24 Oct 2026) - protocol 13
- Works with ScriptHookRDR2DotNet builds made after its 2.2.0 release (they
  still call themselves 2.2.0, but dropped Global.GetInt): the mod was aborted
  on its first tick with "Method not found: 'Int32 RDR2.Global.GetInt()'".
  Every release is now checked against that later version too
  (tools/check-shdn-newer.sh).

## 0.6.4 (24 Oct 2026) - protocol 13
- An error inside the mod no longer gets it stopped by ScriptHookRDR2DotNet
  (which left F10 doing nothing): it is written to scripts/RDR2Coop.log, shown
  on screen, and the mod carries on. If the mod can't start at all, F10 says
  why. The log's first line names the ScriptHookRDR2DotNet version and Windows
  version, so a report says what the player runs.
- README: "If F10 does nothing" (laptop Fn key, the right ScriptHookRDR2DotNet,
  "Aborted script" after Insert or quitting is normal, which logs to send).

## 0.6.3 (23 Oct 2026) - protocol 13
- F10 twice is now the co-op menu: start or end a mission party (host), "Host
  your own game here" after joining someone else's room, and the server
  browser. The mission party is no longer on F8, which is ScriptHookRDR2DotNet's
  console key (MissionParty= in the ini sets a shortcut if you want one).
- Your own game no longer shows in your online list (joining it switched your
  own server off).
- Joining someone else's room keeps your own room's password (HostPassword=):
  "Host your own game here" then only needs Enter (or type a new password).
- The co-op menu, the enRage nemesis panel and name tags no longer flicker
  (the text is kept in memory until the game has drawn it).
- Game names from the online list can't use the game's text formatting codes.
- The browser always searches your network on the standard port (27460).
- relay.py --public works (Cloudflare refused Python's default user agent).

## 0.6.2 (23 Oct 2026) - protocol 13
- The server browser's password box says what it's for: "Room password for
  '<game>'", with Enter to join and Esc to go back (the game's keyboard can't
  show a title of its own).

## 0.6.1 (23 Oct 2026) - protocol 13
- The online room list is live: the server browser (F10 twice) now also shows
  games whose host set Public=Yes, and the installers ask hosts whether to list
  theirs. ListServer=off keeps the browser to your home network.
- relay.py --public lists a standalone server there too.
- The Windows and Linux installer downloads on GitHub include the enRage co-op
  patch (offered only to a host who has enRage).

## 0.6.0 (23 Oct 2026) - protocol 13
- Server browser: F10 twice in game lists co-op games on your home network (and,
  once the online room list is live, games whose host chose Public=Yes). Pick one, Enter, type its password (the
  game's own keyboard) and you're in; the choice is saved for next time.
  Joining from the browser leaves your current game and stops your own server.
- Hosts: RoomName= names your game in the browser. Public=Yes will list it
  online once the online room list is live (ListServer=).
- relay.py: --name for the browser, --public --list-server URL to list it online.
- Still plays with 0.4.x/0.5.0 and their servers (the browser just won't find
  servers older than 0.6.0 on your network).
- Fixed: the host's game could stop all script mods (a ScriptHook "exception
  occurred" box) when a guest dropped out and joined again. The cause was the
  mission-marker scan, which checked map-marker handles the game never gave out;
  it's now off (ObjectiveScan=Yes under [Testing] turns it back on), so guests
  don't see the host's mission markers for now.
- Log lines from the built-in server no longer get lost now and then.
- TraceJoins=Yes under [Testing] logs each step of the mod for 20 s after anyone
  joins or leaves (for finding crashes like that one).

## 0.5.0 (23 Oct 2026) - protocol 13
- No separate server needed: RunServer=Yes in the host's RDR2Coop.ini runs the
  co-op server inside their game. It asks the router to open the port (UPnP,
  UPnP=No to skip) and shows the address to give friends (F10 too), or says
  what to do when the router doesn't answer or the internet address is shared
  (CGNAT). If the host's game closes, the session ends until it's back.
- The installers ask whether to run the server in your game; the Windows one
  also lets RDR2 through Windows Firewall on the co-op port.
- Upgrading an older RDR2Coop.ini puts new settings in its [Coop] section.
- The separate server (relay.py) still works the same, for always-on servers;
  0.5.0 plays with 0.4.x and its server.

## 0.4.2 (23 Oct 2026) - protocol 13
- The server is its own small download ("Server"), separate from the Linux
  installer, with steps for Windows, macOS and Linux.
- The readme covers installing by hand on Linux too (protontricks for .NET 4.8),
  so the installer download is optional everywhere.
- No changes to how the mod plays; 0.4.x versions play together.

## 0.4.1 (23 Oct 2026) - protocol 13
- Downloads split: the main file is now just the mod (RDR2Coop.dll, settings,
  readme). The Linux installer and the server kit are a separate optional
  download, and ScriptHookRDR2DotNet is no longer bundled (get it from its
  official release; the Linux installer still fetches it for you).
- No changes to how the mod plays; 0.4.0 and 0.4.1 play together.

## 0.4.0 (23 Oct 2026) - protocol 13
- NPCs and horses look exactly as in the area owner's game: full clothes,
  hats, faces, and a horse's saddle and tack (sent once per NPC, again only
  when it changes).
- Hits carry the shooter's weapon, so the host's enRage counts a partner's
  non-fatal shots, punches and knife wounds as grudges, not only kills.
- Name tags over the host's enRage nemeses (with rank) and people met by
  name, within 30 m, on partners' screens.
- Server: update relay.py (protocol 13).

## 0.3.0 (23 Oct 2026) - protocol 12
- enRage co-op patch support: when the host's enRage sends a nemesis after you
  while you're far from the host, he and his crew ride up behind you in your
  own game, and how it ends (killed, slipped away, got the better of you)
  goes back to the host's enRage. Experimental.

## 0.2.0 (23 Oct 2026) - protocol 12
- enRage co-op patch support: the host's enRage news (deaths, world events)
  reaches every partner, and a grudge notice reaches the partner who caused it.
- Guests: F11 lists the nemeses in the host's enRage world who hold a grudge
  against you (needs the enRage co-op patch 0.2.0 on the host).
- Shares each partner's name with the enRage co-op patch (per-player grudges).
- Server: routes the new Notice message. Update relay.py (protocol 12).
- The Windows installer exe is no longer in the download (Nexus quarantines
  executables): Windows players install by hand (README-PLAYERS.txt).

## 0.1.0 (23 Oct 2026) - protocol 11
First release.
- Story-mode co-op for up to 4 players; the host's world, missions and save are shared.
- Shared NPCs, animals, wagons, coaches and trains; partners' shots count in the host's world.
- Mission party (F8) with cutscene follow, mission map markers, shared mission money.
- Downed instead of killed in a partner's area; revive (F7).
- Outfits and looks shared.
- Installers for Windows (RDR2CoopSetup.exe) and Linux (setup.py); self-hosted server.
