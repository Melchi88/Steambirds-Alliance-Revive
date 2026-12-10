# Enemy AI and Formation editors: UX redesign (07/12/2026)

**Status: built (Phase 2, 08/12/2026), in launcher 0.14.0. Sections 3 to 9 are the proposal as approved; section 2 has the
screens before and after, section 10 the controls and files as they were built, and section 11 the decisions and the one
change of design made while building. `docs/enemy-ai.md` and `Launcher\README.md` describe the tabs as they are now.**

The Enemy AI tab and its sister tab Formation grew one feature at a time. Everything works; this redesign only changes
organization, usability and look. Hard limits:

- No function disappears. Every item of the inventory (section 3) has a destination, and Phase 2 clicks each one in the real
  window.
- No file format changes: the JSON written to `server\ai` (brains, behaviors, formations), `enemies.json`, `world-enemies.json`
  and the maps comes out the same for the same edit.
- `Server\` and `Shared\EnemyAi\` do not change. Everything is in `Launcher\`.
- Themed controls only (`UI\Controls`, `Ui.*`), light and dark themes, every text through `L.T` / `L.F`, tabs found by key,
  one topic per file.

Screenshots of the current state were taken on a scratch copy of the launcher (apphost from the scratchpad, `--data` with the
repository's `Server\ai` and `Server\maps`), in the dark and light themes, maximized on a 1920x1080 screen and with the window
at 1366x768. They are in `docs/images/enemy-ai-ux/before/`, and the same screens after the redesign in
`docs/images/enemy-ai-ux/after/` (section 2).

---

## 1. How to read this document

- Section 2: the screens before and after.
- Section 3: the inventory. One row per control, field group, menu item, key and mouse action, with what it does, its
  **scope**, where it is now, how often it is used, flags, and **its new place**.
- Section 4: what the audit found (duplicates, misplaced items, inconsistent names, layout problems, bugs).
- Sections 5 and 6: the new information architecture and the ASCII wireframes.
- Sections 7 to 10: shortcuts, names, visual rules, new controls and files.
- Section 11: decisions only you can take. Section 12: the Phase 2 stages.

Scope codes used in the tables:

| Code | Scope |
|---|---|
| File | the open file as a file (save, rename, move, export...) |
| AI | the whole AI (top level of the brain file, every state) |
| State | the selected state |
| Trans | the selected transition (and its conditions) |
| Beh | a behavior (embedded in the AI or a file of `behaviors\`) |
| Unit | which unit the simulator flies, and which AI that unit runs (map type, biome, `enemies.json`) |
| Sim | the simulation only: never written to a file |
| View | how the screen shows things (filters, zoom, panels) |
| Fm / Mem / Link / Pt | the formation file / a member / a link / a point |

Frequency: **H** every session, many times; **M** some sessions; **L** rare.

Destination codes (section 5 explains each area):

| Code | Area of the new layout |
|---|---|
| MENU | menu bar (File, Edit, Unit, State, Simulator, View, Help) |
| CTX | context bar under the menu (unit, AI, file, status chips, Save) |
| NOTE | notice strip under the context bar (only when there is something to say) |
| UNITS | left panel, *Units* tab |
| TYPES | left panel, *Enemy types* tab |
| WHOLE | editor, *Whole AI* page (sections *About*, *The unit*, *When it dies*) |
| LIST / GRAPH | editor, *States* page, the states pane in List or Graph view |
| S:State, S:Behavior, S:Movement, S:Weapons, S:Summons, S:Look, S:Shield, S:Transitions | editor, *States* page, the sections of the selected state |
| BOTTOM:Problems / Log / Routes | bottom panel tabs |
| BAR | simulator toolbar, first row (transport, unit actions, layers, help) |
| POP:Player / POP:Unit / POP:Type | simulator toolbar, the three drop-down panels |
| CANVAS | the simulator canvas (mouse, HUD, status strip) |
| CHIP-MENU | right-click menu of the file chip in the context bar |
| F-FILES, F-LEADER, F-MEMBERS, F-LINKS, F-POINTS, F-PHASES | Formation: file panel and its tabs |

---

## 2. The screens, before and after

The *before* screens are the launcher of 07/12/2026; the *after* screens are the same unit and AI (the Ambassador of the Imperial
Palace, `brains\world\ambassador.json`) and the same formation (`ambassador_body`) on 08/12/2026.

The screenshots are not in the repository: they show the game's own unit pictures (game art, not ours), so they stay on the
maintainer's PC in `docs/images/enemy-ai-ux/`, which git ignores. The links below only open there.

| Screen | Before | After |
|---|---|---|
| Unit with no AI (dark, 1920) | ![](images/enemy-ai-ux/before/ai-noai-dark-1920.png) | ![](images/enemy-ai-ux/after/ai-noai-dark-1920.png) |
| AI open, a state (dark, 1920) | ![](images/enemy-ai-ux/before/ai-state-dark-1920.png) | ![](images/enemy-ai-ux/after/ai-state-dark-1920.png) |
| Transitions (dark, 1920) | ![](images/enemy-ai-ux/before/ai-transitions-dark-1920.png) | ![](images/enemy-ai-ux/after/ai-transitions-dark-1920.png) |
| Summons; before, with *Look and weapons* inside (dark, 1920) | ![](images/enemy-ai-ux/before/ai-summons-dark-1920.png) | ![](images/enemy-ai-ux/after/ai-summons-dark-1920.png) |
| Graph (dark, 1920); before, the route box is white in the dark theme | ![](images/enemy-ai-ux/before/ai-graph-dark-1920.png) | ![](images/enemy-ai-ux/after/ai-graph-dark-1920.png) |
| *Life and death* tab, now the *Whole AI* page (dark, 1920) | ![](images/enemy-ai-ux/before/ai-life-dark-1920.png) | ![](images/enemy-ai-ux/after/ai-wholeai-dark-1920.png) |
| Behaviors: the *New behavior...* window, now a behavior file open in the editor (dark) | ![](images/enemy-ai-ux/before/ai-behaviorwindow-dark.png) | ![](images/enemy-ai-ux/after/ai-behaviorfile-dark-1920.png) |
| Enemy types: a window that ignored the dark theme, now a tab of the left panel (dark) | ![](images/enemy-ai-ux/before/ai-enemytypes-dark.png) | ![](images/enemy-ai-ux/after/ai-enemytypes-dark-1920.png) |
| The AI picker of the context bar (dark, 1920; new) | | ![](images/enemy-ai-ux/after/ai-picker-dark-1920.png) |
| AI open (dark, 1366x768); before, the simulator bar took six rows | ![](images/enemy-ai-ux/before/ai-state-dark-1366.png) | ![](images/enemy-ai-ux/after/ai-state-dark-1366.png) |
| Transitions (dark, 1366x768); before, the condition form was below the fold | ![](images/enemy-ai-ux/before/ai-transitions-dark-1366.png) | ![](images/enemy-ai-ux/after/ai-transitions-dark-1366.png) |
| AI open (light, 1920) | ![](images/enemy-ai-ux/before/ai-state-light-1920.png) | ![](images/enemy-ai-ux/after/ai-state-light-1920.png) |
| Graph (light, 1920) | ![](images/enemy-ai-ux/before/ai-graph-light-1920.png) | ![](images/enemy-ai-ux/after/ai-graph-light-1920.png) |
| AI open (light, 1366x768) | ![](images/enemy-ai-ux/before/ai-state-light-1366.png) | ![](images/enemy-ai-ux/after/ai-state-light-1366.png) |
| Transitions (light, 1366x768) | ![](images/enemy-ai-ux/before/ai-transitions-light-1366.png) | ![](images/enemy-ai-ux/after/ai-transitions-light-1366.png) |
| Formation, *Members* (dark, 1920) | ![](images/enemy-ai-ux/before/formation-members-dark-1920.png) | ![](images/enemy-ai-ux/after/formation-members-dark-1920.png) |
| Formation, *Phase summons* (dark, 1920); now a read-only list with *Edit in Enemy AI* | ![](images/enemy-ai-ux/before/formation-phasesummons-dark-1920.png) | ![](images/enemy-ai-ux/after/formation-phasesummons-dark-1920.png) |
| Formation, *Phase summons* (dark, 1366x768) | ![](images/enemy-ai-ux/before/formation-phasesummons-dark-1366.png) | ![](images/enemy-ai-ux/after/formation-phasesummons-dark-1366.png) |
| Formation, *Members* (light, 1920) | ![](images/enemy-ai-ux/before/formation-members-light-1920.png) | ![](images/enemy-ai-ux/after/formation-members-light-1920.png) |
| Formation, *Members* (light, 1366x768) | ![](images/enemy-ai-ux/before/formation-members-light-1366.png) | ![](images/enemy-ai-ux/after/formation-members-light-1366.png) |

What the *before* screens showed at a glance:

- **1920x1080**: the top bar has six buttons, a file label and a sentence of up to two lines. The middle column uses about a
  third of its height: the states list shows five rows, the *State* form is a fixed 150 px box with its own scroll bar (the
  *Icon over the head* field is hidden below it), and everything under that is empty space down to the problems box. The
  simulator bar is four rows of 22 controls.
- **1366x768**: the simulator bar wraps into six rows (about 250 px), the canvas is left with about 190 px, the HUD, the
  "ways out" legend and the gun list overlap, and the mouse legend is cut ("Right dr..."). In *Transitions*, the condition form
  is below the fold of a scrolling page inside a tab inside a tab.
- **Light theme**: the layout is the same and the colors follow, except the *Enemy types* window (always light) and the low
  contrast of the orange "ways out" text on the light canvas.

What the *after* screens show: one menu bar and one context bar instead of the top bar, the banner and the file label; the
simulator bar is two rows at 1920 and at 1366, so the canvas keeps most of the column; the state is one page of folding sections
that scrolls as one (no box with its own scroll bar); the condition form of a transition is in view at 1366; the left panel has
the units and the enemy types; the problems, the log and the routes share the bottom panel; and both themes draw every part,
the enemy types and the graph's route box included. The 1366 screens were checked in Portuguese too (a longer translation):
nothing is cut.

---

## 3. Inventory

Every row ends with its new place. "Dup" marks a function that exists in more than one button; "Misplaced" marks something
in an area of another scope; "Bug" marks a defect found while auditing (listed again in section 4).

### 3.1 Enemy AI: menus and keys (`AiTab.BuildMenu`, `ProcessCmdKey`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| A1 | File > New AI (Ctrl+N) | asks a name, makes an AI made for the unit in its folder (saved at once) and loads it | File | menu | M | | MENU File; empty state button *New AI for <unit>*; Ctrl+N |
| A2 | File > New behavior | asks a name, makes a behavior file (saved at once) and opens it in the middle | File | menu | L | the only way to open a behavior file; it cannot be reopened later | MENU File > *New behavior file...* |
| A3 | File > Save (Ctrl+S) | writes the open file; enabled while it has changes | File | menu only, no button | H | no visible button | CTX **Save** (the primary action); MENU; Ctrl+S |
| A4 | File > Save as... | saves under a new name (a generic AI becomes an AI made for the unit) | File | menu | L | | MENU File; CHIP-MENU |
| A5 | File > Save all (Ctrl+Shift+S) | writes every changed file | File | menu | M | | MENU File; Ctrl+Shift+S |
| A6 | File > Revert | drops the changes of the open file | File | menu | M | | MENU File; CHIP-MENU |
| A7 | File > Import... | adds a shared package (brains + behaviors) to the folder, never overwriting | File | menu | L | | MENU File |
| A8 | File > Export... | writes one file with the AI and its behaviors | File | menu | L | | MENU File; CHIP-MENU |
| A9 | File > Open folder | opens `server\ai` | File | menu | L | | MENU File |
| A10 | File > Reload | reads the folder again (unsaved files kept) | File | menu | L | | MENU File |
| A11 | File > Enemy types... | opens the *Enemy types* window (`enemies.json`) | Unit | menu, separate window | L | Misplaced (a window, not themed) | TYPES tab of the left panel; MENU View > *Enemy types* switches to it |
| A12 | Edit > Duplicate | copies the open file with a new id (made for the unit) | File | menu | L | | MENU Edit; CHIP-MENU |
| A13 | Edit > Rename... | renames the file and every reference (`AiReferences`) | File | menu + button B4 + F2 | L | Dup (3 places) | MENU Edit; F2; CHIP-MENU; the pencil icon of the file chip (the one button) |
| A14 | Edit > Move to folder... | moves an AI to `generic`, `world` or `dungeons/<name>` | File | menu | L | | MENU Edit; CHIP-MENU |
| A15 | Edit > Delete | sends the file to `server\_backup` | File | menu | L | | MENU Edit (last, red); CHIP-MENU (last, red) |
| A16 | Help > Help topics... (F1) and one item per topic | opens `HelpWindow` on a topic | View | menu | M | | MENU Help; F1; each area's **?** opens its topic |
| A17 | Ctrl+S, Ctrl+Shift+S, Ctrl+N, F2, F1 | the shortcuts above | | `ProcessCmdKey` | | | kept (section 7 adds the new ones) |

### 3.2 Enemy AI: top bar (`AiTab` constructor, `UpdateBanner`, `UpdateButtons`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| B1 | **AI** box | lists the AIs that fit the unit (the unit's own marked, then made for it, then generic; an open AI not made for it shows as such); picking loads it on the unit, or sets it on the map type / biome enemy when the tab was opened from there | Unit | top bar | H | | CTX **AI picker** (same list, same rules) |
| B2 | Load another AI... | a menu of every AI by folder, plus *A file on this computer...* | Unit | top bar button | M | | CTX AI picker, bottom entries *Other AIs* (by folder) and *A file on this computer...*; MENU Unit |
| B3 | Set as the default AI for this unit | writes the AI as the unit's own (map type, biome of `world-enemies.json`, or `enemies.json`; a generic AI becomes a copy made for the unit) | Unit | top bar, the widest button | L | Misplaced (rare action, most visible place) | MENU Unit; CTX AI picker (last entry) |
| B4 | Rename... | same as A13 | File | top bar | L | Dup | removed as a separate button (see A13) |
| B5 | Copy id | copies the id of the open file | File | top bar | M | | MENU Edit > *Copy id* (Ctrl+Shift+C); CHIP-MENU |
| B6 | Back to the unit's AI | shown while a file is loaded only to test; asks about unsaved changes | Unit | top bar | M | | CTX status chip *Loaded to test*, link *Back to the unit's AI*; MENU Unit |
| B7 | File label "File: brains\world\x.json" | which file is open | File | top bar | H | | CTX file chip (path, tooltip with the full path, right click = CHIP-MENU) |
| B8 | Banner (one of 8 sentences, colored) | which file runs on the unit: its own (green), loaded to test (yellow), a generic AI whose edits went to a copy (yellow), a missing file (red), a built-in behavior, no AI, a plain unit; plus the "formation is off now" note | Unit | free text line, up to 2 lines | H | the long sentence is the only state signal; the HUD repeats it | CTX status chip (short word + color: *Unit's own AI*, *Loaded to test*, *Copy of a generic AI*, *Missing file*, *Built-in behavior*, *No AI*); the full sentence in the chip's tooltip; the formation note and the generic-copy note in NOTE |

### 3.3 Enemy AI: units panel (`AiTab`, `AiUnitList`, `AssetBrowser`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| C1 | Armed units only | rebuilds the list without the units that have no guns | View | checkbox over the list | L | overlaps C4 (*Armed units* kind) | UNITS: an entry *Any armed unit* of the kind filter (C4), so one control filters by kind; same result as the checkbox |
| C2 | Filter box | filters by name, in-game name, AI or folder | View | browser top row | H | | UNITS (kept) |
| C3 | + / - (and Ctrl+wheel) | size of the tiles, down to a plain list | View | browser top row | L | | UNITS (kept, icon buttons) |
| C4 | Kind filter (Any kind, Bosses, Armed units, Walls and scenery, Unarmed units) | filters by kind | View | browser top row | M | | UNITS (kept, gains *Any armed unit*) |
| C5 | Folder drop-down (dungeons, biomes, Generic, All game units, Unassigned) | picks the folder listed | View | over the list | M | while the filter is typed it still says e.g. "tutorial (11)" although the list shows other folders | UNITS (kept; the browser is shared with the other editors, so only its place changes) |
| C6 | Unit list (groups by kind, picture, file name, game name, AI; green = own AI, other color = no AI file) | picks the unit the simulator flies and whose AI opens | Unit | left column | H | | UNITS (kept) |
| C7 | Footer: color legend and the details of the unit under the mouse | explains the colors; shows origin, game name, game unit, AI | View | bottom of the column | M | the legend takes two lines forever | UNITS footer keeps the details; the color legend goes to the panel's **?** |
| C8 | "map type:" / "world enemy:" entries | the type the map editor or the open-world list sent | Unit | top of the list | M | | UNITS (kept); CTX shows *From the map editor* / *From the open world* |
| C9 | Left / middle splitter | width of the units column (placed once from the first width, not remembered) | View | splitter | M | not remembered | UNITS panel collapsible to a rail (Ctrl+B), width remembered (decision 3) |

### 3.4 Enemy AI: editor tabs and whole-AI fields (`AiBrainEditor`, `AiFields.BrainInfo`, `UnitOfTheAi`, `DeathSummon`, `SummonsOfTheAi`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| D1 | Tab *States and transitions* | the states list and the five state sub-tabs | State | 1st tab | H | | editor page *States*, List view |
| D2 | Tab *Graph* | another view of the same states | State | 2nd tab, same level as *Info* | M | Misplaced (a view at the level of whole-AI data) | editor page *States*, Graph view (List / Graph switch) |
| D3 | Tab *Life and death* | whole-AI fields (see D7 to D9) | AI | 3rd tab | M | split from *Info* | editor page *Whole AI*, sections *The unit* and *When it dies* |
| D4 | Tab *Info* | whole-AI fields (see D5) | AI | 4th tab | L | split from *Life and death* | editor page *Whole AI*, section *About* |
| D5 | Author, Description, Made for (units), First state | who made it, what it does, which game units it is offered to, the state it starts in | AI | *Info* | L | | WHOLE *About* (the file chip of CTX shows the file; *First state* also as *Set as first state* in the states list's right-click menu and the State menu) |
| D6 | Note on top of *Life and death* | explains that these fields win over the unit type's | AI | *Life and death* | | | WHOLE: the **?** of the page |
| D7 | Delay of the first shot (s), Lives only (s), Does not count to clear the room | the unit as a whole | AI | *Life and death* > *The unit* | L | | WHOLE *The unit* |
| D8 | When it dies: list of lines (Add, Duplicate, Delete, up, down) and the line form (Unit, AI, Place, Summon distance, Summon angle, Amount) with its note | units left where this one dies | AI | *Life and death* | L | | WHOLE *When it dies* |
| D9 | Kill all summons when the leader dies, Summons die after (s) | what happens to the summons when the unit dies | AI | *Life and death* (moved there on 07/12 from *Summons*) | L | | WHOLE *When it dies* |

### 3.5 Enemy AI: states list (`ListEditor` bound to `states`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| E1 | States list (name, behavior, +summons, +shield, number of transitions) | selects the state the sub-tabs edit | State | 112 px box, about five rows | H | too short; no mark for the first state or the running one | LIST: taller (resizable split), rows mark the first state and the state the simulator runs |
| E2 | Add | new state (orbit) with a free name | State | under the list | M | | LIST toolbar; Ctrl+Shift+N; Insert in the list; right-click menu; MENU State |
| E3 | Duplicate | copy with a free name (`_copy`, `_copy_2`...) | State | under the list | M | | LIST toolbar; Ctrl+D in the list; right-click menu; MENU State |
| E4 | Delete | removes the state (transitions to it stay and show as problems) | State | under the list, normal color | M | not red (the Formation lists' Delete is red) | LIST toolbar, red, at the right end; Delete key in the list; right-click menu; MENU State |
| E5 | Up / down | order of the states | State | under the list | L | | LIST toolbar; Alt+Up / Alt+Down in the list; right-click menu |
| E6 | (set the first state) | today only through *Info > First state* | AI | other tab | L | hard to find | right-click menu and MENU State: *Set as first state* (it writes the same `initial` field as D5) |

### 3.6 Enemy AI: state sub-tabs (`AiBrainEditor` *State*, *Behavior values*, *Summons*, *Shield*; `AiFields.State`, `Behavior`, `Summons`, `Shield`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| F1 | State name | renames the state; transitions and the first state follow; a used name is refused | State | *State* | M | | S:State (header of the state); F2 in the states list focuses it |
| F2 | Behavior (file) | the state acts like that behavior (embedded ones first, then files); empty = its own values | State | *State* | M | | S:Behavior, *Acts like* choice |
| F3 | Blows up when it starts | | State | *State* | L | | S:State, *When it starts* |
| F4 | Chat message | | State | *State* | L | | S:State, *When it starts* |
| F5 | Speech (bark key) | | State | *State* | L | | S:State, *When it starts* |
| F6 | Icon over the head (list with pictures) | | State | *State*, below the fold of a 150 px box | L | hidden even at 1920 | S:State, *When it starts* |
| F7 | New behavior... | asks a name, opens the behavior window (F8), the state then uses it | Beh | *State* | L | | S:Behavior (inline, see H1) |
| F8 | Edit behavior... | opens an embedded behavior in its window | Beh | *State* | L | window | S:Behavior: the embedded behavior's values are edited in S:Movement / S:Weapons, no window |
| F9 | Behavior summary text | which behavior the state uses (inside this AI, a file, missing) and its description | Beh | *State* | M | | S:Behavior summary line |
| F10 | *Behavior values* note + Movement fields: Mode, Shape, Speed, Speed when far, Distance, Turn angle, Deviation, Far factor, Lead, Interval, Spin, Face the player, Built-in flight, Speed multiplier, Circle around, Lock to the circle, Face the way it circles, Spin (degrees/s), Top speed, Turn multiplier, Dash angle random, Pause between dashes, Loop the path, Path points | how the state moves (gray when the mode does not read a field) | State / Beh | *Behavior values* | H | gray (unused) own values stay on screen while a behavior is picked: what runs is not shown | S:Movement (the values that run: own, embedded or file; decision 2 and 6) |
| F11 | Weapons: Shoots, Always shoots, Weapons (mounts) checklist with expandable mounts, Fire rate multiplier, Shooting range, Aim lead | which guns fire and how | State / Beh | *Behavior values* | H | | S:Weapons |
| F12 | Contact: Explodes within | kamikaze radius | State / Beh | *Behavior values* | L | | S:Weapons, sub-heading *Contact* |
| F13 | *Summons* note + Unit (picker), AI, Role, Place (with texts), Summon distance, Summon angle, Amount each time, Summon when, Again every (s), At most alive | the single summon line of the state (`summon*` fields) | State | *Summons* | M | edits only the single fields; a state's `summons` list is edited in Formation (F-PHASES); see section 4 | S:Summons (decision 1) |
| F14 | *Look and weapons*: Visual effect from here on (picture picker), Homing bullets | the look and homing from this state on | State | inside *Summons* | L | Misplaced | S:Look |
| F15 | *Shield* note + Shield, Shield lasts (s), Shield look (picture picker) | the state's shield | State | *Shield* | M | | S:Shield |

### 3.7 Enemy AI: transitions and conditions (`TransitionsPage`, `AiFields.Transition`, `Condition`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| G1 | Note "Checked in order, every moment..." | | State | *Transitions* | | | S:Transitions, section subtitle |
| G2 | Transitions list ("→ intro when ...") + Add, Duplicate, Delete, up, down | the ways out of the state, in order | State | 96 px box | H | | S:Transitions list (toolbar, Delete red at the right, Delete key) |
| G3 | Go to state | target of the selected transition | Trans | 34 px row with a stray scroll bar | H | stray scroll bar | S:Transitions, card of the selected transition |
| G4 | Conditions list + Add, Duplicate, Delete, up, down | the conditions, all must be true | Trans | 96 px box | H | | S:Transitions card, *When all of these are true* |
| G5 | Condition form: Condition, Value, Up to (random), Not (the opposite), Count only this unit, Count only this role | one condition | Trans | 130 px box with its own scroll | H | the Condition box shows the raw id (`playerWithin`) while the list shows the label (*Player closer than 40*) | S:Transitions card (the box shows the label, as the list does; the stored value stays the id) |
| G6 | Condition help text | what the selected condition means | Trans | under the form | M | | S:Transitions card, info line |

### 3.8 Enemy AI: behaviors (`AiBehaviorWindow`, `AiBehaviorEditor`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| H1 | Behavior window, new: note, *Behavior* / *Info* tabs, *Use in this AI only*, *Save in the behaviors folder*, *Cancel* | makes a behavior for the state, embedded or as a file | Beh | modal window | L | window (against the rule) | S:Behavior: *New behavior...* asks the name (the prompt keeps its Cancel), the behavior is made inside the AI and selected; *Move to the behaviors folder* makes it a file (same two results, no window) |
| H2 | Behavior window, existing: *Close*, *Move to the behaviors folder* | edits an embedded behavior; moves it to a file (every state of the AI that used it follows) | Beh | modal window | L | window | S:Behavior *Move to the behaviors folder*; the values in S:Movement / S:Weapons |
| H3 | Behavior file editor (middle column): mode help, the values, *Used by: ...*; *Info* tab (Author, Description) | edits a behavior file | Beh | middle column, only right after *New behavior* | L | cannot be reopened | editor in *behavior file* mode: sections Movement, Weapons, Contact and an *About* page (Author, Description, Used by); opened from S:Behavior (*Open the file*) and from the AI picker's *Other AIs > behaviors* (decision 2) |

### 3.9 Enemy AI: graph view (`AiGraphView`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| I1 | Fit view, Arrange automatically | | View / AI (arrange writes `graphX` / `graphY`) | graph toolbar | M | | GRAPH toolbar |
| I2 | Help line (click, drag, right drag, wheel, violet) | | View | under the toolbar | | | GRAPH **?** |
| I3 | Canvas: click selects (and selects in the list), drag moves a state (saved), right drag pans, wheel zooms; first state yellow, running violet, ways out green, ways in blue | | State / View | canvas | M | | GRAPH canvas (kept) |
| I4 | Route box: what it takes to leave the selected state to each other state, and to arrive at it | | State | text box under the graph (white in the dark theme) | M | not themed | BOTTOM:Routes (available in List view too) |

### 3.10 Enemy AI: problems (`AiTab.ShowProblems`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| J1 | Problems box ("No problems found." / "ERROR: where - text" / "warning: ...") | the same checks as the server | AI | read-only text at the bottom of the middle | H | not clickable, no count anywhere else | BOTTOM:Problems (a list: severity, place, text; double-click or Enter goes to the state, the transition or the section); CTX problems chip with the count (click opens the tab); F8 next problem |

### 3.11 Enemy AI: simulator (`AiSimView`, `AiSimOverlay`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| K1 | Pause / Play | | Sim | bar | H | | BAR transport (icon, F5; Space with the canvas focused) |
| K2 | Restart | starts again from the first state | Sim | bar | H | Formation calls it *Reset* | BAR transport (Ctrl+R) |
| K3 | Speed (0.25x to 4x) | | Sim | bar | M | | BAR transport |
| K4 | Player (Follows my clicks, Flies in a circle, Stands still) | how the test plane moves | Sim | bar | M | | POP:Player *Moves* (renamed *Goes where I click*, the Formation's words) |
| K5 | Plane (picture picker) | the picture of the test plane | Sim | bar | L | | POP:Player |
| K6 | speed | test plane speed (gray when it stands still) | Sim | bar | L | | POP:Player |
| K7 | circle | circle radius (gray unless it circles) | Sim | bar | L | | POP:Player |
| K8 | Player in sight | off = no player (tests "player gone") | Sim | bar | M | | POP:Player; the button's summary says *Player: gone* while off |
| K9 | Health lost %/s | | Sim | bar | M | | POP:Unit |
| K10 | Hit -25% | | Sim | bar | H | | BAR unit actions |
| K11 | Heal | | Sim | bar | H | | BAR unit actions |
| K12 | Destroy summons | | Sim | bar | M | | BAR unit actions |
| K13 | Right click takes % | | Sim | bar | L | | POP:Unit |
| K14 | Leader (Runs its AI, Goes where I Ctrl+click, Stands still, Taken away; gray without a leader) | the open-world group leader of the unit | Sim | bar | L | same word as the Formation leader, another meaning | POP:Unit as *Group leader* (hidden when the unit has none) |
| K15 | Comes back after dying | | Sim | bar | M | | POP:Unit |
| K16 | Speed x, Turn x, Fire x, Aim lead, Free aim | values of the unit **type** (loaded from it, tried here, never written) | Sim (type values) | bar, among the simulation controls | L | nothing says they are type values | POP:Type *Unit type values (this test only)*, with a line that says where they live (map type / `enemies.json`) |
| K17 | Show ways out of the state | overlay of the transitions of the current state | View | bar | M | | BAR layers (toggle icon) |
| K18 | Show weapon range | overlay of the reach and arc of the guns | View | bar | M | | BAR layers (toggle icon) |
| K19 | Canvas mouse: left click / drag sends the player (switches to click mode), Ctrl+click / drag sends the group leader, right click hits the unit under the mouse, right drag pans, wheel zooms | | Sim / View | canvas | H | | CANVAS (kept); legend in the BAR **?** |
| K20 | HUD: Unit, AI (own / loaded to test), State and time, behavior, shield / summons / effect / homing, leader line, gun list (color, *off in this state*, reach) | | Sim | canvas top left | H | the Unit and AI lines repeat the banner; overlaps at 1366 | CANVAS HUD without the Unit and AI lines (CTX shows them); state, extras, group leader and guns kept |
| K21 | Mouse legend line | | View | canvas bottom, cut at 1366 | | | BAR **?** |
| K22 | "Ways out of this state" legend | | Sim | canvas bottom left | M | overlaps the HUD at 1366 | CANVAS, bottom left above the status strip; never under the HUD |
| K23 | Status line: state, health, shots, hits on the player, distance, summons alive, SHIELD | | Sim | under the canvas | M | | CANVAS status strip (kept) |
| K24 | Event log | state changes, summons, shields, deaths | Sim | 96 px box under the canvas | M | | BOTTOM:Log |
| K25 | "This unit has no AI file..." on the canvas; status "Select an AI..." | | Sim | canvas | | the bar stays fully enabled with nothing to run | CANVAS (kept); BAR transport and unit actions gray while nothing runs |

### 3.12 Enemy AI: enemy types window (`EnemyTypesForm`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| L1 | List of the types of `enemies.json` | | Unit | window | L | window, not themed | TYPES list; picking a type also puts it in the simulator, like its *Generic* entry in UNITS |
| L2 | Id, Name, Template, AI, Death unit, Boss, note | edits one type (`/enemy` id, its AI, its death unit) | Unit | window | L | plain WinForms combo and checkbox, labels not aligned | TYPES form (themed fields, the same label grid) |
| L3 | Save, New, Delete, Close | | Unit | window buttons (Save and Close both yellow) | L | two primary buttons | TYPES toolbar: *Save* primary, *New*, *Delete* red at the right; no *Close* (it is a tab) |

### 3.13 Enemy AI: what other screens rely on (must keep working)

| ID | Item | What it does | Now | New place |
|---|---|---|---|---|
| M1 | `AiTab.OpenType` (map editor *Load unit in the AI editor*, Server > Open world > Enemies of each biome *Load unit in the AI editor*, through `EnemyAiEditors.Current.Edit`) | puts that type in the list and opens its AI | | kept; CTX shows *From the map editor* / *From the open world* |
| M2 | `AiTab.OpenBrain` (`context.OpenAiTab`: Formation *Open in Enemy AI* on the leader, a member, a phase summon) | opens that AI | | kept |
| M3 | `FollowOnMap` and `followNote` | a pick in the AI picker sets the AI on the map type or biome enemy; a formation turned off is reported | banner | kept; the note in NOTE |
| M4 | Generic AIs protected, edits diverted to "new <unit> AI" | | banner | kept; CTX chip *Copy of <generic>, not saved*, sentence in NOTE until saved |
| M5 | `ConfirmDiscard` (ask to save on close), unsaved files kept across a language change | | | kept |
| M6 | Rename keeps references (`AiReferences`) | | | kept |
| M7 | Editing does not restart the simulation (`ReplaceBrain`) | | | kept |
| M8 | Map editor checks of AI ids (`AiEditorBridge.Validate`) | | | kept |

### 3.14 Formation: menus, keys, file list (`FormationTab.BuildMenu`, `ShowFileMenu`, `ProcessCmdKey`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| N1 | File > New (Ctrl+N) | new formation in `generic`, saved | File | menu, list menu | M | | MENU File; list right-click; Ctrl+N |
| N2 | File > Save (Ctrl+S) | writes the formation, moves it to the leader's folder | File | menu, list menu | H | no button | CTX **Save**; MENU; list right-click; Ctrl+S |
| N3 | File > Reload | drops unsaved changes and reads the folder | File | menu, list menu | L | | MENU File; list right-click |
| N4 | Edit > Duplicate | | File | menu, list menu | L | | MENU Edit; list right-click |
| N5 | Edit > Rename (F2 in the list, double-click a file, *Rename...* button of the Formation page) | renames and updates every reference | File | 4 places | L | Dup; *Rename* without "..." | MENU Edit *Rename...*; F2; double-click; list right-click; the pencil of the file chip (the one button) |
| N6 | Edit > Delete | moves the file to the backup folder, asks first | File | menu, list menu | L | | MENU Edit (last, red); list right-click |
| N7 | Help topics and F1 | | View | menu | M | | MENU Help; F1 |
| N8 | File tree (generic, world by biome, dungeons; `*` before an unsaved file) | | File | left column | H | at 1366 the tree scrolls sideways | F-FILES (collapsible, width remembered) |
| N9 | Status line under the tree (count, first problem, "Phase summons are not saved yet", "Saved the summons of ...") | | File | under the tree | M | | CTX problems chip and NOTE |

### 3.15 Formation: tabs (`FormationTab.Build*Page`, `MemberEditor`, `LinkEditor`, `PointEditor`, `SummonEditor`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| O1 | Short note on top of every tab | | | each tab | | takes 2 to 3 lines on every tab | the tab's **?** (one short line stays where a rule is not obvious) |
| O2 | File name (read-only) + *Rename...* | | File | *Formation* | L | Dup (N5) | CTX file chip |
| O3 | Description | | Fm | *Formation* | L | | F-LEADER, section *About* |
| O4 | Spacing (gray until a member uses chain) | | Fm | *Formation* | L | | F-LEADER, section *Formation* |
| O5 | Leader unit (picker) | | Fm | *Formation* | M | | F-LEADER, section *Leader* |
| O6 | Leader AI + *Open in Enemy AI* | | Fm | *Formation* | M | | F-LEADER, section *Leader* |
| O7 | Use this formation for the leader unit when its AI is generic | | Fm | *Formation* | L | | F-LEADER, section *Formation* |
| O8 | Members list + *Add*, *Repeat...*, *Delete* (red), *Create AI*; Delete key | | Mem | *Members* | H | | F-MEMBERS toolbar (Delete red at the right end) |
| O9 | Member fields: Id, Unit, AI + *Open in Enemy AI*, Role, Born (+ line), Place (+ line), Count, Distance, x, y, Radius, Spin, Angle, Motion (+ line), Point, Pause (s), Speed, Orbit radius | | Mem | *Members* | H | 18 fields in one column, most gray | F-MEMBERS sections *Piece* (Id, Unit, AI, Role), *Born and place* (Born, Place), *Position* (the fields Place reads), *On the points* (Motion, Point, Pause, Speed, Orbit radius; only for place *points*) |
| O10 | Links list + *Add*, *Delete*; Delete key | | Link | *Links* | M | | F-LINKS |
| O11 | Link fields: Rule (+ line), Shielded pieces, Holds while (+ line), Waits for, Shield look (picker + line), Piece that dies, Role, Health %, Target, Heal %; member ids line | | Link | *Links* | M | | F-LINKS (fields the rule does not read: gray, as today) |
| O12 | Points list + *Add*, *Delete*; Count, Radius, *Make polygon*; Delete key | | Pt | *Points* | M | | F-POINTS; the polygon maker in a collapsible section *Make a polygon* |
| O13 | Point fields: Point id, x, y | | Pt | *Points* | M | | F-POINTS |
| O14 | *Phase summons*: State of the leader AI, lines list, *Add*, *Delete*, *Save summons to the AI*, line fields (Unit, AI + *Open in Enemy AI*, Role, Place (+ line), Count, Summon when, Again every (s), At most alive, Distance, Angle); Delete key | edits the `summons` list of a state of the **leader's AI** | AI / State | *Phase summons* with its own Save | M | Dup of F13 with other names; its own Save writes another file; Bug (section 4) | decision 1 (recommended: F-PHASES becomes an overview of the leader AI's summon lines per state with *Edit in Enemy AI*; the lines are edited in S:Summons) |

### 3.16 Formation: preview (`FormationTab.BuildPreview`, `FormationCanvas`)

| ID | Item | What it does | Scope | Now | Freq | Flags | New place |
|---|---|---|---|---|---|---|---|
| P1 | Pause / Play | | Sim | preview bar | H | | BAR transport (shared toolbar) |
| P2 | Reset | starts the preview again (health, time, links) | Sim | preview bar | M | Enemy AI says *Restart* | BAR transport *Restart* (Ctrl+R) |
| P3 | Speed | | Sim | preview bar | M | | BAR transport |
| P4 | Leader motion (Flies in a circle, Stands still, Goes where I click) | how the leader moves in the test | Sim | preview bar | M | | POP:Unit *Leader moves* |
| P5 | Right click takes % | | Sim | preview bar | L | | POP:Unit |
| P6 | Health lost %/s | | Sim | preview bar | L | | POP:Unit |
| P7 | Heal | | Sim | preview bar | M | | BAR unit actions |
| P8 | Comes back after dying | | Sim | preview bar | L | | POP:Unit |
| P9 | Edit points on the canvas | turns the canvas into a point editor | Pt | preview bar | M | the help calls it *on the preview* | BAR *Edit* group (toggle), Formation only |
| P10 | Canvas mouse: right click damages a piece; left click sends the leader (click mode); with *Edit points*: left click adds, drag moves, right click removes a point. 0.15.0: wheel zooms, right or middle drag moves the view, *Reset view* on the bar puts it back | | Sim / Pt | canvas | H | | CANVAS (kept); legend in the BAR **?** |
| P11 | Hint line at the bottom of the canvas | | View | canvas | | | BAR **?**; a one-line cue only while *Edit points* is on |

---

## 4. What the audit found

**Duplicates**

1. Rename is a button, a menu item and a key in Enemy AI (A13, B4), and a button, a menu item, a key and a double-click
   in Formation (N5, O2). Copy id, Rename, Set as default and Load another AI all sit in the top bar as buttons of the same
   weight as the AI box.
2. A state's summons have two editors with different data and names: Enemy AI > *Summons* edits the single `summon*` fields
   (F13); Formation > *Phase summons* edits the state's `summons` list (O14), names the same values *Count* / *Distance* /
   *Angle* instead of *Amount each time* / *Summon distance* / *Summon angle*, and has its own Save that writes the AI file.
3. "Armed units only" (C1) and the kind filter's *Armed units* (C4) filter the same list in two controls (they differ only for
   armed bosses).
4. The banner (B8) and the HUD (K20) both say which unit and which AI run.

**Misplaced (scope mixing)**

5. *Graph* (a view of the states) sits at the same level as *Info* and *Life and death* (whole-AI data), and the whole-AI data
   is split between those two tabs (D2 to D4).
6. *Look and weapons* (effect, homing) is inside the *Summons* sub-tab (F14).
7. *Set as the default AI for this unit*, a rare action that writes another file, is the widest button of the top bar (B3).
8. *Speed x / Turn x / Fire x / Aim lead / Free aim* are unit-type values but sit among the simulation controls, with nothing
   saying they are not stored in the AI (K16).
9. *Enemy types* and the behavior editor are separate windows (A11, H1, H2), against "tabs, not windows".

**Layout**

10. The simulator bar is one wrapping row of 22 controls (4 rows at 1920, 6 rows at 1366, about 250 px); at 1366 the HUD, the
    gun list and the "ways out" legend overlap and the mouse line is cut (K20 to K22).
11. Fixed-height boxes inside tabs inside tabs: the *State* form is 150 px with its own scroll bar even at 1920 (F6 is hidden),
    the states list shows five rows, the *Go to state* row has a stray scroll bar, the condition form is 130 px with its own
    scroll; under them the column is empty (E1, F1 to F6, G3, G5).
12. The splitters are placed once from the first window width and not remembered (C9, N8).
13. Empty states are text only (no button to the next step) and the simulator bar stays enabled with nothing to run (K25).
14. Form layouts differ between the tabs: `JsonForm` in Enemy AI and the `FormationFields` grid in Formation (label widths,
    spacing, detail lines); *Delete* is red in Formation lists and normal in the Enemy AI lists.

**Names**

15. *Restart* / *Reset*, *Follows my clicks* / *Goes where I click*, *Rename...* / *Rename*, *Amount each time* / *Count*,
    *Summon distance* / *Distance*, *Summon angle* / *Angle*, *Edit points on the canvas* (button) / *on the preview* (help),
    *Simulator* / *preview* / *canvas*, and *Leader* meaning the open-world group leader in Enemy AI and the formation leader in
    Formation (section 8).
16. The Condition box shows the raw id (`playerWithin`) while the conditions list shows the label (G5).

**Bugs found while auditing** (fixed by the redesign, not by a separate change)

17. Formation > *Phase summons* converts a state's single `summon*` fields into a `summons` list as soon as it shows that state
    (`FormationTab.FillSummons` → `EnsureSummonList`), without marking the AI unsaved. From then on the Enemy AI *Summons*
    sub-tab shows that state with no summon, and the conversion is written the next time the AI is saved for any other edit.
18. A behavior file can only be edited right after *File > New behavior*: once another unit is picked there is no way to open
    it again (H3). The *Behavior values* tab shows the state's own values, grayed, while a behavior is picked, so the values that
    actually run are never on screen (F10).
19. The *Enemy types* window ignores the theme (white list, native combo box and checkbox) and has two primary buttons (L2, L3).
20. The graph's route box is white in the dark theme (I4).
21. Stale help texts: AiHelp *Limits* says summoned units "are only counted in the simulator, not flown" (the simulator flies
    them now, each with its own AI: `SummonResolver`, `AiSimSetups`) and repeats the undo line twice; FormationHelp says *Edit
    points on the preview*.

**Not a duplicate, but confusable**

22. The state shield (S:Shield) and the formation shield link (F-LINKS) are two features: both stay, and each one's help points
    to the other.
23. The AI's own `formation` field (which formation a leader AI brings) has no control anywhere: it is only set by hand. Not a
    function of the UI today, so nothing is lost; adding it is decision 5.

---

## 5. Proposed information architecture

### 5.1 Principles, applied

| Principle | How |
|---|---|
| One place per thing | each function is one button at most; menus, keys and right-click menus repeat it. File actions leave the top bar for the menus and the file chip's right-click menu. |
| Group by scope and task | the editor has two pages, *States* and *Whole AI*; the state's sections sit under the state; everything that only changes the test is in the simulator column, behind its own toolbar, never next to file fields. |
| Clear hierarchy | one primary button per area (Save in the context bar; *New AI for <unit>* in the empty state), secondary buttons quiet, Delete red and last, rare actions in menus. |
| Progressive disclosure | collapsible sections with a one-line summary when closed; fields a mode does not read are hidden in Movement (decision 6) and gray elsewhere, as today. |
| System status always visible | a fixed context bar: unit, origin, AI, file, a status chip (own / loaded to test / copy of a generic AI / missing / none), *Unsaved*, the problems count. |
| Recognition over recall | the same name for the same thing in both tabs (section 8); the mouse legend behind a **?** on the simulator toolbar; summaries on closed sections; the state list marks the first and the running state. |
| Error prevention and recovery | the problems are a clickable list (goes to the state, transition or section); the count is in the context bar; F8 jumps to the next one. |
| Consistency | Enemy AI and Formation use the same simulator toolbar, the same list toolbar, the same section control and the same label grid. |
| Shortcuts | section 7, shown in tooltips and menus. |
| Useful empty states | no unit, unit without AI, AI without states, unreadable file: each says the next step and has its button. |

### 5.2 Layout skeleton (both tabs)

```
+-- menu bar ------------------------------------------------------------------------------------------------+
+-- context bar (fixed, one line at 1920, two at 1366) -------------------------------------------------------+
+-- notice strip (only when something needs saying; dismissable) ---------------------------------------------+
+-- left panel --+-- editor -----------------------------------+-- simulator --------------------------------+
|  collapsible   |  pages + sections                           |  shared toolbar (2 rows at most)            |
|  (Ctrl+B)      |                                             |  canvas with HUD and status strip           |
|                +---------------------------------------------+---------------------------------------------+
|                |  bottom panel: Problems (n) | Log | Routes   (collapsible, Ctrl+J; Formation: Problems only) |
+----------------+-----------------------------------------------------------------------------------------------+
```

- Splitter sizes, the collapsed panels and the open sections are remembered between sessions (decision 3).
- Default widths: left panel 300 at 1920 and 240 at 1366 (collapsible to a 28 px rail); editor 46% and simulator 54% of the
  rest. The editor never goes under 480 px and the simulator under 440 px; below that the left panel collapses first.
- Minimum window of the launcher (1000 x 660): left panel collapsed, simulator toolbar on two rows, bottom panel collapsed.

### 5.3 Context bar (replaces the top bar, the file label and the banner)

```
[unit picture] ufo · Ambassador   World > Imperial Palace     AI [ambassador        v]  (o Unit's own AI)
                                                              brains\world\ambassador.json [pencil]  * Unsaved  ! 1 problem   [ Save ]
```

- **Unit**: picture, file name, in-game name, origin (dungeon, biome, Generic, All game units), plus *From the map editor* or
  *From the open world* when the tab was opened from there (M1).
- **AI picker** (B1, B2, B3, B6): a drop-down button with the current AI. Its list: the AIs that fit (own, made for this unit,
  generic) like today; then *Other AIs* (a sub-menu by folder, behaviors folder included if decision 2 is taken), *A file on
  this computer...*; then *Back to the unit's AI* (while a file is loaded to test) and *Set as the default AI for this unit*.
- **Status chip** (B8): one word and a color; the tooltip has today's full sentence. *Loaded to test* carries the link *Back to
  the unit's AI*.
- **File chip** (B7): path, a pencil icon (Rename..., F2) and a right-click menu (Copy id, Rename..., Duplicate, Move to
  folder..., Save as..., Revert, Export..., Open folder, Delete).
- ***Unsaved*** marker and **problems chip** (J1): the count, colored by the worst severity; a click opens BOTTOM:Problems.
- **Save** (A3): the one primary button of the tab.
- **Notice strip** under the bar for the messages that today extend the banner: a formation turned off by a pick (M3), edits of
  a generic AI going to a new AI (M4), an unreadable file. It stays until it no longer applies or is closed.

### 5.4 Left panel

Two tabs:

- **Units** (C1 to C8): the same unit browser as today (filter, size, kind with the new *Any armed unit*, folder, list,
  details footer); the color legend is behind its **?**.
- **Enemy types** (L1 to L3): the types of `enemies.json`, a list and a form (Id, Name, Template, AI, Death unit, Boss) with
  *Save*, *New* and *Delete*. Picking a type puts it in the simulator, as its *Generic* entry in *Units* does. Decision 4.

### 5.5 Editor: two pages

**States** (default) and **Whole AI**, as a segmented switch at the top of the column (not tabs at the level of the views).

**Whole AI** (D3 to D9), one scrolling page of collapsible sections:

- *About*: Author, Description, Made for (units), First state (and the AI's formation if decision 5 is taken).
- *The unit*: Delay of the first shot, Lives only, Does not count to clear the room.
- *When it dies*: units left on the spot (list and line form), Kill all summons when the leader dies, Summons die after.

**States** (D1, D2, E1 to G6): a vertical split.

- Top: the states pane, with the **List / Graph** switch (Ctrl+G toggles) and the list toolbar (Add, Duplicate, up, down,
  Delete). The list rows show the name, a star on the first state, a "running" mark on the state the simulator is in, the
  move mode and badges (summons, shield, effect), and the number of ways out. In Graph view the pane shows the graph with *Fit
  view* and *Arrange automatically*; clicking a box selects the state below. The split is remembered per view (the graph wants
  more height).
- Bottom: the selected state, as collapsible sections in this order. Each closed section shows a one-line summary.

| Section | Contents | Closed summary example |
|---|---|---|
| **State** | name (header of the section), *When it starts*: Chat message, Speech, Icon over the head, Blows up when it starts; *Becomes another unit* (0.15.0): Becomes, AI of the new unit, Starts in state | `wait · first state · icon Enemy_Exclamation` |
| **Behavior** | *Acts like*: (•) its own values / ( ) a behavior of this AI [v] / ( ) a behavior file [v]; *New behavior...*; *Move to the behaviors folder* (embedded only); *Open the file* (file only, decision 2); the behavior's description and *Used by* | `own values` or `behavior of this AI: dash` |
| **Movement** | the move fields of the values that run (own, embedded or the file) | `hold · speed 0.70` |
| **Weapons** | Shoots, Always shoots, Weapons (mounts), Fire rate multiplier, Shooting range, Aim lead; *Contact*: Explodes within | `shoots · guns #2 · rate x0.88` |
| **Summons** | the state's summon lines (decision 1) | `3 x ambassador_cat around` or `none` |
| **Look** | Visual effect from here on, Homing bullets | `keeps its look` |
| **Shield** | Shield, Shield lasts, Shield look | `on · whole state · no bubble` |
| **Transitions** | the list of ways out (in order) and the card of the selected transition: Go to state, the conditions list, the condition form, the condition help | `2 ways out` |

When a state uses a behavior of this AI, the Movement and Weapons sections edit that behavior (the AI is the file that becomes
unsaved, as with the window today). When it uses a behavior file they show its values: editable (the behavior file becomes
unsaved and Save writes it, with a line *Also used by: ...*) or read-only with *Open the file*, decision 2.

**Behavior file mode** (H3): when a behavior file is open, the editor's pages are **Behavior** (Movement, Weapons, Contact)
and **About** (Author, Description, Used by). The context bar says *Behavior file*, and the AI picker brings the AI back.

**AI without states**: the States page shows "This AI has no states yet" and an *Add the first state* button.

### 5.6 Bottom panel

Tabs **Problems (n)** (J1), **Log** (K24) and **Routes** (I4, for the selected state, in both views). It spans the editor and
the simulator, is collapsed to its tab row by default at 1366, remembers its height, and opens with Ctrl+J or from the problems
chip. Problems: a list with an icon per severity, the place (`state intro`) and the text; double-click, Enter or F8 selects the
state and opens the section the problem is about (a transition to a missing state opens *Transitions* on that transition; a
missing behavior opens *Behavior*). The place is read from `AiProblem.Where` / `Text` in the launcher (`AiProblemLocator`),
so `Shared\EnemyAi` does not change; a problem it cannot place just stays a line.

### 5.7 Simulator toolbar (one component for both tabs)

```
Row 1:  [||] [restart] [1x v] | [-25%] [+ Heal] [x Summons] | [o Ways out] [+ Range] | [Edit points] | [?]
Row 2:  [Player: circle v]   [Tested unit v]   [Unit type values v]
```

- **Transport** (K1 to K3, P1 to P3): Play / Pause, Restart, Speed.
- **Unit actions** (K10 to K12, P7): Hit -25%, Heal, Destroy summons; each tab shows the ones it supports (Formation: Heal).
- **Layers** (K17, K18): toggle icons; Enemy AI only.
- **Edit** (P9): *Edit points on the canvas*; Formation only.
- **?**: the mouse legend of that canvas (K19, K21, P10, P11).
- **Drop-down panels** (row 2), each a themed panel that opens under its button over the canvas (a drop-down, not a window) and
  closes on Esc or a click elsewhere; the button shows a summary of what is set:
  - **Player** (K4 to K8): Moves (Flies in a circle, Goes where I click, Stands still), Speed, Circle, Plane, Player in sight.
    Enemy AI only.
  - **Tested unit** (K9, K13 to K15, P4 to P6, P8): Health lost %/s, Right click takes %, Comes back after dying; Enemy AI adds
    *Group leader*; Formation adds *Leader moves*.
  - **Unit type values** (K16): Speed x, Turn x, Fire x, Aim lead, Free aim, under the line "Values of the unit type (map or
    enemies.json), used only in this test; the AI file does not store them." Enemy AI only.
