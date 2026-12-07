#!/usr/bin/env python3
"""Generates the catalog maps for people who make maps (Server/maps):

  map_maker_floors.json   every floor piece of the game (center, cliff_*, runway), grouped by the map editor's area, ground tag and kind.
  map_maker_decor.json    every other ground asset (props, walls, statues, forests...), with the same editor groups.
  map_maker_enemies.json  every enemy unit of units_config.txt, grouped by the dungeons and biomes in unit-origins.json. A unit
                          assigned to several places appears in each group; units without an origin appear under Unassigned.
                          Each one waits asleep and only wakes up when it takes damage (script spawn, "asleep": true,
                          "wakeRadius": 0, no group, so only the one that was hit wakes up).
  map_maker_effects.json  every looping visual effect of the client (configBinary "statefulEffects") on a still drone, so the
                          shield bubbles, damage zones, detection rings and the other looks can be compared side by side.
                          The name written on the floor is the exact effect name (Shield look / visualEffect).
  map_maker_terrain.json  every territory of the game (configBinary "territoryTiles": what the map editor calls a terrain): one room
                          each, whose tiles have that territory (floor.territoryAreas), the floor pieces of its ground with the game's
                          own frequencies and a ring of walls in its own wall art, with a door on each side. The text in the middle
                          is the terrain card of the map editor: number and name, the zone, where the game uses it, floor and walls.

Every item has a floor text in front of it (signs: the client shows the key itself when the lore table has no such key) with
the name of the floor piece / decoration / unit / effect. Each map is on a floor of its own with walls all around it. The ground
catalogs use four lanes, one group after another in each lane, and the plane starts between the lanes; the enemies map has a clear
starting gap between its origin groups; the effects map starts under the shield row. /room N jumps to a group or row.

Reads the game's own data from Server/data (ground_assets.txt, units_config.txt) and the configBinary (Server/data, or the
installed game): those files are gitignored, so the maps are made on the PC that has them.
Run from the repository root:  python tools/make_map_maker_helper.py [floors] [decor] [enemies] [effects] [terrain]
(no name: every map).
"""
import gzip
import json
import lzma
import math
import os
import re
import struct
import sys
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "Server", "data")
MAPS = os.path.join(ROOT, "Server", "maps")
GAME = os.environ.get("STEAMBIRDS_GAME", r"C:\Program Files (x86)\Steam\steamapps\content\app_386010\depot_386011")

FLOOR_KINDS = ("center", "cliff_inside", "cliff_outside", "cliff_side")
KIND = re.compile(r"([^_]*?)_([^_]*?|[^_]*?_[^_]*?)(?:_([0-9]+)|)$")   # same as Server/World/WorldData.cs
GROUND_AREAS = ("Open world", "Bosses", "Dungeons", "Rebel City", "Other")
GROUND_KINDS = ("Floor", "Walls", "Cliffs", "Decoration", "Props", "Other pieces")
OPEN_WORLD_TAGS = {
    "lowlands", "lowlands2", "lowlands3", "lowlandsfence", "lowlands2fence", "midlands", "midlands2", "midlands3",
    "highlands", "highlands2", "highlands3", "highmountains", "mountains", "beach", "beachy", "ruins", "water",
    "canyonfloor", "overworld"
}
GROUND_COLUMNS = 8
GROUND_LANES = 4
GROUND_LANE_GAP = 60.0
GROUND_SECTION_GAP = 18.0
TERRITORY = 67           # territory of the maps (as Iron Lair)
TERRAIN = "DungeonSneezy"
DRAWING_PIECES = [58814, 28963, 64648]   # the floor of Iron Lair (territory 67): the plain floor under the catalog items
LIMIT = 600.0            # the client keeps 54 tiles (648 u) on each side of the origin; the abyss around needs a few tiles too
MARGIN = 36.0            # free floor between the items and the walls
NEVER = 99999.0          # a checkpoint that is only reached with /room N (flying never makes it the current one)

# map_maker_terrain: one room per territory, in rows from the start up, by number. Sizes in tiles (12 u).
TERRAIN_ROOM = 5         # a room is 5 x 5 tiles; its outer ring of wall sub-cells is the territory's walls
TERRAIN_DOOR = (8, 11)   # the open wall sub-cells of each side (the middle tile: 12 u)
TERRAIN_GAP = 1          # corridor between two rooms (the map's own territory)
TERRAIN_COLUMNS = 9
TERRAIN_MARGIN = 2       # corridor between the rooms and the edge walls (top, left, right)
TERRAIN_PLAZA = 3        # under the first row: the start and the title
TERRAIN_LINE = 4.5       # between two lines of a room's text, straight up on the screen (the tutorial's own signs are 4.8 apart)
TERRAIN_SIGN_RADIUS = 34 # the text shows from the corridor next to the room
NO_TAG = "_none_"

# The editor's own table of the dungeons (Launcher/Editor/Territories.cs): terrain, territory, name. The terrain picker adds these
# to "where the game uses it" when no terrain of the game lists the territory.
EDITOR_DUNGEONS = (
    ("DungeonBomb", 41, "Bomb Factory"),
    ("DungeonObstacle", 44, "Laser Playground"),
    ("DungeonArena1", 64, "The Arena"),
    ("DungeonGrind", 43, "Home for Special Children"),
    ("DungeonEye", 42, "Crypt of Cathulhu"),
    ("DungeonFire", 36, "Reeducation Camp"),
    ("DungeonIce", 31, "Frozen Owl Monastery"),
    ("DungeonSnake", 34, "Venom Compound"),
    ("DungeonThief", 59, "The Vaults"),
    ("DungeonSpace", 58, "Super Secret Base"),
    ("DungeonTemple", 61, "Temple of Bast"),
    ("DungeonSneezy", 67, "Iron Lair"),
    ("DungeonArena2", 65, "The Elder Arena"),
    ("DungeonRescue", 45, "The Dig"),
    ("DungeonFinalBoss", 35, "The Great Leader's Command Center"),
    ("Dungeon3Brothers", 73, "The Three Brothers"),
    ("DungeonFinalBoss2", 73, "The Great Leader's Inner Sanctum"),
    ("DungeonOrbitroid", 76, "The Urchin's Sea"),
)
EDITOR_OTHERS = (
    ("Nexus", 37, "Rebel City"),
    ("TutorialWalker", 63, "Training Grounds"),
    ("DungeonTutorialWalker", 63, "Training Grounds"),
)


def read_assets():
    assets = {}
    for line in open(os.path.join(DATA, "ground_assets.txt"), encoding="utf8"):
        m = re.match(r"ID=(-?\d+) name=(\S+)", line)
        if m and 0 <= int(m[1]) <= 65535:
            assets.setdefault(int(m[1]), m[2])
    floors, decor = [], []
    for asset_id, name in assets.items():
        m = KIND.match(name)
        kind = m.group(2) if m else ""
        if kind in FLOOR_KINDS or "_Runway_" in name:
            floors.append((name, asset_id))
        else:
            decor.append((name, asset_id))
    floors.sort(key=lambda x: x[0].lower())
    decor.sort(key=lambda x: x[0].lower())
    return floors, decor


