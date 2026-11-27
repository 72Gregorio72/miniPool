# Writes world 3's levels (31-45) from the specs below: grid rows (far side first), objects in TILE coordinates
# (x from the left, z from the bottom row; fractions allowed), extra lines (angles, tiri, stecca).
# Usage: python Tools/make_world3.py [level ...]   (no args = all). Layout notes: production/levels/mondo-3/layout.md
import sys

L = {}

# islands: felt cells (a set of (x, z)), special chars {(x, z): c} on them or on the rail ring (pocket 'O'); rails hug the felt
# (8 around), void elsewhere. Returns the grid text; coordinates as in level(): x from the left, z from the bottom.
def isles(felt, chars={}):
    felt = set(felt) | {k for k, c in chars.items() if c != "O"}
    w = max(x for x, _ in felt | set(chars)) + 2
    h = max(z for _, z in felt | set(chars)) + 2
    g = [[" "] * w for _ in range(h)]
    for x in range(w):
        for z in range(h):
            if any((x + i, z + j) in felt for i in (-1, 0, 1) for j in (-1, 0, 1)):
                g[h - 1 - z][x] = "#"
    for x, z in felt:
        g[h - 1 - z][x] = "."
    for (x, z), c in chars.items():
        g[h - 1 - z][x] = c
    return chr(10).join("".join(r) for r in g)

def rect(x0, z0, x1, z1):
    return {(x, z) for x in range(x0, x1 + 1) for z in range(z0, z1 + 1)}

def fill(cells, c):
    return {k: c for k in cells}

def level(n, grid, objs, extra=()):
    rows = grid.strip("\n").split("\n")
    w = max(len(r) for r in rows)
    lines = [r.ljust(w) for r in rows] + ["---"]
    lines += [f"{c} {round(x * 3)} {round(z * 3)}" for c, x, z in objs]
    lines += list(extra)
    L[n] = "\n".join(lines) + "\n"

# 31 Gorgo: a slow ball makes a U-turn in the vortex and comes back one lane lower, into the pocket
level(31, """
##########
#........#
#....~~~.#
O....~~~.#
##########
""", [("0", 1, 2), ("1", 2.5, 2)], ["tiri 1", "stecca 90"])

# 32 Curva: one vortex tile = a 90-degree bend: along the top, down the column, into the pocket at its foot
level(32, """
#########
#......~#
#.......#
######..#
     #..#
     #..#
     #..#
     ##O#
""", [("0", 1, 6), ("2", 3, 6)], ["tiri 1", "stecca 90"])

# 33 Salto: the cannon catches the 3 and fires it over the gap; it lands 4 tiles on and rolls into the pocket
level(33, """
######   ######
#....#   #....#
#....(   .....O
#....#   #....#
######   ######
""", [("0", 1, 2), ("3", 3, 2)], ["> 5 2 90", "tiri 1", "stecca 90"])

# 34 Interruttore (2): the gates shut the 4 off; knock the grey into the nook, onto the button (sand on it stops the ball there), then pot
level(34, """
###############
###.....G.....#
###.....G.....#
#K......G.....O
###.....G.....#
###.....G.....#
###############
""", [("0", 6, 3), ("*", 4, 3), ("4", 11, 3)], ["sopra 1 3 M", "tiri 2", "stecca 270"])

# a road of 1-wide lanes (cells set) drawn by commands from a start heading east:
# ("F", n) forward n tiles, "R" right turn = one vortex, "L" left turn = a little loop of three vortices (the ball circles
# back across its own lane). Returns (felt cells, vortex cells, end cell).
DIRS = [(1, 0), (0, -1), (-1, 0), (0, 1)]  # E S W N: clockwise
def road(start, cmds):
    x, z = start
    d = 0
    felt, vort = {(x, z)}, set()
    for c in cmds:
        if c == "R":
            vort.add((x, z)); d = (d + 1) % 4
        elif c == "L":  # the loop: here, then two more turning tiles, coming out heading left of the old way
            vort.add((x, z))
            for _ in range(2):
                d = (d + 1) % 4
                x, z = x + DIRS[d][0], z + DIRS[d][1]
                vort.add((x, z)); felt.add((x, z))
            d = (d + 1) % 4
        else:
            for _ in range(c[1]):
                x, z = x + DIRS[d][0], z + DIRS[d][1]
                felt.add((x, z))
    return felt, vort, (x, z)