- Groups never split across rows: at 1920 row 2 fits on row 1; at 1366 it is two rows (about 70 px instead of 250).

The canvas keeps its HUD (state and time, shield / summons / effect / homing, group leader, guns), the "ways out" legend and
the status strip; the Unit and AI lines leave the HUD because the context bar shows them.

### 5.8 Formation tab

- Same skeleton: context bar (formation id with the pencil, folder, leader unit and AI, *Unsaved*, problems chip, **Save**),
  file tree on the left (collapsible), editor tabs in the middle, the shared simulator toolbar and canvas on the right, a bottom
  panel with *Problems* only (what the status line under the tree says today).
- Editor tabs: **Leader and settings** (sections *Leader*: unit, AI, Open in Enemy AI; *Formation*: spacing, use this
  formation when the leader's AI is generic; *About*: description), **Members**, **Links**, **Points**, **Phase summons**.
- Lists use the shared list toolbar: Add (and Repeat..., Create AI for members), Delete red at the right end, Delete key.
- Member fields in sections (*Piece*, *Born and place*, *Position*, *On the points*), and the fields a place does not read
  are hidden or gray like the Movement fields (decision 6).
- *Make a polygon* (Count, Radius, Make polygon) is a collapsible section of *Points*.
- **Phase summons**: decision 1.

---

## 6. Wireframes

Widths are those of a 1920 window unless said. `[v]` is a drop-down, `[x]` a checkbox, `(o)` a radio, `>` / `v` a closed / open
section, `!` the problems chip, `*` unsaved.

### 6.1 Unit without AI

```
File  Edit  Unit  State  Simulator  View  Help
+---------------------------------------------------------------------------------------------------------------------+
| [pic] flamer · Fire Hunter   All game units            AI [ (none)                    v]  ( No AI of its own )        |
+---------------------------------------------------------------------------------------------------------------------+
+- [Units] [Enemy types] ----- << -+------------------------------------------+------------------------------------------+
| [filter.......] [-][+] [kind v]   |                                          | [||][R][1x v]|[-25%][Heal][Summ.]|[o][+]|?|
| [All game units (1641)        v]  |  flamer has no AI of its own             | [Player: circle v][Tested unit v][Type v]|
|  ALL GAME UNITS (1)               |  A plain game unit. Pick an AI to try    |   (all of it gray: nothing to run)       |
|  [pic] flamer   Fire Hunter       |  and edit on it, or make one for it.     |                                          |
|  MECHA HUNTING GROUNDS (1)        |                                          |         .  .  .  grid  .  .  .           |
|  [pic] flamer   Fire Hunter  AI   |  AIs that fit flamer                     |                                          |
|        flamer_ai                  |   > flamer_ai        made for this unit  |   This unit has no AI: nothing to run.   |
|                                   |   > generic_chase    generic             |                                          |
|                                   |   > generic_orbit    generic   ...       |                                          |
|                                   |                                          |                                          |
|                                   |  [ New AI for flamer ]  Ctrl+N (primary) |                                          |
|                                   |  [ Load another AI... ]                  |                                          |
| flamer · in the game: Fire Hunter |                                          |                                          |
+-----------------------------------+------------------------------------------+------------------------------------------+
                                    | Problems (0) | Log | Routes                                            (collapsed) ^ |
```

The "AIs that fit" lines are the entries of the AI picker (B1); clicking one loads it.

### 6.2 AI open: the *Whole AI* page

```
| [pic] ufo · Ambassador   World > Imperial Palace     AI [ambassador         v]  ( Unit's own AI )                  |
|                                                      brains\world\ambassador.json [pencil]   ! 0       [ Save ]   |
+-- Units ... --+-------------------------------------------------------+--------------------- simulator -----------+
|               |  ( States )( Whole AI* )                          [?] |                                            |
|               |  v About                                              |                                            |
|               |     Author        [Steambirds Revive               ]  |                                            |
|               |     Description   [World boss of the Imperial ...  ]  |                                            |
|               |                   [                                ]  |                                            |
|               |     Made for      [ufo                             ]  |                                            |
|               |     First state   [wait                          v ]  |                                            |
|               |  v The unit                                           |                                            |
|               |     Delay of the first shot (s)  [        ]           |                                            |
|               |     Lives only (s)               [  0.00  ]           |                                            |
|               |     [ ] Does not count to clear the room              |                                            |
|               |  v When it dies                                       |                                            |
|               |     Units left on the spot   [+][copy][^][v]  [Delete]|                                            |
|               |     +-------------------------------------------+     |                                            |
|               |     | (none)                                    |     |                                            |
|               |     +-------------------------------------------+     |                                            |
|               |     Unit [.........][...]  AI [          v]           |                                            |
|               |     Place [here      v]  Summon distance [5.0]        |                                            |
|               |     Summon angle [0]     Amount [1]                   |                                            |
|               |     [x] Kill all summons when the leader dies         |                                            |
|               |         Summons die after (s) [0.0]                   |                                            |
```

### 6.3 AI open: a state selected (List view)

```
+-- Units ... --+--------------------------------------------------------+-------------------------------------------+
|               |  ( States* )( Whole AI )                 (List*)(Graph) | [||][R][1x v]|[-25%][Heal][Summons]|[o][+]|?|
|               |  STATES   [+ Add][copy][^][v]                 [Delete]  | [Player: circle v][Tested unit v][Type v]  |
|               |  +----------------------------------------------------+ |                                            |
|               |  | * wait          hold   shield            2 ways out | |  State: intro (2.0 s)                      |
|               |  |   intro  >run   hold   summons shield    1 way out  | |  shield up   summons alive 3/3             |
|               |  |   triangle      path                     2 ways out | |  #2 shockwave1   #0 main (off) ...         |
|               |  |   diplomats     hold   summons shield    1 way out  | |                                            |
|               |  |   diplomats_wait hold  shield            1 way out  | |              (canvas)                      |
|               |  |   ...                                              | |                                            |
|               |  +----------------------------------------------------+ |                                            |
|               |  ====================== (splitter) ==================== |                                            |
|               |  v State        [wait                ]   first state   |                                            |
|               |      When it starts: Chat message  [               ]   |                                            |
|               |                      Speech        [               ]   |                                            |
|               |                      Icon          [(none)        v]   |                                            |
|               |                      [ ] Blows up when it starts       |                                            |
|               |  v Behavior     own values                             |  Ways out: to intro (no) player < 40 ...   |
|               |      Acts like (o) its own values                      |  State intro (2.0s)  health 100%  shots 1  |
|               |                ( ) a behavior of this AI [        v]   +-------------------------------------------+
|               |                ( ) a behavior file       [        v]   |
|               |      [New behavior...]                                 |
|               |  v Movement     hold                                   |
|               |      Mode [hold v]  Speed [0.70]  [x] Face the player  |
|               |      Turn multiplier [1.0]       Show all fields       |
|               |  > Weapons      does not shoot                         |
|               |  > Summons      none                                   |
|               |  > Look         keeps its look                         |
|               |  > Shield       on · whole state · no bubble           |
|               |  > Transitions  2 ways out                             |
+---------------+--------------------------------------------------------+
                | Problems (0) | Log | Routes                                                      (drag to resize) |
```

### 6.4 A transition selected

```
|  v Transitions  2 ways out                       checked in order, the first true one wins  |
|      [+ Add][copy][^][v]                                                       [Delete]     |
|      +--------------------------------------------------------------+                       |
|      | 1  -> intro   Player closer than 40                          |  <- selected          |
|      | 2  -> intro   Was hit in the last 1 s and Has a player       |                       |
|      +--------------------------------------------------------------+                       |
|      +- Transition 1 -----------------------------------------------+                       |
|      |  Go to state  [intro                                     v]  |                       |
|      |  When all of these are true   [+ Add][copy][^][v]  [Delete]  |                       |
|      |  +--------------------------------------------------------+  |                       |
|      |  | Player closer than 40                                  |  |                       |
|      |  +--------------------------------------------------------+  |                       |
|      |  Condition  [Player closer than              v]   (label)  |                       |
|      |  Value      [40.00]   Up to (random) [      ]   [ ] Not     |                       |
|      |  Count only this unit [        ]  this role [        ]      |  (gray unless it is   |
|      |  i  True when a player is closer than this distance (units). |   "Own summons ...")  |
|      +--------------------------------------------------------------+                       |
```

The card grows with its content (no fixed heights, no inner scroll bars); the page scrolls as one.

### 6.5 Behaviors

A state that uses a behavior of the AI:

```
|  v Behavior     behavior of this AI: dash                                                   |
|      Acts like ( ) its own values                                                         |
|                (o) a behavior of this AI [dash                      v]                     |
|                ( ) a behavior file       [                          v]                     |
|      [New behavior...]  [Move to the behaviors folder]                                     |
|      Also used by the states: triangle, triangle_late                                      |
|  v Movement     zigzag · speed 1.20        (these values are "dash", inside this AI)        |
|      ...                                                                                   |
```

A behavior file open in the editor (decision 2):

```
| [pic] ufo · Ambassador        Behavior file  behaviors\kite.json [pencil]   used by 3 AIs   * Unsaved   [ Save ]  |
|                                                                        [ <- Back to ambassador ]                   |
+---------------+--------------------------------------------------------+-------------------------------------------+
|               |  ( Behavior* )( About )                                 |  (simulates it as a one-state AI)        |
|               |  v Movement   orbit · speed 0.70                        |                                           |
|               |  v Weapons    shoots · all guns                         |                                           |
|               |  > Contact    never explodes                            |                                           |
```

### 6.6 Graph view

```
|  ( States* )( Whole AI )                                   (List)(Graph*)      |
|  [Fit view] [Arrange automatically]                                       [?]  |
|  +--------------------------------------------------------------------------+  |
|  |  [wait]--->[intro >run]--->[triangle]            [final_return]          |  |
|  |               \                \                      |                   |  |
|  |          [diplomats_wait]<-[diplomats]  [diplomats_forced]<-[triangle_late]|  |
|  +--------------------------------------------------------------------------+  |
|  ======================== (splitter, remembered for the graph) =============== |
|  v State  [wait]   first state ... (the same sections as in List view)         |
```

What it takes to leave and to reach the selected state is in *Routes* of the bottom panel.

### 6.7 Simulator toolbar and its drop-down panels

```
+-- simulator (566 px wide at 1366) ------------------------------------+
| [||] [R] [1x v] | [-25%] [+ Heal] [x Summons] | [o] [+] | [?]          |
| [Player: circle v]  [Tested unit v]  [Unit type values v]             |
| +- Player -----------------------+                                    |
| | Moves (o) Flies in a circle    |      (drop-down over the canvas)   |
| |       ( ) Goes where I click   |                                    |
| |       ( ) Stands still         |                                    |
| | Speed  [ 8 ]   Circle [ 22 ]   |                                    |
| | Plane  [allybird          v]   |                                    |
| | [x] Player in sight            |                                    |
| +--------------------------------+                                    |
| +- Unit type values ------------------------------------------+       |
| | Values of the unit type (map or enemies.json), used only in |       |
| | this test: the AI file does not store them.                 |       |
| | Speed x [1.0]  Turn x [1.0]  Fire x [1.0]  Aim lead [0.0]   |       |
| | [ ] Free aim                                                |       |
| +-------------------------------------------------------------+       |
```

### 6.8 Formation

```
File  Edit  Simulator  View  Help
+---------------------------------------------------------------------------------------------------------------------+
| sergeant_pup [pencil]   world > Local Guard Post   leader podleader · AI world_podleader   * Unsaved  ! 0  [ Save ] |
+---------------------------------------------------------------------------------------------------------------------+
+- Formations << -+- [Leader and settings][Members*][Links][Points][Phase summons] -+- [||][R][1x v]|[Heal]|[Edit points]|[?] -+
| > generic       |  MEMBERS  [+ Add][Repeat...][Create AI]              [Delete] |  [Tested unit v]                       |
| v world         |  +--------------------------------------------------------+   |                                        |
|   v Local Guard |  | pod1  pod  follow  formation_sergeant_pup_pod1         |   |              (canvas)                  |
|     sergeant_pup|  | pod2  pod  follow  formation_sergeant_pup_pod1         |   |                                        |
| > dungeons      |  +--------------------------------------------------------+   |                                        |
|                 |  v Piece           Id [pod1]  Unit [pod ...]                 |                                        |
|                 |                    AI [formation_sergeant_pup_pod1 v] [Open in Enemy AI]                              |
|                 |                    Role [pod]                                 |                                        |
|                 |  v Born and place  Born [With the leader v]  Place [Flies to an offset v]                              |
|                 |                    i The piece flies toward an area around that point ...                              |
|                 |  v Position        x [-3.0]  y [-2.0]                         |                                        |
+-----------------+---------------------------------------------------------------+----------------------------------------+
                  | Problems (0)                                                                     (collapsed)   ^      |
```

*Phase summons* with decision 1 as recommended (an overview; the lines are edited in Enemy AI):

```
|  PHASE SUMMONS of world_podleader (stored in that AI, not in this formation)       |
|  State       Summon lines                                                          |
|  Escorted    none                                         [Edit in Enemy AI]       |
|  Alone       pod x1  member:pod1                          [Edit in Enemy AI]       |
|  i A line with the place member:<id> fills a piece of this formation (Members, Born).|
```

### 6.9 1366 x 768

```
+-- menu --------------------------------------------------------------------------------+
| [pic] ufo · Ambassador   World > Imperial Palace    AI [ambassador     v] (Unit's own AI)|
|  brains\world\ambassador.json [pencil]   ! 0                                  [ Save ]  |
+-+------------------------------------------------+-------------------------------------+
|>| ( States* )( Whole AI )         (List*)(Graph) | [||][R][1x v]|[-25%][Heal][Summ.]|[o][+]|?|
|U| STATES [+][copy][^][v]               [Delete]  | [Player v][Tested unit v][Type v]    |
|n| +--------------------------------------------+ |                                     |
|i| | * wait ...                                 | |   (canvas, about 430 px high)       |
|t| | ...                                        | |                                     |
|s| +--------------------------------------------+ |                                     |
| | ================== splitter ================== |                                     |
| | v State  [wait]  first state                   |                                     |
| | > Behavior ...  (sections scroll as one page)  | State intro (2.0s) health 100% ...  |
+-+------------------------------------------------+-------------------------------------+
  | Problems (0) | Log | Routes                                          (collapsed) ^     |
```

The units panel starts collapsed to a rail at this width (Ctrl+B or a click on the rail opens it); the context bar takes two
lines; the simulator toolbar two rows; the canvas keeps about 430 px instead of 190.

---

## 7. Keyboard shortcuts

Shown in the menus and in the tooltips of their buttons ("Restart (Ctrl+R)").

| Action | Enemy AI | Formation |
|---|---|---|
| Save the open file | Ctrl+S | Ctrl+S |
| Save all | Ctrl+Shift+S | |
| New AI / new formation | Ctrl+N | Ctrl+N |
| New state | Ctrl+Shift+N; Insert in the states list | |
| Duplicate the selected state | Ctrl+D in the states list | |
| Delete the selected state / member / link / point / line | Delete in its list | Delete in its list |
| Move the selected state up / down | Alt+Up / Alt+Down in the states list | |
| Rename the selected state | F2 with the states list or the graph focused | |
| Rename the file | F2 anywhere else | F2 |
| Copy id | Ctrl+Shift+C | |
| Play / Pause the simulation | F5; Space with the canvas focused | F5; Space with the canvas focused |
| Restart the simulation | Ctrl+R | Ctrl+R |
| List / Graph | Ctrl+G | |
| Show or hide the left panel | Ctrl+B | Ctrl+B |
| Show or hide the bottom panel | Ctrl+J | Ctrl+J |
| Next problem | F8 (Shift+F8 the previous one) | F8 |
| Help | F1 | F1 |

F5 is also *Play test* in the map editor (a menu shortcut of that tab). Each editor handles its keys in its own
`ProcessCmdKey`; Phase 2 checks in the real window that F5 on the Enemy AI or Formation tab never starts a map test.

---

## 8. One name per thing

| Concept | Enemy AI now | Formation now | Both tabs after |
|---|---|---|---|
| Start the test again | Restart | Reset | **Restart** |
| Click mode of the moving test piece | Follows my clicks (player) | Goes where I click (leader) | **Goes where I click** |
| The right column | simulator | preview, canvas | **simulator** (its drawing area: *canvas*) |
| Point editing toggle | | Edit points on the canvas (help: *on the preview*) | **Edit points on the canvas** |
| Rename | Rename... | Rename | **Rename...** |
| Summon line: how many | Amount each time | Count | **Amount each time** (members keep *Count*: another concept) |
| Summon line: distance / angle | Summon distance / Summon angle | Distance / Angle | **Summon distance / Summon angle** |
| The open-world leader of the tested unit | Leader | | **Group leader** |
| The leader of a formation | | Leader | **Leader** |
| Test plane | Player, Plane | | **Player** (drop-down), *Plane* its picture |
| Unit type values in the test | Speed x ... Free aim (no title) | | **Unit type values** |
| Conditions of a transition | Conditions (all must be true) | | **When all of these are true** |

---

## 9. Visual rules

- **Spacing**: 4 / 8 / 12 / 16 px (scaled with `Dpi`). 4 between a label and its field, 8 between fields and toolbar buttons,
  12 between sections, 16 around a page.
- **Type**: section titles `SectionHeader` (Segoe UI Semibold 10 pt, a thin rule to the right); sub-headings inside a section
  Semibold 9 pt; fields 9 pt; summaries and hints 8.5 pt in the muted color.
- **Grid**: one label column per form, 168 px at 96 dpi, the same in both tabs (`JsonForm` and the Formation grid get the
  same width); numbers 96 px; drop-downs and text fill the column up to 360 px; check boxes aligned with the fields, not with
  the labels.
- **Buttons**: one primary (yellow) per area: *Save* in the context bar, *New AI for <unit>* in the empty state, *Save* in
  *Enemy types*. Secondary buttons normal or quiet. *Delete* red and at the right end of each list toolbar. Rare actions only
  in menus.
- **Icons** (Segoe MDL2 Assets, as `Icons.cs` already does; nothing from the game): Add `E710`, Delete `E74D`, Copy `E8C8`,
  Up `E74A`, Down `E74B`, Rename `E8AC`, Save `E74E`, Play `E768`, Pause `E769`, Restart `E72C`, Help `E897`, Warning `E7BA`,
  More `E712`, chevrons `E70D` / `E76C`. Icon buttons always have a tooltip with the name and the shortcut.
- **Colors**: only `Theme.P` roles (Good, Warn, Bad, Muted, accent); the status chip and the problems chip use `StatusPill`
  colors. The colored "ways out" texts on the light canvas (labels, legend, the marks over the unit) are mixed with the text
  color, so the orange of the first way out reads (`AiSimOverlay.TextColor`; the dark canvas keeps the bright colors).

---

## 10. Controls and files, as built

**Added on 09/12/2026 (0.15.0), the options of the Rhino, the Bomb Kitten, the Catipede and the Pufferfish.** Movement: *Turns to* (`move.facing`, hold), *Curve* (`move.curve`, arc), *Sway* and *Sway period* (`move.waveAngle`, `move.wavePeriod`, the moves that fly toward a point); *Spin* also reads for arc. State section: *Becomes another unit* (`becomes`, `becomesAi`, `becomesState`). Transitions: the conditions *Pointing where it wanted* and *Summoner is in state* (with the field *Summoner's state*). Formation Links: the rule *Kill the pieces behind the one that died*, and `any` in *Piece that dies*. Each follows the rule of the tabs: a field the chosen mode does not read is hidden or gray.

New reusable controls in `Launcher\UI\Controls\` (themed, light and dark):

| Control | Used for |
|---|---|
| `StackPanel` | controls stacked from the top, each as wide as the panel and as tall as it asks at that width (a wrapping row of buttons or a wrapping note gets its real height) |
| `CollapsibleSection` | a titled section with a chevron, a gray summary when closed and optional controls at the right of the title; remembers open or closed by a key |
| `SectionStack` | a scrolling page of sections; the page scrolls as one, no section has a scroll bar of its own |
| `SegmentedSwitch` | *States / Whole AI*, *List / Graph*, *Behavior / About*, *Units / Enemy types* |
| `ContextBar` | the context bar: texts and chips on the left (they wrap on a narrow window), the main action on the right |
| `NoticeStrip` | the line under the context bar for something that needs saying now, with a link and a close button |
| `IssueList` | a list of problems with a severity; a double-click or Enter goes to the place |
| `ListToolbar` | Add, Duplicate, Up, Down, extra buttons, Delete (red, right); used by `ListEditor` and the Formation lists |
| `BottomPanel` | the bottom panel with its row of tabs (*Problems*, *Log*, *Routes*); resizable, remembered |
| `SideRail` | a left panel folded to a narrow strip (Ctrl+B) |
| `SimToolbar` | the bar over both simulators: transport, unit actions, layers, an edit group, panels that open under the bar, *?* |
| `LayoutMemory`, `EditorPrefs` | splitter sizes, folded panels, open sections and chosen pages (`editorLayout` in `launcher.json`); the *Hide the fields a choice does not read* setting (decisions 3 and 6). A split whose fixed panel no longer fits after the window shrinks is set again, so the panel stays inside it |
| `IThemeDrawn` | a control drawn from the palette, redrawn when the theme changes |

`IconButton` and `DropPanelButton` were not needed: the icon buttons are `ThemedButton`s with an `Icons` glyph and a tooltip,
and the simulator's panels open inline under the bar (section 11).

`Launcher\EnemyAi\` (one topic per file):

| File | Contents |
|---|---|
| `AiTab.cs` | fields, constructor, layout, the entry points (`OpenType`, `OpenBrain`, `OpenState`) |
| `AiTab.Header.cs` | the context bar and the notice strip |
| `AiTab.Picker.cs` | the AI picker and what loading an AI does |
| `AiTab.Units.cs` | the left panel (*Units*, *Enemy types*, the rail) and the unit in the simulator |
| `AiTab.Empty.cs` | the empty states: no unit, a unit with no AI, a file that cannot be read |
| `AiTab.Actions.cs` | the file actions (new, save, save as, revert, rename, move, duplicate, delete, import, export) |
| `AiTab.Bottom.cs` | the bottom panel (*Problems*, *Log*, *Routes*) and the test of what is open |
| `AiTab.Keys.cs` | menus and shortcuts |
| `AiBrainEditor.cs` | the two pages and their switch |
| `AiBrainEditor.States.cs` | the *States* page: the states pane (list or graph) and the sections of the selected state |
| `AiBrainEditor.Behavior.cs` | the *Behavior*, *Movement* and *Weapons* sections (the state's own values, a behavior of the AI or a behavior file) |
| `AiBrainEditor.Summons.cs` | the *Summons* section: the summon lines of a state (decision 1) |
| `AiBrainEditor.Transitions.cs` | the *Transitions* section and the card of the selected way out |
| `AiBrainEditor.WholeAi.cs` | the *Whole AI* page: *About* (with the AI's `formation`), *The unit*, *When it dies* |
| `AiBehaviorEditor.cs` | a behavior file open in the editor (pages *Behavior* and *About*) |
| `AiProblemLocator.cs` | which state and section a problem of the AI check points to |
| `AiEditorBridge.cs` | what the map editor uses to reach the Enemy AI tab |
| `EnemyTypesPanel.cs` | the *Enemy types* tab (replaces `EnemyTypesForm.cs`) |
| `FormationTab.cs` | fields, constructor, layout, `ShowId` |
| `FormationTab.Header.cs`, `FormationTab.Files.cs`, `FormationTab.Keys.cs` | the context bar; the formation list and the file actions; menus and shortcuts |
| `FormationTab.Pages.cs`, `FormationTab.Lists.cs`, `MemberEditor.cs` | the five tabs; the members, links and points lists; the four sections of a member |
| `FormationTab.Summons.cs` | *Phase summons*: the summon lines of the leader's AI, read-only, with *Edit in Enemy AI* |
| `FormationTab.Simulator.cs` | the formation simulator under the shared `SimToolbar` |
| `FormationTab.Problems.cs`, `FormationChecks.cs` | the bottom panel's *Problems* and the checks of a formation |

Removed: `AiBehaviorWindow.cs`, `EnemyTypesForm.cs`. `JsonForm` (shared with the map editor) gained an opt-in to hide the fields
a choice does not read; the map editor keeps its behavior. `AssetBrowser` (the picture lists of the unit panel and of the map
editor) lets the line under the pictures grow to a third line when a translation needs it.

---

## 11. Decisions (answered 07/12/2026)

Phase 2 was approved on 07/12/2026 with these answers:

1. **Summons of a state: one editor.** Yes. The Enemy AI *Summons* section edits the state's summon **lines**: a state with the
   single `summon*` fields shows them as one line and keeps writing those same fields while it has one line (the file does not
   change); adding a second line moves them into the `summons` list, as Formation already does. A state can so summon several
   unit types (one line per type). The place list offers `member:<id>` when the AI names a formation, and picking one fills unit,
   AI and role from the piece. Formation's *Phase summons* becomes an overview per state with *Edit in Enemy AI* and loses its own
   Save, which removes the conversion-on-view bug (section 4, item 17).
2. **Behavior files.** Editable and reopenable: the Movement and Weapons sections of a state that uses a behavior file edit that
   file (it becomes unsaved, Save writes it, *Also used by: ...* is shown), and *Open the file* / the AI picker's behaviors entry
   open a behavior file in the editor. A protected behavior file (used by a generic AI) stays read-only, as today.
3. **Layout memory.** Yes: new keys in `launcher.json` (`editorLayout`) keep the panel and splitter positions, the collapsed
   panels and the open sections.
4. **Enemy types.** Yes: the second tab of the left panel (5.4).
5. **The AI's `formation` field.** Yes: a field of *Whole AI > About*.
6. **Fields a choice does not read.** Both ways stay, and a setting chooses: *Hide the fields a choice does not read* (View menu
   of both tabs, and Settings > General > Editors; on by default). When it is on, those fields are hidden in *Movement* and in the
   Formation member's *Position* / *On the points*; when it is off they are gray, as today. Everywhere else they stay gray.
7. **F2.** F2 renames what has the focus: the selected state (states list or graph), a Formation member or point (their lists),
   and the open file anywhere else.

One change of design while building: the simulator's *Player*, *Tested unit* and *Unit type values* panels open inline under the
toolbar (a panel that pushes the canvas down) instead of a floating drop-down, because a floating drop-down closes when its own
combo box or picker opens.

---

## 12. Phase 2 stages

Each stage: build (`dotnet build Launcher\SteambirdsLauncher.csproj`, no new warnings), run the apphost from a scratch copy,
screenshots at 1920 and 1366 in both themes, click the main flows, tick the inventory rows of that stage (section 3), update
`pt-BR.json` and `_template.json` (new texts in, removed texts out), and add the lines to `docs/update-notes-0.14.0.md`.

Before stage 1, a baseline: with today's build, a fixed list of edits on copies of shipped AIs (rename a state, add a
transition and a condition, change a movement value, add a summon, edit a death line, edit a generic AI so it diverts, a
formation member, a phase summon line, an enemy type), saved; the same list after every stage must give byte-identical files.
The headless `AiSim` harness runs on the shipped AIs before and after.

1. **Editor structure**: the new controls (`CollapsibleSection`, `SegmentedSwitch`, `ListToolbar`), *States* / *Whole AI*,
   List / Graph, the state sections in order, *Look* out of *Summons*, the inline behavior (no window), the transition card,
   decisions 1, 2 and 6 for the Enemy AI side.
2. **Simulator**: `SimToolbar` with its drop-down panels and **?**, the HUD without the Unit/AI lines, the bottom panel
   (Problems clickable, Log, Routes), `AiProblemLocator`.
3. **Top and file actions**: the context bar, the AI picker, the notice strip, the menus (Unit, State, Simulator, View), the
   shortcuts, the left panel tabs (*Units* with *Any armed unit*, *Enemy types*), the empty states, layout memory.
4. **Formation**: the same context bar, toolbar and lists, the tabs and member sections, *Phase summons* per decision 1.
5. **Polish and docs**: spacing, icons, label grid, the light theme pass, `docs/enemy-ai.md`, `AiHelp.cs`, `FormationHelp.cs`,
   `Launcher\README.md`, `CHECKLIST.md` if a line changes, and the *after* screenshots in this document (section 2 gets an
   *after* column).

Done when every inventory row has been clicked in its new place, no function is a button twice, both tabs use `SimToolbar`,
nothing is cut or wraps oddly at 1366 x 768, the before / after screenshots (light and dark) are here, and the launcher builds
with no errors and no new warnings.

All five stages were done on 08/12/2026. The baseline edits, made again in the new editors, saved byte-identical files
(baseline A: a new AI built state by state, with a chat message, transitions and behavior values; baseline B: a summon line
added to `world_podleader`), and the headless `AiSim` harness gave the same line for every shipped AI before and after.
