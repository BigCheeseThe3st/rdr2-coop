#!/usr/bin/env python3
# Writes src/Net/DialogueRootsData.cs, the conversation roots each story mission can start (src/Net/Dialogue.cs), and
# the subtitle blocks their lines are in (a guest loads them before playing the host's conversation).
# A mission's dialogue is the game's scripted conversations, each named by a root ("DST1_RIDE"): the mission script
# passes the root to CREATE_NEW_SCRIPTED_CONVERSATION / START_SCRIPT_CONVERSATION and the game plays its lines. No
# native lists the conversations playing, so the host asks about each root its mission can use, and this is that list.
#   - the mission's string literals, from the decompiled 1491.50 scripts (creativewild/rdr2-scripts-decompiled, the
#     same build MissionMapData.cs was made from);
#   - the game's subtitle keys (OpenIV-Team/RAGE-StringsDatabase, RDR2/TextKeys/*aud*.txt): a conversation's lines are
#     "<root>_<n>" there, so a literal is a root when lines of it exist;
#   - plus every root of the mission's own dialogue block(s) (the blocks most of its literals belong to), for roots
#     the script builds at run time, and every literal with that block's code (conversations without subtitles).
# Usage: python -I tools/make-dialogue-roots.py <cache dir>   (downloads about 175 MB into the cache dir once)
import os
import re
import sys
import json
import urllib.request

SCRIPTS_SHA = "953155c10ab0809fdcfb287f98650cd7e7eed1c4"
KEYS_SHA = "cebe8efa08bbbb82cc2cdb3a0c6ad5ad150238d9"
SCRIPT_URL = f"https://raw.githubusercontent.com/creativewild/rdr2-scripts-decompiled/{SCRIPTS_SHA}/1491.50/script_rel/{{}}.ysc.c"
KEYS_TREE = f"https://api.github.com/repos/OpenIV-Team/RAGE-StringsDatabase/git/trees/{KEYS_SHA}?recursive=1"
KEYS_URL = f"https://raw.githubusercontent.com/OpenIV-Team/RAGE-StringsDatabase/{KEYS_SHA}/{{}}"

# The story missions MissionProbe.cs knows (src/Mod/MissionProbe.cs, Names).
MISSIONS = """winter1 winter2 winter4 mudtown1 mudtown2 mudtown3 mudtown3b mudtown4 mudtown5 mary1 mary3 saloon1 utopia1
utopia2 sean1 bounty1 reverend1 hunting1 feud1 grays1 grays2 grays3 braithwaites1 braithwaites2 braithwaites3 trelawny1 mob1
mob2 mob3 mob4 mob5 odriscolls1 odriscolls3 odriscolls4 odriscolls5 industry1 industry3 saint_denis1 susan1 guama1 guama2
guama3 fussar1 fussar2 smuggler2 gang1 gang2 gang3 cornwall1 train_robbery1 train_robbery2 train_robbery3 train_robbery4
native1 native2 native3 native_son1 native_son2 native_son3 finale1 finale2 finale3 marston1 marston2 marston4 marston5_1
marston5_2 marston5_3 laramie1 marston6 marston7 marston8 beechers2_2 abigail2_1 sadie2 sadie3 sadie4 sadie5 dreamanim""".split()

LITERAL = re.compile(r'"([A-Za-z0-9_]{3,23})"')
ROOT_OK = re.compile(r'^[A-Z0-9_]{3,23}$')


def fetch(url, path):
    if not os.path.exists(path):
        req = urllib.request.Request(url, headers={"User-Agent": "make-dialogue-roots"})
        data = urllib.request.urlopen(req).read()
        with open(path, "wb") as f:
            f.write(data)
    with open(path, "rb") as f:
        return f.read().decode("utf-8", "replace")