# a grid from road cells: felt / vortex on the road, rails hugging it, void elsewhere
def road_grid(felt, vort, pocket, w, h):
    g = [[" "] * w for _ in range(h)]
    for x in range(w):
        for z in range(h):
            if any((x + i, z + j) in felt for i in (-1, 0, 1) for j in (-1, 0, 1)):
                g[h - 1 - z][x] = "#"
    for x, z in felt:
        g[h - 1 - z][x] = "~" if (x, z) in vort else "."
    g[h - 1 - pocket[1]][pocket[0]] = "O"
    return "\n".join("".join(r) for r in g)

# 35 Ritorno (2): the blocks keep the cue in the top lane; only the vortices bring it back along the lower ones, onto the 5.
# The manhole in front of the pocket swallows it: a second lap knocks it out of there and in
level(35, """
############
#.........~#
#PPPPPPPPP.#
O..W......~#
#..........#
############
""", [("0", 1, 4), ("5", 6, 2)], ["tiri 2", "stecca 90"])

# 36 Zavorra (2): the cue can cross only by cannon, and landing alone it would hit nothing (a foul): send the grey over first
level(36, isles(rect(1, 1, 4, 3) | rect(9, 1, 15, 5), {(5, 2): "(", **fill(rect(11, 1, 13, 3), "M"), (16, 5): "O"}),
      [("0", 1, 2), ("*", 3, 2), ("6", 14, 4)], ["> 5 2 90", "tiri 2", "stecca 90"])

# 37 Arcipelago (3): island to island by cannon; each landing knocks a grey (so it's no foul), then the 7 on the last island
level(37, isles(rect(1, 1, 4, 3) | rect(8, 1, 12, 3) | rect(10, 7, 14, 10),
                {(5, 2): "(", (12, 4): "(", (9, 9): "O"}),
      [("0", 1, 2), ("*", 10.5, 2), ("*", 12, 9.5), ("7", 11, 8)], ["> 5 2 90", "> 12 4 0", "tiri 3", "stecca 90"])

# 38 Miccia (2): the gates shut the 8 off and the button is on an islet: fire the grey there by cannon (sand holds it on), then pot
level(38, isles(rect(1, 1, 12, 4) | rect(3, 8, 5, 10), {**fill(rect(9, 1, 9, 4), "G"), (4, 5): "(", (4, 3): "W", (4, 9): "K", (13, 3): "O"}),
      [("0", 4, 1), ("*", 4, 3), ("8", 7, 3)], ["> 4 5 0", "sopra 4 9 M", "tiri 2", "stecca 0"])

# 39 Ascensore (2): the pocket is up on the terrace; the cannon lifts the 9 there, into the manhole (the cue stays down,
# caught in its own), then the cue follows and, landing, knocks the 9 in
level(39, """
#########
#.......#
#...(...#
#...W...#
#.......#
#########
""", [("0", 4, 1), ("9", 4, 2)], ["> 4 3 0", "tiri 2", "stecca 0", "piano 1 0 5",
      "####O####", "#.......#", "#...W...#", "#.......#", "#.......#", "#########", "---"])

# 40 Tombini (3): a one-lane loop; every manhole swallows the 10 and holds it, so it goes round one station a shot
level(40, isles(rect(1, 5, 8, 5) | rect(9, 2, 9, 4) | rect(1, 1, 8, 1),
                {(9, 5): "~", (9, 1): "~", (6, 5): "W", (9, 3): "W", (0, 1): "O"}),
      [("0", 1, 5), ("A", 2.5, 5)], ["tiri 3", "stecca 90"])

# 41 Posta aerea (2+): gates keep the 11 from the pocket; the button sits in a sealed room: post the grey through the blue
# portal, it comes out of the orange one in the room and stops on the button (sand), the gates open
level(41, isles(rect(1, 1, 10, 5) | rect(1, 8, 3, 9), {**fill(rect(8, 1, 8, 5), "G"), (2, 2): "W", (2, 4): "T", (1, 9): "Y", (3, 9): "K", (11, 2): "O"}),
      [("0", 2, 1), ("*", 2, 2), ("B", 6, 2)], ["> 2 4 0", "> 1 9 90", "sopra 3 9 M", "tiri 2", "stecca 0"])

# 42 Stazioni (3): fire the 12 over to the lane (the manhole catches it), follow it by cannon (landing, the cue knocks it on:
# no foul), then push it round the bend into the pocket
level(42, isles(rect(1, 4, 4, 6) | rect(8, 5, 12, 5) | rect(13, 2, 13, 4) | rect(7, 1, 12, 1),
                {(3, 5): "W", (5, 5): "(", (10, 5): "W", (13, 5): "~", (13, 3): "W", (13, 1): "~", (6, 1): "O"}),
      [("0", 1, 5), ("C", 3, 5)], ["> 5 5 90", "tiri 3", "stecca 90"])