def ground_area(name):
    tag = name.split("_", 1)[0].lower()
    if tag in ("rebelcity", "nexus"):
        return "Rebel City"
    if tag.endswith("boss"):
        return "Bosses"
    if tag.startswith("dungeon") or tag == "tut03":
        return "Dungeons"
    if tag in OPEN_WORLD_TAGS:
        return "Open world"
    return "Other"


def ground_kind(name):
    key = name.lower()
    if "prop" in key or key.startswith("rebelcity") or key.startswith("nexus_lamps"):
        return "Props"
    if "_center" in key:
        return "Floor"
    if "cliff" in key:
        return "Cliffs"
    if "wall" in key:
        return "Walls"
    if "decor" in key:
        return "Decoration"
    return "Other pieces"


def natural_key(name):
    return tuple((0, int(part)) if part.isdigit() else (1, part.casefold())
                 for part in re.split(r"(\d+)", name))


def ground_asset_groups(assets):
    grouped = {}
    for name, asset_id in assets:
        key = (ground_area(name), name.split("_", 1)[0].lower(), ground_kind(name))
        grouped.setdefault(key, []).append((name, asset_id))
    area_order = {name: index for index, name in enumerate(GROUND_AREAS)}
    kind_order = {name: index for index, name in enumerate(GROUND_KINDS)}
    return [
        (key, sorted(members, key=lambda item: natural_key(item[0])))
        for key, members in sorted(grouped.items(), key=lambda item: (
            area_order[item[0][0]], item[0][1].casefold(), kind_order[item[0][2]]))
    ]


def read_enemies():
    rows = [l.rstrip("\n").split("\t") for l in open(os.path.join(DATA, "units_config.txt"), encoding="utf8") if l.startswith("unit\t")]
    normal, bosses, seen = [], [], set()
    for r in rows:
        name, art = r[1], r[19]
        if not art.lower().startswith("enemy") or "Death" in art or art.lower().startswith("enemyquest") or "EnemyConveyor" in art:
            continue                      # invisible controllers, walls, gates, chests, death wrecks, quest dummies
        if r[13] == "1" or r[14] == "1":  # wall / player
            continue
        if "spawner" in name.lower() or "master" in name.lower():
            continue                      # controllers of the original server
        if name in seen:
            continue
        seen.add(name)
        (bosses if r[15] == "1" else normal).append(name)
    normal.sort(key=str.lower)
    bosses.sort(key=str.lower)
    return normal, bosses


def read_unit_origins():
    path = os.path.join(ROOT, "Server", "unit-origins.json")
    try:
        with open(path, encoding="utf8") as f:
            data = json.load(f)
    except (OSError, json.JSONDecodeError) as e:
        sys.exit("cannot read Server/unit-origins.json: %s" % e)
    if not isinstance(data, dict) or not isinstance(data.get("units"), dict):
        sys.exit("Server/unit-origins.json must contain a 'units' object")
    return {name.casefold(): entry for name, entry in data["units"].items() if isinstance(name, str) and isinstance(entry, dict)}


def dungeon_places(origins):
    names = {}
    path = os.path.join(ROOT, "Server", "dungeons.json")
    try:
        with open(path, encoding="utf8") as f:
            text = f.read()
        names = {map_name[len("dungeon_"):]: name for map_name, name in
                 re.findall(r'"map"\s*:\s*"(dungeon_[^"]+)"\s*,\s*"name"\s*:\s*"([^"]+)"', text)}
    except OSError:
        pass

    ids = ["tutorial"]
    if os.path.isdir(MAPS):
        ids.extend(os.path.splitext(name)[0][len("dungeon_"):]
                   for name in sorted(os.listdir(MAPS), key=str.casefold)
                   if name.startswith("dungeon_") and name.endswith(".json"))
    known = {place.casefold() for place in ids}
    extra = {place for entry in origins.values() for place in entry.get("dungeons", [])
             if isinstance(place, str) and place.casefold() not in known}
    ids.extend(sorted(extra, key=str.casefold))
    return [(place, names.get(place, "Tutorial" if place == "tutorial" else place)) for place in ids]


def biome_places(origins):
    path = os.path.join(ROOT, "Server", "world-enemy-defaults.json")
    if os.path.isfile(path):
        try:
            with open(path, encoding="utf8") as f:
                regions = json.load(f).get("regions", {})
            ordered = [(key, region.get("zone") or key) for key, region in regions.items() if isinstance(region, dict)]
        except (OSError, json.JSONDecodeError, AttributeError) as e:
            sys.exit("cannot read Server/world-enemy-defaults.json: %s" % e)
    else:
        ordered = []
    known = {place.casefold() for place, _ in ordered}
    extra = {place for entry in origins.values() for place in entry.get("world", [])
             if isinstance(place, str) and place.casefold() not in known}
    ordered.extend((place, place) for place in sorted(extra, key=str.casefold))
    return ordered


def jd(obj):
    return json.dumps(obj, ensure_ascii=False, separators=(", ", ": "))