def main(cache):
    os.makedirs(os.path.join(cache, "keys"), exist_ok=True)
    os.makedirs(os.path.join(cache, "scripts"), exist_ok=True)
    tree = json.loads(fetch(KEYS_TREE, os.path.join(cache, "keys", "tree.json")))
    aud = [t["path"] for t in tree["tree"] if re.match(r"^RDR2/TextKeys/[^/]*aud[^/]*\.txt$", t["path"])]
    assert len(aud) > 250, f"only {len(aud)} dialogue blocks: has the strings database changed?"
    roots = {}   # root -> its blocks
    blocks = {}  # block -> its roots
    for p in aud:
        block = os.path.basename(p)[:-4]
        for key in fetch(KEYS_URL.format(p), os.path.join(cache, "keys", block + ".txt")).split():
            head, _, n = key.upper().rpartition("_")
            if head and n.isdigit() and ROOT_OK.match(head):
                roots.setdefault(head, set()).add(block)
                blocks.setdefault(block, set()).add(head)
    lines = []
    subs = []    # mission|the subtitle blocks its conversations' lines are in
    total = 0
    for m in MISSIONS:
        src = fetch(SCRIPT_URL.format(m), os.path.join(cache, "scripts", m + ".c"))
        lits = {s.upper() for s in LITERAL.findall(src)}
        found = {s for s in lits if s in roots}
        hits = {}
        for r in found:
            for b in roots[r]:
                hits[b] = hits.get(b, 0) + 1
        own = [b for b, n in hits.items() if n >= 3 and n * 5 >= len(blocks[b])]
        chosen = set(found)
        for b in own:
            chosen |= blocks[b]
        # Some conversations have no subtitles (odriscolls1's O'Driscoll chatter, DST1_BRAWLER, DST1_ORD1): every literal
        # with the code of the mission's own block. Asking about one that is no conversation just answers no.
        codes = {r[:r.find("_") + 1] for b in own for r in blocks[b] if "_" in r}
        chosen |= {s for s in lits if ROOT_OK.match(s) and s[:s.find("_") + 1] in codes}
        if not chosen:
            continue
        groups = {}
        for r in sorted(chosen):
            cut = r.find("_") + 1
            groups.setdefault(r[:cut], []).append(r[cut:])
        lines.append(m + "|" + ";".join(p + ":" + ",".join(s) for p, s in sorted(groups.items())))
        # The blocks holding its conversations' subtitles, by the same rule as own (counted over the chosen roots): a
        # root's code doesn't always name its block (odriscolls5's ODR5_ lines are in DST5AUD, mudtown3b's MUD3B_ in MUD6AUD).
        counts = {}
        for r in chosen:
            for b in roots.get(r, ()):
                counts[b] = counts.get(b, 0) + 1
        sub = sorted(b.upper()[:-3] for b, n in counts.items() if n >= 3 and n * 5 >= len(blocks[b]) and b.lower().endswith("aud"))
        if sub:
            subs.append(m + "|" + ",".join(sub))
        total += len(chosen)
        print(f"{m}: {len(chosen)} roots ({len(found)} literals; blocks {', '.join(sorted(own)) or 'none'})")
    assert total > 2000, f"only {total} roots: has something changed?"
    with open("src/Net/DialogueRootsData.cs", "w", newline="\n") as f:
        f.write(f"""// GENERATED by tools/make-dialogue-roots.py: don't edit by hand. The scripted conversations (roots) each story mission
// can start, from the decompiled 1491.50 scripts (creativewild/rdr2-scripts-decompiled {SCRIPTS_SHA[:12]}) and the game's
// subtitle keys (OpenIV-Team/RAGE-StringsDatabase {KEYS_SHA[:12]}). Format in Dialogue.cs (DialogueRoots).
namespace RDR2Coop.Net
{{
    static class DialogueRootsData
    {{
        public static readonly string[] Lines =
        {{
""")
        for line in lines:
            f.write(f'            "{line}",\n')
        f.write("        };\n\n")
        f.write("        // Each mission's subtitle blocks (<code>AUD): Dialogue.cs, DialogueRoots.Blocks.\n        public static readonly string[] Blocks =\n        {\n")
        for line in subs:
            f.write(f'            "{line}",\n')
        f.write("        };\n    }\n}\n")
    print(f"src/Net/DialogueRootsData.cs: {len(lines)} missions, {total} roots")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("usage: make-dialogue-roots.py <cache dir>")
    main(sys.argv[1])
