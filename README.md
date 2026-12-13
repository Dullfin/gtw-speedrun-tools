# GTW Speedrun Tools

A BepInEx 5 plugin for **Get To Work** with an FPS display, an FPS switcher, an input viewer, and grab, podcast and attempt counters. Everything can be switched on and off, moved and resized. Setups are saved as profiles, and it all works with a controller.

![The tools menu over a level, with the FPS display, grab counter by split, attempt counter, podcast list by split, input viewer and verification label around it](docs/overlays-and-menu.webp)

## Features

- **FPS:** live FPS, cap and lows, optional frame-time graph, editable cap presets with key and pad binds, a cycle key, and import from FPS Limit Mod. The switcher can be turned off entirely, leaving the game's own frame-rate setting (the display keeps working).
- **Input viewer:** steering and camera/mouse in three styles (sticks, keys + mouse, bars), a Grab chip, and mouse sensitivity.
- **Grabs:** total, or per split against your PB (short split names), with a PB reset.
- **Podcasts:** total with a bar, or a per-split list with how many are left.
- **Split times:** your best time for every split saves automatically (no Save splits button), timed like the game's own timer, with finished/started attempts per split and sum of best. Shows 5 splits around the current one or the full list. Splits with Practice Mod teleports or slow motion count as attempts but not for bests.
- **Attempts:** per profile, today, and finished runs. Counts reset on New Game, Restart or the restart bind.
- **Verification label:** mod version, FPS cap and profile, with a red warning while the Practice Mod is on.
- **Restart bind:** does the same as the Esc menu's Restart.
- **Layout editor:** drag widgets anywhere, size 20–250% and background opacity per widget, snapping, and Cancel.
- **Profiles:** create, swap with binds, and share as codes.
- **OBS:** text files for FPS, grabs, podcasts, attempts and more.
- **Theme:** by default matches the game's HUD (its font, white text, see-through panels, its red and white), with an alternative Speedrun Tools style, primary and secondary colours, and 8 preset themes.
- **Tools menu:**
  - movable and resizable, with no dimming behind it;
  - opens the game's own Esc pause underneath;
  - closes with Esc, or Start on a controller;
  - checks your binds against the Practice Mod's.
- **Controller support:** Xbox and PlayStation controllers, with Steam Input on or off. The whole menu and the layout editor work on a controller, and any button can be bound, including the d-pad, the triggers and B.

## Install

1. Install BepInEx 5 (x64) into the game folder, the same way as the Practice Mod.
2. Put `Speedrun Tools.dll` in `Get To Work\BepInEx\plugins`. If an older `SpeedrunTools.dll` is there, delete it.
3. Start the game. If FPS Limit Mod settings are found, a dialog offers to import its caps and binds.

## Controls