class Grid:
    """Items in rows, every row centered on u = 0, about square. Row r is at v = v_start + r * row_pitch (+ gap from gap_row on)."""

    def __init__(self, count, pitch, row_pitch, gap_row=None, gap=0.0):
        self.pitch = pitch
        self.row_pitch = row_pitch
        self.count = count
        self.cols = max(1, min(int((2 * LIMIT) // pitch), math.ceil(math.sqrt(count * row_pitch / pitch))))
        self.rows = max(1, math.ceil(count / self.cols))
        self.gap_row = gap_row
        self.gap = gap if gap_row is not None else 0.0
        self.height = self.rows * row_pitch + self.gap
        self.v_start = 0.0

    def row_v(self, row):
        return self.v_start + row * self.row_pitch + (self.gap if self.gap_row is not None and row >= self.gap_row else 0.0)

    def place(self, i):
        col, row = i % self.cols, i // self.cols
        in_row = min(self.cols, self.count - row * self.cols)
        u = (col - (in_row - 1) / 2.0) * self.pitch      # every row is centered
        return round(u, 1), round(self.row_v(row), 1), row

    def bottom(self):
        return self.v_start - self.row_pitch / 2

    def top(self):
        return self.row_v(self.rows - 1) + self.row_pitch / 2

    def plaza_v(self):
        """Middle of the free strip (only with a gap)."""
        return self.v_start + (self.gap_row - 0.5) * self.row_pitch + self.gap / 2


def row_checkpoints(grid, every, label):
    """A checkpoint in front of every "every"-th row (jump with /room N)."""
    result = []
    for row in range(0, grid.rows, every):
        v = grid.row_v(row) - grid.row_pitch * 0.9
        result.append((label + " row " + str(row + 1), NEVER, v))
    return result


def snap_rect(r):
    return (math.floor(r[0] / 12.0) * 12, math.ceil(r[1] / 12.0) * 12, math.floor(r[2] / 12.0) * 12, math.ceil(r[3] / 12.0) * 12)


def margin_rect(box):
    return (box[0] - MARGIN, box[1] + MARGIN, box[2] - MARGIN, box[3] + MARGIN)


def drawing(shape, walls=None):
    """The plain floor under the whole map: the union of rectangles (each a box of whole tiles), as the file's ASCII drawing.
    One rectangle = a plain box; several = a shape that follows the content (the enemies map narrows where the bosses are).
    walls: wall sub-cells (si, sj) inside the floor, drawn as #."""
    walls = walls or set()
    rects = [snap_rect(r) for r in shape]
    umin, umax = min(r[0] for r in rects), max(r[1] for r in rects)
    vmin, vmax = min(r[2] for r in rects), max(r[3] for r in rects)
    if min(umin, vmin) < -LIMIT or max(umax, vmax) > LIMIT:
        sys.exit("the map does not fit the game's grid (u %d..%d, v %d..%d)" % (umin, umax, vmin, vmax))
    width, height = (umax - umin) // 3, (vmax - vmin) // 3
    lines = []
    for row in range(height):                       # first line = the highest sj
        v = vmax - 3 * row - 1.5
        chars = []
        for col in range(width):
            u = umin + 3 * col + 1.5
            if not any(r[0] < u < r[1] and r[2] < v < r[3] for r in rects):
                chars.append("-")
            else:
                chars.append("#" if (umin // 3 + col, vmin // 3 + height - 1 - row) in walls else ".")
        lines.append("".join(chars))
    legend = ". free floor, - no floor. First line = last sj row (the back). The walls are the edge walls of the floor (wallsOnEdges)."
    if walls:
        legend = ". free floor, # wall, - no floor. First line = last sj row (the back). Plus the edge walls of the floor (wallsOnEdges)."
    return {"siStart": umin // 3, "sjStart": vmin // 3, "legend": legend, "lines": lines}, (umin, umax, vmin, vmax)


def write_map(file_id, name, note, shape, pieces, decor, signs, points, spawn, spawns, types, checkpoints, max_enemies, script_note=None,
              walls=None, territory_areas=None):
    note = {
        "map_maker_floors": "Catalog of every floor tile of the game. Assets are grouped like the map editor: area, ground tag and asset kind. Each group has a heading; the tile name is written on the floor in front of it. /room N jumps to groups and rows. Nothing ends the map: leave with /leave.",
        "map_maker_decor": "Catalog of every decoration in the game. Assets are grouped like the map editor: area, ground tag and asset kind. Each group has a heading and /room N checkpoints. Nothing ends the map: leave with /leave.",
    }.get(file_id, note)
    draw, (umin, umax, vmin, vmax) = drawing(shape, walls)
    L = []
    L.append("{")
    L.append('  "format": "steambirds-map",')
    L.append('  "version": 1,')
    L.append('  "id": "%s",' % file_id)
    L.append('  "name": %s,' % json.dumps(name))
    L.append('  "terrain": "%s",' % TERRAIN)
    L.append('  "territory": %d,' % TERRITORY)
    L.append('  "note": %s,' % json.dumps(note))
    L.append('  "floor": {"wallsOnEdges": true, "voidMargin": 4, "voidTerritory": 74, "drawingPieces": %s,' % jd(DRAWING_PIECES))
    L.append('    "drawing": {"siStart": %d, "sjStart": %d, "legend": %s, "lines": [' % (draw["siStart"], draw["sjStart"], json.dumps(draw["legend"])))
    L.append(",\n".join('      "%s"' % row for row in draw["lines"]))
    L.append("    ]},")
    L.append('    "pieces": [')
    L.append(",\n".join("      " + jd(p) for p in pieces))
    if territory_areas:
        L.append("    ],")
        L.append('    "territoryAreas": [')
        L.append(",\n".join("      " + jd(a) for a in territory_areas))
    L.append("  ]},")
    L.append('  "decor": [')
    L.append(",\n".join("    " + jd(d) for d in decor))
    L.append("  ],")
    L.append('  "buildings": [],')
    L.append('  "spawn": ' + jd({"u": 0.0, "v": round(spawn, 1), "rot": 315}) + ",")
    L.append('  "points": {')
    L.append(",\n".join("    " + json.dumps(k) + ": " + jd(p) for k, p in points.items()))
    L.append("  },")
    L.append('  "groups": {},')
    L.append('  "areas": {"all": ' + jd({"minU": umin + 6, "maxU": umax - 6, "minV": vmin + 6, "maxV": vmax - 6}) + "},")
    L.append('  "lines": {},')
    L.append('  "values": {"tier": 1' + (', "maxEnemies": %d' % max_enemies if max_enemies else "") + "},")
    L.append('  "checkpoints": [')
    checkpoint_items = []
    for checkpoint in checkpoints:
        if len(checkpoint) == 3:
            name, active_at_v, v = checkpoint
            u = 0.0
        else:
            name, active_at_v, u, v = checkpoint
        checkpoint_items.append({"name": name, "activeAtV": active_at_v, "u": round(u, 1), "v": round(v, 1), "rot": 315})
    L.append(",\n".join("    " + jd(checkpoint) for checkpoint in checkpoint_items))
    L.append("  ],")
    L.append('  "gates": [],')
    L.append('  "sideGates": [],')
    L.append('  "signs": [')
    L.append(",\n".join("    " + jd(s) for s in signs))
    L.append("  ],")
    L.append('  "types": {')
    L.append(",\n".join("    " + json.dumps(k) + ": " + jd(t) for k, t in types.items()))
    L.append("  },")
    L.append('  "encounters": []' + ("," if spawns else ""))
    if spawns:
        L.append('  "script": {')
        L.append('    "note": %s,' % json.dumps(script_note or
            "Every enemy is a spawn of its own, asleep, no wake radius and no group: it only wakes up when it takes damage (and nothing else wakes with it)."))
        L.append('    "spawns": [')
        L.append(",\n".join("      " + jd(s) for s in spawns))
        L.append("    ],")
        L.append('    "rules": []')
        L.append("  }")
    L.append("}")
    path = os.path.join(MAPS, file_id + ".json")
    with open(path, "w", encoding="utf8", newline="\n") as f:
        f.write("\n".join(L) + "\n")
    return path


def bounding_box(*groups):
    us, vs = [], []
    for g in groups:
        for u, v in g:
            us.append(u)
            vs.append(v)
    return min(us), max(us), min(vs), max(vs)


def ground_layout(groups, pitch, row_pitch):
    layouts = []
    for key, members in groups:
        grid = Grid(len(members), pitch, row_pitch)
        grid.cols = min(GROUND_COLUMNS, len(members))
        grid.rows = math.ceil(len(members) / grid.cols)
        grid.height = grid.rows * row_pitch
        layouts.append({"key": key, "members": members, "grid": grid,
                        "height": GROUND_SECTION_GAP + grid.height})

    lanes = [[] for _ in range(min(GROUND_LANES, len(layouts)))]
    target_height = sum(layout["height"] for layout in layouts) / len(lanes)
    lane_index = 0
    lane_height = 0.0
    for index, layout in enumerate(layouts):
        lanes_left = len(lanes) - lane_index
        groups_left = len(layouts) - index
        if lane_index < len(lanes) - 1 and lane_height > 0 and lane_height + layout["height"] > target_height and groups_left >= lanes_left:
            lane_index += 1
            lane_height = 0.0
        lanes[lane_index].append(layout)
        lane_height += layout["height"]

    lane_width = GROUND_COLUMNS * pitch
    lane_step = lane_width + GROUND_LANE_GAP
    centers = [(index - (len(lanes) - 1) / 2) * lane_step for index in range(len(lanes))]
    checkpoints = [("start", -NEVER, 0.0, 0.0)]
    placements = []
    max_height = max(sum(layout["height"] for layout in lane) for lane in lanes)
    group_number = 0
    for lane_index, lane in enumerate(lanes):
        lane_height = sum(layout["height"] for layout in lane)
        cursor = -lane_height / 2
        center = centers[lane_index]
        for layout in lane:
            group_number += 1
            area, tag, kind = layout["key"]
            grid = layout["grid"]
            title = "%s > %s > %s (%d)" % (area.upper(), tag, kind, len(layout["members"]))
            grid.v_start = cursor + GROUND_SECTION_GAP + row_pitch / 2
            placements.append((center, title, layout["members"], grid))
            for row in range(0, grid.rows, 5):
                checkpoints.append(("ground_%02d_row_%d" % (group_number, row + 1), NEVER, center,
                                    grid.row_v(row) - row_pitch * 0.9))
            cursor += layout["height"]

    left = centers[0] - lane_width / 2 - MARGIN
    right = centers[-1] + lane_width / 2 + MARGIN
    shape = [(left, right, -max_height / 2 - MARGIN, max_height / 2 + MARGIN)]
    return placements, checkpoints, shape


def make_floors(floors):
    pitch, row_pitch = 12.0, 24.0
    groups = ground_asset_groups(floors)
    placements, checkpoints, shape = ground_layout(groups, pitch, row_pitch)
    pieces = []
    signs = [{"key": "FLOORS: %d floor tiles in editor groups" % len(floors), "u": 0.0,
              "v": 14.0, "radius": 40, "rot": 0}]
    for center, title, members, grid in placements:
        signs.append({"key": title, "u": round(center, 1),
                      "v": round(grid.v_start - row_pitch, 1), "radius": 45, "rot": 0})
        for i, (name, asset_id) in enumerate(members):
            local_u, v, _ = grid.place(i)
            a = int(math.floor((center + local_u) / 12.0))
            b = int(round(v / 12.0))
            for k in (0, 1):
                for l in (0, 1):
                    pieces.append({"p": 2 * a + k, "q": 2 * b + l, "id": asset_id, "name": name, "rot": 0})
            signs.append({"key": name, "u": 12 * a + 6, "v": 12 * b - 6, "radius": 7, "rot": 0})
    path = write_map("map_maker_floors", "Map Maker: Floors",
                     "Catalog of every floor piece of the game (generated by tools/make_map_maker_helper.py from the game data). The plane starts in the middle; the pieces are in rows, one tile each, with the name written on the floor in front of it, on a plain floor with walls all around. /room N jumps to a group of rows. Nothing ends this map: leave with /leave.",
                     shape, pieces, [], signs, {}, 0.0, [], {}, checkpoints, 0)
    return path, len(floors), len(groups)


def make_decor(decor):
    pitch, row_pitch = 17.0, 18.0
    groups = ground_asset_groups(decor)
    placements, checkpoints, shape = ground_layout(groups, pitch, row_pitch)
    out = []
    signs = [{"key": "DECORATION: %d assets in editor groups" % len(decor), "u": 0.0,
              "v": 14.0, "radius": 40, "rot": 0}]
    for center, title, members, grid in placements:
        signs.append({"key": title, "u": round(center, 1),
                      "v": round(grid.v_start - row_pitch, 1), "radius": 45, "rot": 0})
        for i, (name, asset_id) in enumerate(members):
            local_u, v, _ = grid.place(i)
            u = center + local_u
            out.append({"id": asset_id, "name": name, "u": round(u, 1), "v": v, "z": 0.5, "rot": 0})
            signs.append({"key": name, "u": round(u, 1), "v": round(v - 5, 1), "radius": 9, "rot": 0})
    path = write_map("map_maker_decor", "Map Maker: Decoration",
                     "Catalog of every decoration of the game (generated by tools/make_map_maker_helper.py from the game data). The plane starts in the middle; the decorations are in rows, with the name written on the floor in front of each, on a plain floor with walls all around. /room N jumps to a group of rows. Nothing ends this map: leave with /leave.",
                     shape, [], out, signs, {}, 0.0, [], {}, checkpoints, 0)
    return path, len(decor), len(groups)


def make_enemies(normal, bosses, origins, dungeons, biomes):
    points, spawns, types, signs = {}, [], {}, []
    all_names = normal + bosses
    grouped = {}

    def add_group(kind, place, label, unit):
        key = (kind, place)
        grouped.setdefault(key, {"label": label, "units": []})["units"].append(unit)

    for name in all_names:
        origin = origins.get(name.casefold(), {})
        assigned = False
        for place in origin.get("dungeons", []):
            if isinstance(place, str):
                label = next((title for dungeon, title in dungeons if dungeon.casefold() == place.casefold()), place)
                display = label if label.casefold() == place.casefold() else "%s (%s)" % (label, place)
                add_group("dungeon", place, display, name)
                assigned = True
        for place in origin.get("world", []):
            if isinstance(place, str):
                label = next((title for biome, title in biomes if biome.casefold() == place.casefold()), place)
                display = label if label.casefold() == place.casefold() else "%s (%s)" % (label, place)
                add_group("world", place, display, name)
                assigned = True
        if origin.get("generic") is True:
            add_group("generic", "generic", "Generic", name)
            assigned = True
        if not assigned:
            add_group("unassigned", "unassigned", "Unassigned", name)

    ordered_groups = []
    for place, label in dungeons:
        key = ("dungeon", place)
        if key in grouped:
            ordered_groups.append((key, grouped.pop(key)))
    for place, label in biomes:
        key = ("world", place)
        if key in grouped:
            ordered_groups.append((key, grouped.pop(key)))
    for key in (("generic", "generic"), ("unassigned", "unassigned")):
        if key in grouped:
            ordered_groups.append((key, grouped.pop(key)))
    ordered_groups.extend(sorted(grouped.items(), key=lambda item: (item[0][0], item[0][1].casefold())))

    section_gap = 20.0
    center_gap = 60.0
    layouts = [(key, group, Grid(len(group["units"]), 10.0, 10.0)) for key, group in ordered_groups]
    for _, group, grid in layouts:
        grid.cols = min(36, len(group["units"]))
        grid.rows = math.ceil(len(group["units"]) / grid.cols)
        grid.height = grid.rows * grid.row_pitch
    center_after = (len(layouts) + 1) // 2
    total = sum(section_gap + grid.height for _, _, grid in layouts) + center_gap
    cursor = -total / 2
    max_width = 0.0
    spawn_v = 0.0
    checkpoints = [("start", -NEVER, 0.0)]

    for group_index, (key, group, grid) in enumerate(layouts):
        if group_index == center_after:
            spawn_v = cursor + center_gap / 2
            cursor += center_gap
        title = "%s (%d units)" % (key[0].upper(), len(group["units"])) if key[0] in ("generic", "unassigned") else \
            "%s: %s (%d units)" % (key[0].upper(), group["label"], len(group["units"]))
        signs.append({"key": title, "u": 0.0, "v": round(cursor + section_gap / 2, 1), "radius": 55, "rot": 0})
        grid.v_start = cursor + section_gap + grid.row_pitch / 2
        max_width = max(max_width, grid.cols * grid.pitch / 2)
        for row in range(0, grid.rows, 5):
            checkpoints.append((key[0] + "_" + key[1] + "_row_" + str(row + 1), NEVER,
                                grid.row_v(row) - grid.row_pitch * 0.9))
        for i, name in enumerate(group["units"]):
            u, v, row = grid.place(i)
            pid = "e%04d" % len(points)
            points[pid] = {"u": u, "v": v, "rot": 135}
            types[name] = {"name": name, "template": name, "ai": "generic_chase"}
            spawns.append({"name": pid, "type": name, "point": pid, "area": "all", "asleep": True, "wakeRadius": 0})
            signs.append({"key": name, "u": u, "v": round(v - 6, 1), "radius": grid.pitch * 0.55, "rot": 0})
        cursor += section_gap + grid.height
    signs.append({"key": "%d enemy units grouped by origin" % len(all_names), "u": -55.0,
                  "v": round(spawn_v, 1), "radius": 55, "rot": 0})
    checkpoints[0] = ("start", -NEVER, spawn_v)
    bottom = -total / 2 - MARGIN
    top = total / 2 + MARGIN
    shape = [(-max_width - MARGIN, max_width + MARGIN, bottom, top)]
    path = write_map("map_maker_enemies", "Map Maker: Enemies",
                     "Catalog of every enemy unit of the game, grouped by the dungeons and biomes in Server/unit-origins.json (generated by tools/make_map_maker_helper.py from the game data). Units assigned to several places appear in each group; units without an origin appear under Unassigned. Each unit's name is written on the floor in front of it. Enemies wait asleep and only wake up when they take damage (script spawns, no group; values.maxEnemies lifts the usual limit of 140 living enemies). /room N jumps to a group of rows. Nothing ends this map: leave with /leave.",
                     shape, [], [], signs, points, spawn_v, spawns, types, checkpoints, len(spawns) + 20)
    return path, len(spawns), len(ordered_groups)


# ---------------------------------------------------------------- effects catalog (configBinary statefulEffects)

EFFECT_COLS = 8
EFFECT_PITCH = 23.0          # half of the first layout (46)
EFFECT_ROW = 20.0            # half of the first layout (40)
EFFECT_NAME_DV = 7.0         # floor name in front of the drone, half of the first 14
# Gap from the outermost drone to the wall, half of the first layout (left 79, right 67, bottom 76, top 52).
EFFECT_WALL_LEFT = 39.5
EFFECT_WALL_RIGHT = 33.5
EFFECT_WALL_BOTTOM = 38.0
EFFECT_WALL_TOP = 26.0
EFFECT_UNIT = "drone"          # small body, so the picture around it is the effect and not the mesh
# Order on the map: shield looks first (what Shield look is chosen from), then the other enemy looks,
# then detection rings, then everything else the client can show on a unit.
EFFECT_GROUPS = ("SHIELDS", "ENEMY LOOKS", "DETECTION", "OTHER")
# Client status paints (unit flags), not statefulEffects names. "shielded" is the enemy shield: it paints the unit's art.
STATUS_EFFECTS = (
    "shielded", "safe", "slow", "burn", "weaken", "confuse", "blind", "damageBoosted",
    "damageResisted", "externalShielded", "scaled", "bash",
)


def config_binary_path():
    candidates = [
        os.path.join(DATA, "configBinary"),
        os.path.join(GAME, "Steambirds_Data", "StreamingAssets", "configBinary"),
    ]
    for path in candidates:
        if path and os.path.isfile(path):
            return path
    return None


class _Bin:
    def __init__(self, data):
        self.d = data
        self.i = 0

    def u8(self):
        b = self.d[self.i]
        self.i += 1
        return b

    def i32(self):
        v = struct.unpack_from("<i", self.d, self.i)[0]
        self.i += 4
        return v

    def u16(self):
        v = struct.unpack_from("<H", self.d, self.i)[0]
        self.i += 2
        return v

    def i64(self):
        v = struct.unpack_from("<q", self.d, self.i)[0]
        self.i += 8
        return v

    def comp(self):
        value = 0
        shift = 0
        while True:
            b = self.u8()
            value |= (b & 0x7F) << shift
            shift += 7
            if (b & 0x80) == 0:
                return value

    def string(self):
        n = self.comp()
        text = self.d[self.i:self.i + n].decode("utf-8")
        self.i += n
        return text


def _read_text(r, strings, kind):
    if kind == 0:
        return None
    if kind == 240:
        return r.string()
    if kind == 255:
        i = r.comp()
        return strings.get(i)
    raise ValueError("unknown text marker %d" % kind)


def _read_node(r, strings):
    kind = r.u8()
    if kind == 1:
        node = {}
        for _ in range(r.comp()):
            key = _read_text(r, strings, r.u8()) or ""
            node[key] = _read_node(r, strings)
        return node
    if kind == 2:
        return [_read_node(r, strings) for _ in range(r.comp())]
    if kind == 3:
        return _read_text(r, strings, r.u8())
    return None


def _config_files(path):
    """The game's configBinary, as DarkConfig reads it (same layout as Server/GameData/ConfigBinary.cs)."""
    raw = open(path, "rb").read()
    if len(raw) < 7:
        raise ValueError("configBinary is too short")
    magic, version, compression, encryption = struct.unpack_from("<iBBB", raw, 0)
    if magic != 860704227 or version != 1 or encryption != 0:
        raise ValueError("not a readable configBinary (magic %s version %s encryption %s)" % (magic, version, encryption))
    if compression == 0:
        body = raw[7:]
    elif compression == 1:
        body = zlib.decompress(raw[7:])
    elif compression == 2:
        body = gzip.decompress(raw[7:])
    elif compression == 3:
        body = lzma.decompress(raw[7:], format=lzma.FORMAT_ALONE)
    else:
        raise ValueError("unknown configBinary compression %s" % compression)
    r = _Bin(body)
    strings = {}
    count = r.i32()
    for _ in range(count):
        sid = r.comp()
        text = r.string()
        strings[sid] = text
    files = {}
    for _ in range(r.u16()):
        name = r.string()
        r.i32()
        r.i32()
        r.i64()
        files[name] = _read_node(r, strings)
    return files


def _s32(value):
    value &= 0xFFFFFFFF
    return value - 0x100000000 if value >= 0x80000000 else value


def _string_hash(text):
    """Mono string.GetHashCode (Server/GameData/MonoHash.cs). Low 16 bits are the effect id the client shows."""
    hash1 = 5381
    hash2 = 5381
    i = 0
    while i < len(text):
        hash1 = _s32(((hash1 << 5) + hash1) ^ ord(text[i]))
        if i + 1 >= len(text):
            break
        hash2 = _s32(((hash2 << 5) + hash2) ^ ord(text[i + 1]))
        i += 2
    return _s32(hash1 + hash2 * 1566083941)


def _effect_id(name):
    low = _string_hash(name.strip()) & 0xFFFF
    return low - 0x10000 if low >= 0x8000 else low


def _effect_group(name):
    n = name.lower()
    if "shield" in n or n.startswith("stasis"):
        return 0
    if "enemy" in n:
        return 1
    if n.startswith("detection"):
        return 2
    return 3


def read_stateful_effects(path):
    files = _config_files(path)
    node = files.get("statefulEffects")
    if not isinstance(node, dict) or not node:
        raise ValueError("statefulEffects is missing in " + path)
    # The client's effect id is the low 16 bits of the name hash. Two names with the same id would draw the same picture.
    seen = {}
    names = []
    for name, body in node.items():
        if not isinstance(name, str) or not name.strip():
            continue
        prefab = ""
        if isinstance(body, dict):
            prefab = body.get("loopPrefab") or ""
        if not prefab:
            print("effects  %s has no loopPrefab; it will not stay visible on the unit" % name)
        eid = _effect_id(name)
        if eid == 0:
            print("effects  %s hashes to 0, so the client draws nothing for it" % name)
        other = seen.get(eid)
        if other:
            print("effects  %s and %s share effect id %d; the client cannot tell them apart" % (other, name, eid))
        seen[eid] = name
        names.append(name)
    names.sort(key=lambda n: (_effect_group(n), n.lower()))
    folded = {}
    for name in names:
        key = name.lower()
        if key in folded:
            print("effects  %s and %s differ only by case; the map type of the second one is suffixed" % (folded[key], name))
        folded[key] = name
    return names


def _effect_rows(names):
    """Each group starts on its own row, 8 across, so the shields are the whole first row."""
    rows = []
    current_group = None
    current = []
    for name in names:
        group = _effect_group(name)
        if current and (group != current_group or len(current) == EFFECT_COLS):
            rows.append((current_group, current))
            current = []
        current_group = group
        current.append(name)
    if current:
        rows.append((current_group, current))
    return rows


def _status_rows():
    rows = []
    for start in range(0, len(STATUS_EFFECTS), EFFECT_COLS):
        rows.append(("status", list(STATUS_EFFECTS[start:start + EFFECT_COLS])))
    return rows


def _group_label(group):
    return "STATUS FLAGS" if group == "status" else EFFECT_GROUPS[group]


def _wall_line(target, inward):
    """Floor edge on the 12-unit grid nearest to target. A tie stays toward the drones (inward is -1 or +1)."""
    low = math.floor(target / 12.0) * 12
    high = low + 12
    if abs(target - low) < abs(high - target):
        return low
    if abs(high - target) < abs(target - low):
        return high
    return high if inward > 0 else low


def make_effects(names):
    rows = _status_rows() + _effect_rows(names)
    height = len(rows) * EFFECT_ROW
    v_start = -height / 2 + EFFECT_ROW / 2
    spawn_v = v_start - EFFECT_ROW
    points, spawns, types, signs = {}, [], {}, []
    used_keys = {}
    banners = set()
    signs.append({"key": "EFFECTS: %d looping looks, plus the status flags in front (shielded paints the unit: that is the enemy shield)." % len(names),
                  "u": 0.0, "v": round(spawn_v + EFFECT_NAME_DV, 1), "radius": 25, "rot": 0})
    index = 0
    for r, (group, items) in enumerate(rows):
        v = round(v_start + r * EFFECT_ROW, 1)
        if group not in banners:
            banners.add(group)
            signs.append({"key": _group_label(group), "u": round(-(EFFECT_COLS - 1) / 2 * EFFECT_PITCH - 14, 1),
                          "v": v, "radius": 11, "rot": 0})
        for c, name in enumerate(items):
            u = round((c - (len(items) - 1) / 2.0) * EFFECT_PITCH, 1)
            key = name
            if key.lower() in used_keys:
                key = name + " 2"
            used_keys[key.lower()] = name
            pid = "e%04d" % index
            index += 1
            points[pid] = {"u": u, "v": v, "rot": 135}
            kind = {"name": name, "template": EFFECT_UNIT, "ai": "generic_idle", "invulnerable": True}
            if group == "status":
                kind["statusEffect"] = name
            else:
                kind["visualEffect"] = name
            types[key] = kind
            spawns.append({"name": pid, "type": key, "point": pid, "area": "all",
                           "asleep": True, "wakeRadius": 0, "invulnerable": True})
            signs.append({"key": name, "u": u, "v": round(v - EFFECT_NAME_DV, 1), "radius": 10, "rot": 0})
    cps = [("start", -NEVER, spawn_v)]
    announced = set()
    for r, (group, _items) in enumerate(rows):
        if group in announced:
            continue
        announced.add(group)
        cps.append((_group_label(group), NEVER, v_start + r * EFFECT_ROW - EFFECT_ROW * 0.9))
    us = [p["u"] for p in points.values()]
    vs = [p["v"] for p in points.values()]
    # The wall sits at half the old gap from the outermost drone. The floor edge is a whole tile, so it lands on the
    # 12-unit line nearest to that (a tie stays closer to the drones).
    left = _wall_line(min(us) - EFFECT_WALL_LEFT, 1)
    right = _wall_line(max(us) + EFFECT_WALL_RIGHT, -1)
    bottom = _wall_line(min(vs) - EFFECT_WALL_BOTTOM, 1)
    top = _wall_line(max(vs) + EFFECT_WALL_TOP, -1)
    note = ("Catalog of every looping visual effect of the client (generated by tools/make_map_maker_helper.py from configBinary statefulEffects). "
            "Each one is a still drone; the name on the floor in front of it is the exact effect name used by Shield look and by a unit's visual effect. "
            "The first rows are the client status flags (shielded paints the unit's own art: that is the enemy shield, and it is not a statefulEffects name), then the shield looks, the other enemy looks, the detection rings and the rest. "
            "They wait asleep and do not shoot. /room N jumps to a group. Nothing ends this map: leave with /leave.")
    script_note = "Every effect is one still drone (generic_idle, asleep, invulnerable, no wake radius). visualEffect is the statefulEffects name."
    path = write_map("map_maker_effects", "Map Maker: Effects", note, [(left, right, bottom, top)], [], [], signs, points,
                     spawn_v, spawns, types, cps, len(names) + 20, script_note)
    return path, len(spawns), len(rows)


# ---------------------------------------------------------------------------------------------------- terrains (territories)

def _int(value, default=0):
    try:
        return int(float(value))
    except (TypeError, ValueError):
        return default


def _text(node):
    return node if isinstance(node, str) else ""


class _Origin:
    """Where the game uses one territory: the same words as the map editor's terrain picker (Launcher/Editor/TerrainCatalog.cs)."""

    def __init__(self):
        self.world = False
        self.hidden = False
        self.dungeons = []
        self.terrains = []
        self.nexus = False
        self.combat_sim = False
        self.tutorial = False

    def parts(self):
        """One line each. The editor joins the dungeons on one line and keeps two of them; the floor text has room for each one."""
        parts = []
        if self.world:
            parts.append("Open world, boss region" if self.hidden else "Open world")
        if self.nexus:
            parts.append("Rebel City (Nexus)")
        for dungeon in self.dungeons:
            parts.append("Dungeon: " + dungeon)
        if self.combat_sim:
            parts.append("Combat Sim")
        if self.tutorial:
            parts.append("Tutorial")
        return parts or ["Not used by any terrain"]


def read_territories(files, ground_names):
    """Every territory of territoryTiles, as the map editor lists them (Launcher/Core/GameData/GameConfig.WorldTiles.cs and
    Launcher/Editor/TerrainCatalog.cs): number, name, zone, floor tag, wall tag, where the game uses it, and the floor pieces of its
    ground (<tag>_center_NN, in the order of NN) with the game's weights."""
    tiles = files.get("territoryTiles")
    if not isinstance(tiles, dict) or not tiles:
        raise ValueError("territoryTiles is missing in the configBinary")
    lore = files.get("Texts/en-US/lore") or {}
    dungeon_texts = files.get("Texts/en-US/dungeons") or {}
    assets = files.get("groundAssets") or {}

    def inherited(tile, key):
        current = tile
        for _ in range(12):
            node = tiles.get(current)
            if not isinstance(node, dict):
                return None
            if key in node:
                return node[key]
            current = _text(node.get("basedOn"))
            if not current:
                return None
        return None

    rows = []
    for name in tiles:
        if name in ("default", "empty"):
            continue
        tid = _int(inherited(name, "ID"))
        ground = _text(inherited(name, "groundTag"))
        if tid <= 0 or tid > 255 or not ground:
            continue
        has_floor = ground != NO_TAG
        wall = _text(inherited(name, "wallTag"))
        if not wall or wall == NO_TAG:
            wall = ground if has_floor else ""
        rows.append({"id": tid, "name": name, "zone": _text(lore.get("territory_tile_%s_name" % name)).strip(),
                     "floor": ground if has_floor else "", "wall": wall})
    rows.sort(key=lambda r: (r["id"], r["name"].lower()))
    by_name = {}
    for row in rows:
        by_name.setdefault(row["name"].lower(), row)

    origins = {}

    def origin_of(tid):
        return origins.setdefault(tid, _Origin())

    known = {terrain.lower(): label for terrain, _, label in EDITOR_DUNGEONS + EDITOR_OTHERS}
    for terrain in files.get("territories") or []:
        if not isinstance(terrain, dict):
            continue
        name = _text(terrain.get("name"))
        if not name:
            continue
        text = dungeon_texts.get(name)
        display = text if isinstance(text, str) else _text(text.get("name")) if isinstance(text, dict) else ""
        dungeon = display or known.get(name.lower(), "")
        role = _text(terrain.get("role"))
        listed = []
        for sub in terrain.get("territories") or []:
            if not isinstance(sub, dict):
                continue
            tile = _text(sub.get("name"))
            if not tile or tile in [t for t, _ in listed]:
                continue
            # sortOrder -1 and an elevation band the world never picks (1000) are how the game hides a region.
            listed.append((tile, _int(sub.get("sortOrder")) < 0 and _int(sub.get("minElevation")) >= 1000))
        for tile, hidden in listed:
            row = by_name.get(tile.lower())
            if not row:
                continue
            origin = origin_of(row["id"])
            if role == "World":
                origin.world = True
                origin.hidden = origin.hidden or hidden
            elif role == "Nexus":
                origin.nexus = True
                origin.terrains.append(name)
            elif role == "CombatSim":
                origin.combat_sim = True
                origin.terrains.append(name)
            elif role == "Tutorial":
                origin.tutorial = True
                origin.terrains.append(name)
            else:
                label = dungeon + " (" + name + ")" if dungeon else name
                if label not in origin.dungeons:
                    origin.dungeons.append(label)
                if name.lower() not in [t.lower() for t in origin.terrains]:
                    origin.terrains.append(name)
    for terrain, tid, label in EDITOR_DUNGEONS:
        origin = origin_of(tid)
        if not any(d.lower().startswith(label.lower()) for d in origin.dungeons):
            origin.dungeons.append(label + " (" + terrain + ")")
        if terrain.lower() not in [t.lower() for t in origin.terrains]:
            origin.terrains.append(terrain)

    for row in rows:
        row["used"] = (origins.get(row["id"]) or _Origin()).parts()
        prefix = row["floor"].lower() + "_center_"
        centers = []
        if row["floor"]:
            for asset_id, asset_name in ground_names.items():
                tail = asset_name[len(prefix):]
                if asset_name.lower().startswith(prefix) and tail.isdigit():
                    centers.append((int(tail), asset_id, asset_name))
        centers.sort()
        pieces = []
        for _, asset_id, asset_name in centers:
            body = assets.get(asset_name)
            weight = 1.0
            if isinstance(body, dict) and "weight" in body:
                try:
                    weight = float(body["weight"])
                except (TypeError, ValueError):
                    weight = 1.0
                if weight < 0:
                    weight = 1.0
            pieces.append((asset_id, asset_name, weight))
        row["pieces"] = pieces
    return rows


def ground_names():
    names = {}
    for line in open(os.path.join(DATA, "ground_assets.txt"), encoding="utf8"):
        m = re.match(r"ID=(-?\d+) name=(\S+)", line)
        if m and 0 <= int(m[1]) <= 65535:
            names.setdefault(int(m[1]), m[2])
    return names


def _terrain_lines(row):
    """The terrain card of the map editor, line by line (plain ASCII: the floor text's font may not have the editor's dot)."""
    lines = ["#%d  %s" % (row["id"], row["name"])]
    if row["zone"] and row["zone"].lower() != row["name"].lower():
        lines.append(row["zone"])
    lines.extend(row["used"])
    floor = row["floor"] if row["floor"] else "none"
    if row["floor"] and not row["pieces"]:
        floor += " (no pieces)"
    lines.append("Floor: %s   Walls: %s" % (floor, row["wall"] or "none"))
    return lines


def _pick(rng, pieces):
    total = sum(w for _, _, w in pieces)
    if total <= 0:
        return pieces[0]
    x = rng.random() * total
    for piece in pieces:
        x -= piece[2]
        if x < 0 and piece[2] > 0:
            return piece
    return [p for p in pieces if p[2] > 0][-1]


def make_terrain(rows):
    import random
    count = len(rows)
    cols = min(TERRAIN_COLUMNS, count)
    room_rows = math.ceil(count / cols)
    pitch = TERRAIN_ROOM + TERRAIN_GAP
    width = 2 * TERRAIN_MARGIN + cols * TERRAIN_ROOM + (cols - 1) * TERRAIN_GAP
    height = TERRAIN_PLAZA + room_rows * TERRAIN_ROOM + (room_rows - 1) * TERRAIN_GAP + TERRAIN_MARGIN
    a_min = -(width // 2)
    b_min = -(height // 2)
    shape = [(a_min * 12.0, (a_min + width) * 12.0, b_min * 12.0, (b_min + height) * 12.0)]
    subs = 4 * TERRAIN_ROOM
    plaza_v = (b_min + TERRAIN_PLAZA / 2.0) * 12.0
    rise = TERRAIN_LINE / math.sqrt(2.0)        # one line up on the screen: as much +u as +v (Ground.ToWorld turns the map 45 degrees)

    pieces, walls, areas = [], set(), []
    signs = [
        {"key": "TERRAINS: the %d territories of the game, one room each, by number" % count, "u": 0.0,
         "v": round(plaza_v + 6.0, 1), "radius": 45, "rot": 0},
        {"key": "Each room: number and name, zone, where the game uses it, floor and walls", "u": round(-rise, 1),
         "v": round(plaza_v + 6.0 - rise, 1), "radius": 45, "rot": 0},
    ]
    checkpoints = [("start", -NEVER, 0.0, round(plaza_v, 1))]
    for index, row in enumerate(rows):
        col, line = index % cols, index // cols
        a0 = a_min + TERRAIN_MARGIN + col * pitch
        b0 = b_min + TERRAIN_PLAZA + line * pitch
        if col == 0:
            last = rows[min(count, index + cols) - 1]
            checkpoints.append(("row %d: #%d to #%d" % (line + 1, row["id"], last["id"]), NEVER, 0.0,
                                round((b0 - TERRAIN_GAP / 2.0) * 12.0 if line > 0 else plaza_v, 1)))
        areas.append({"name": "#%d %s" % (row["id"], row["name"]), "territory": row["id"],
                      "minU": a0 * 12.0, "maxU": (a0 + TERRAIN_ROOM) * 12.0, "minV": b0 * 12.0, "maxV": (b0 + TERRAIN_ROOM) * 12.0})

        # The floor of its ground (a ground with no pieces keeps the map's own floor, as the editor does when it is picked).
        usable = [p for p in row["pieces"] if p[2] > 0]
        if usable:
            rng = random.Random(row["id"])
            for p in range(2 * a0, 2 * (a0 + TERRAIN_ROOM)):
                for q in range(2 * b0, 2 * (b0 + TERRAIN_ROOM)):
                    asset_id, asset_name, _ = _pick(rng, usable)
                    # No "rot": the client then spins and mirrors the pieces like any floor of the game.
                    pieces.append({"p": p, "q": q, "id": asset_id, "name": asset_name})

        # A ring of wall sub-cells inside the room (so they have its territory), open in the middle tile of each side.
        s0, t0 = 4 * a0, 4 * b0
        for i in range(subs):
            if TERRAIN_DOOR[0] <= i <= TERRAIN_DOOR[1]:
                continue
            walls.update({(s0 + i, t0), (s0 + i, t0 + subs - 1), (s0, t0 + i), (s0 + subs - 1, t0 + i)})

        center_u = (a0 + TERRAIN_ROOM / 2.0) * 12.0
        center_v = (b0 + TERRAIN_ROOM / 2.0) * 12.0
        text = _terrain_lines(row)
        for n, key in enumerate(text):
            up = ((len(text) - 1) / 2.0 - n) * rise
            signs.append({"key": key, "u": round(center_u + up, 1), "v": round(center_v + up, 1),
                          "radius": TERRAIN_SIGN_RADIUS, "rot": 0})

    path = write_map("map_maker_terrain", "Map Maker: Terrains",
                     "Catalog of every territory of the game (generated by tools/make_map_maker_helper.py from the configBinary territoryTiles): what the map editor calls a terrain. One room each, by number, in rows from the start up: its tiles have that territory (floor.territoryAreas: palette, light, fog, floor height, wall art), its floor is the pieces of its ground with the game's frequencies (a territory with no floor keeps the corridor floor) and its ring of walls is its own wall art, with a door in the middle of each side. The text in the middle is the terrain card of the map editor: number and name, zone, where the game uses it, floor tag and wall tag. /room N jumps to a row. Nothing ends this map: leave with /leave.",
                     shape, pieces, [], signs, {}, plaza_v, [], {}, checkpoints, 0, walls=walls, territory_areas=areas)
    return path, count, room_rows


MAKERS = ("floors", "decor", "enemies", "effects", "terrain")


def main():
    wanted = [a.lower() for a in sys.argv[1:]] or list(MAKERS)
    unknown = [a for a in wanted if a not in MAKERS]
    if unknown:
        sys.exit("unknown map %s (choose from: %s)" % (", ".join(unknown), " ".join(MAKERS)))
    if "floors" in wanted or "decor" in wanted:
        floors, decor = read_assets()
        if "floors" in wanted:
            path, count, groups = make_floors(floors)
            print("floors  %d tiles in %d groups -> %s" % (count, groups, path))
        if "decor" in wanted:
            path, count, groups = make_decor(decor)
            print("decor   %d assets in %d groups -> %s" % (count, groups, path))
    if "enemies" in wanted:
        normal, bosses = read_enemies()
        origins = read_unit_origins()
        dungeons = dungeon_places(origins)
        biomes = biome_places(origins)
        path, count, groups = make_enemies(normal, bosses, origins, dungeons, biomes)
        print("enemies %d appearances in %d groups -> %s" % (count, groups, path))
    if "effects" not in wanted and "terrain" not in wanted:
        return
    config_file = config_binary_path()
    if not config_file:
        print("effects and terrain skipped: configBinary not found (Server\\data or the game folder)")
        return
    if "effects" in wanted:
        effects = read_stateful_effects(config_file)
        path, count, rows = make_effects(effects)
        print("effects %d looks, %d rows, from %s -> %s" % (count, rows, config_file, path))
    if "terrain" in wanted:
        territories = read_territories(_config_files(config_file), ground_names())
        path, count, rows = make_terrain(territories)
        print("terrain %d territories, %d rows, from %s -> %s" % (count, rows, config_file, path))


if __name__ == "__main__":
    main()