# 43 Chiusa (4): the 13 is penned by gates; fire the grey onto the islet's button, then push the 13 out along the lane,
# manhole by manhole, round to the pocket
level(43, isles(rect(1, 4, 9, 6) | rect(2, 10, 4, 12) | rect(10, 5, 13, 5) | rect(14, 2, 14, 4) | rect(8, 1, 13, 1),
                {**fill(rect(6, 4, 6, 6), "G"), (3, 5): "W", (3, 7): "(", (3, 11): "K", (8, 5): "W", (12, 5): "W", (14, 5): "~", (14, 3): "W", (14, 1): "~", (7, 1): "O"}),
      [("0", 3, 4), ("*", 3, 5), ("D", 8, 5)], ["> 3 7 0", "sopra 3 11 M", "tiri 4", "stecca 0"])

# an island of road (road cells, rails hugging it) laid onto a grid given as rows (far side first)
def lay(rows, felt, vort, chars={}):
    h, w = len(rows), max([len(r) for r in rows] + [x + 2 for x, _ in felt])
    g = [list(r.ljust(w)) for r in rows]
    for x in range(w):
        for z in range(h):
            if g[h - 1 - z][x] == " " and any((x + i, z + j) in felt for i in (-1, 0, 1) for j in (-1, 0, 1)):
                g[h - 1 - z][x] = "#"
    for x, z in felt:
        g[h - 1 - z][x] = "~" if (x, z) in vort else "."
    for (x, z), c in chars.items():
        g[h - 1 - z][x] = c
    return "\n".join("".join(r).rstrip() for r in g)

# 44 High Roller (5): the cannon drops the cue on the 14's lane, the 14 goes through the blue portal and out of the orange
# one on the lane above, into a manhole; then follow it through the portal and push it on, manhole by manhole
level(44, isles(rect(1, 1, 4, 3) | rect(8, 2, 11, 2) | rect(1, 6, 14, 6),
                {(5, 2): "(", (10, 2): "W", (12, 2): "T", (1, 6): "Y", (4, 6): "W", (7, 6): "W", (10, 6): "W", (13, 6): "W", (15, 6): "O"}),
      [("0", 1, 2), ("E", 10, 2)], ["> 5 2 90", "> 12 2 90", "> 1 6 90", "tiri 5", "stecca 90"])

# 45 Jackpot (6): post the grey through the portal onto the button (the gates open), cannon over to the 15, then the 15
# all the way round, one manhole a shot
level(45, isles(rect(1, 4, 5, 7) | rect(1, 10, 3, 11) | rect(9, 5, 17, 5) | rect(18, 2, 18, 4) | rect(12, 1, 17, 1),
                {(2, 5): "W", (2, 7): "T", (1, 11): "Y", (3, 11): "K", (6, 5): "(", (12, 5): "G", (13, 5): "W",
                 (16, 5): "W", (18, 5): "~", (18, 3): "W", (18, 1): "~", (15, 1): "W", (13, 1): "W", (11, 1): "O"}),
      [("0", 2, 4), ("*", 2, 5), ("F", 13, 5)],
      ["> 2 7 0", "> 1 11 90", "sopra 3 11 M", "> 6 5 90", "tiri 6", "stecca 0"])

# reference solutions (angle speed wait per shot), all robust to +-10% speed: paste into Temp/trace to replay
# 34 | 270 5 0 | 90 9 0                 40 | 90 9 0 | 90 9 0 | 90 9 0
# 35 | 90 9 0 | 264 9 0                 41 | 0 9 0 | 90 9 0
# 36 | 38 9 0 | 20 9 0                  42 | 90 9 0 | 90 9 0 | 90 9 0
# 37 | 90 9 0 | 65 9 0 | 326 9 0        43 | 0 9 0 | 90 9 0 | 90 9 0 | 90 9 0
# 38 | 0 9 0 | 90 9 0                   44 | 90 9 0 | 90 9 0 | 90 9 0 | 90 9 0 | 90 9 0
# 39 | 0 9 0 | 0 9 0                    45 | 0 9 0 | 90 9 0 | 90 9 0 | 90 9 0 | 180 9 0 | 270 9 0

for n in (sys.argv[1:] or L):
    open(f"Assets/Resources/Levels/level{int(n):02}.txt", "w", newline="\n").write(L[int(n)])
    print("level", n)