| Action | Keyboard | Controller |
|---|---|---|
| Open or close the menu | F1 | Hold Select for 1 second |
| Close the menu | Esc | Start |
| FPS caps 60 / 144 / 240 (default profile) | 1 / 2 / 3 | Unbound |
| Cycle FPS caps | ` (tilde key) | Select + RS click |
| Hide all widgets | Ctrl+H | Select + Y |
| Reset grab counter | Ctrl+R | Select + X |
| Restart level (same as the Esc menu's Restart) | not set | not set |
| Next profile | Ctrl+M | Select + RB |

All of these can be rebound in the menu. The defaults avoid every key used by the Practice Mod, GTW TAS Tools and the GTW Level Editor. If you rebind onto one of their keys, the menu warns you first.

**With the GTW Level Editor:** while its editor is open, all overlays are hidden until you play the level (you can turn this off in the Overlays tab). These binds are also off, because the editor uses 1–0, R and other keys for itself. The menu key still works. In a custom level, grabs still count, but nothing counts as an attempt, the grab and podcast lists show no splits, and no PB is saved.

**In the layout editor:** drag a widget to move it, or drag its corner to resize it. `[` and `]` (or LB/RB) pick the next widget, the arrow keys nudge it (Shift for bigger steps) and the mouse wheel resizes it. The panel along the edge has size buttons, "Snap to" corners and a snap toggle. Enter (or A, or Save layout) keeps your changes; Ctrl+Z (or B, or Cancel) puts the layout back as it was. Esc isn't used because the game opens its pause menu on it. With a controller, the stick moves the widget and X/Y change its size.

## Controller support

**Which controllers:** Xbox and PlayStation controllers both work, with Steam Input on or off. Buttons are read through the game's own input system (Rewired), so the tools see every controller the game sees, Steam Input's virtual controller included. A PlayStation controller read directly is translated: Cross is A, Circle is B, Square is X, Triangle is Y, L1/R1 are LB/RB, Create is Select and Options is Start. While one is connected, binds and hints use PlayStation names.

If a PlayStation controller's d-pad or buttons are mixed up in the game's own menus, that's the game reading it without Steam Input. Turn on Steam Input for Get To Work (right-click it in Steam → Properties → Controller → Enable Steam Input).

**Moving around the menu:**

| Input | What it does |
|---|---|
| Stick or d-pad up/down | Moves down or up a column |
| Left/right | Moves along a row. Right from the tab list goes into the tab; left from the first control on a row goes back to the tab list. |
| A (Cross) | Presses a button, flips a toggle, or switches to the next style choice |
| A on a number or slider | Starts editing it (the highlight changes colour). Up/right raise it, down/left lower it, X/Y change it by 10, and A or B finishes. |
| B (Circle) | Finishes an edit, otherwise goes back to the tab list, then closes the menu |
| Start (Options) | Closes the menu |

Moving or clicking the mouse switches to mouse mode with the cursor shown. Touching the controller switches back and hides the cursor. The game switches with the menu, so the two never fight over the cursor. While the menu, the layout editor or the import screen is open, the game gets no input at all, so a press meant for the tools never reaches the game or its pause menu.

**Setting a controller bind:** click it (or press A on it), then press the button. Hold Select first for a combo. Any button works, including the d-pad, the triggers (once pulled past halfway) and B. Pressing Select on its own and letting go binds Select alone, which is how the menu's "hold Select" bind is set. Delete on the keyboard clears the bind. Esc, clicking the bind again or waiting 6 seconds cancels. The Binds tab labels its columns KEYBOARD and CONTROLLER.

A bind on a single button the menu uses (the d-pad, A or B) also triggers while you're moving around the menu. A combo with Select avoids that.

## What's in the menu

The menu window doesn't dim the game, so you can see overlay changes behind it. Drag its header to move it. Drag the grip in its bottom-right corner sideways to make it bigger or smaller, or up and down to make it shorter or taller. Double-click the header to put it back in the middle at the default size. The position and size are saved, and the window always stays on screen at any resolution.

- **Overlays:** turn each widget on or off and pick its style:
  - FPS: full or simple.
  - Input viewer: auto, sticks, keys or bars.
  - Grabs: total, or per split against your PB. Its Options show the saved PB (main game and Doinkler Special separately) with a Reset PB button, which asks you to confirm.
  - Podcasts: count and bar, count only, or full, which also lists each split that has podcasts (AFJ 0/1 1 left, WW 1/3 2 left, ...) with the current split highlighted. Each podcast counts toward its own split wherever you hear it, so grabbing a Middle Management podcast early ticks off Middle Management, not the split you're in. Loading a save shows the podcasts that save has heard. The number to get per split: Applying For Jobs 1, Warehouse Worker 3, Unpaid Intern 2, Junior Financial Analyst 2, Middle Manager Interview 1, Middle Management 5, Department Head 1, Vice President 3, CEO 1.
  - Version label: shows the mod version, cap and profile. While the Practice Mod is loaded it also shows **PRACTICE MOD ON** in red, because runs made with it are invalid for the leaderboard.
  - Also here: HUD scale, resetting grabs on teleport, and **Pause game in menu** (on by default). While the tools menu or layout editor is open, the game's own Esc menu is opened underneath (its buttons hidden), so the game pauses and frees the cursor exactly as it does for Esc. Closing the tools closes it again.
  - In the layout editor each widget has its own size (20% to 250%) and background opacity (0% to 100%). Opacity only fades the panel behind a widget; its text and graphics stay fully visible.
- **FPS switcher:** an on/off switch at the top, then editable caps, each with its own key and pad bind. 0 means uncapped. Off hands the frame rate back to the game and hides the cap binds.
- **Split times** (in Overlays): 5 splits around the current one or the full list. Its Options show each category's sum of best and split attempts (main game and Doinkler Special separately) with a Reset that asks you to confirm.
- **Profiles:** use, create, duplicate, rename and delete profiles. You can share a profile as a code (`STP1:…`) or add one from a code.
- **Stream (OBS):** writes `fps.txt`, `grabs.txt`, `podcasts.txt`, `podcasts_split.txt`, `split_time.txt`, `split_attempts.txt`, `sum_of_best.txt` and other values to `BepInEx\SpeedrunTools\stream` for OBS text sources.
- **Theme:** the style (Get To Work, the default, to match the game's HUD with its Noto Sans font, white text and see-through panels, plus its red and white; or Speedrun Tools with blue-grey panels), primary and secondary colours, 8 suggested themes, and a readability check.
- **Menu & binds:** global binds, plus the list of other mods' keys it checks against.

Settings are saved in `BepInEx\config\SpeedrunTools\` (`settings.json` and `profiles\*.json`).

## Building

```powershell
dotnet build -c Release
```

The build copies the DLL into the game's `BepInEx\plugins`. Add `-p:DeployToGame=false` to skip the copy, and `-p:GameDir=...` if the game is installed somewhere else.

## Notes

- With **Pause game in menu** on (the default), the game sits in its own Esc menu while the tools are open. With it off, the game keeps running but gets no input.
- Grabs only count when you're grounded and the grab is off cooldown, the same rule as GTW-Grab-Counter.
- The overlays hide on the game's opening, title and loading screens. The version label stays, so it's on screen for the whole run. Over the game's pause and settings menus the overlays stay, on a layer behind the menu.
- In the Doinkler levels the overlays split the way the game does: Doinkler Special by height (0%, 10% ... 100%) and the Doinkler Portfolio by world (W1, W2 ...). Each mode keeps its own PB grabs, the podcast widget shows none, and split times aren't kept in the Portfolio.
- The FPS lows ignore loading screens, alt-tab, and the first second after a load.
