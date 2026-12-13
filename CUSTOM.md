# UDBPlus • rapid layout tools

Run **Start-UDBPlus.cmd** in the checkout. This starts the Build copy with UDB portable mode. Configure Doom II resources and the GZDoom executable in this copy. Skip upstream updater prompts to keep the custom plugin. Work on disposable maps while evaluating this preview.

## ISO • isolated editing

In the standard editor, choose **ISO** on the view toolbar or press **Ctrl+Shift+I**. Start in a regular 2D mode. With a selection, ISO frames selected sectors or rooms adjacent to selected lines and vertices. With nothing selected, click inside a room or drag a box across the area. This includes whole sectors touched by the box. Starting ISO does not cut the map or copy geometry.

For a quick trial, run **Start-ISO.cmd** after a staged build. It opens a separate portable copy with its own preferences. When the original Doom II WAD is in the default Steam location, the launcher opens a copy of Overlook as OrbitDemo.wad. Otherwise, configure game resources and open Examples/Overlook.wad manually. Keep a map open in only one editor at a time.

| Control | Effect |
| --- | --- |
| Middle drag | Orbit horizontally and tilt from 15° up to a top-down view |
| Shift + middle drag or right drag on the background | Pan |
| Alt + right-click | Choose a texture for the exact wall band, floor or ceiling under the pointer. Orange marks a missing wall texture. |
| CEIL / FLOOR | Switch between ceiling surfaces and the open cutaway |
| Wheel | Zoom toward the point under the cursor |
| Alt + arrow keys | Change yaw or tilt in steps |
| PAN / ZOOM / ORBIT on the right | Drag a handle to change the camera |
| FIT | Recenter and restore the initial 45° heading and isometric elevation |
| V / L / S / T | Switch between UDB's Vertices, Linedefs, Sectors and Things tools |
| Ctrl+Shift+B / E / T in Linedefs Mode | Build from a wall, extend, or repeat while pointed at a one-sided line |
| Ctrl+Shift+I or ISO | Return to the previous plan position and zoom |
| Esc | Cancel a pending area box or exit ISO from a stable tool. Finish or cancel an in-progress drawing or transform first. |

ISO projects real map coordinates. You can select, edit properties, drag, draw, transform and undo through UDB. The cutaway shows textured floors and walls, including the upper face over a recessed opening. CEIL previews the ceiling flats at their mapped heights. Texture alignment, lighting, masked two-sided middle textures and advanced 3D floors can differ from Visual Mode. Some tools outside the classic editor, including first-person Visual Mode, leave ISO.

Isolation is visual. Standard shared vertices, sidedefs, snapping, global actions and scripts still operate on the same map. Changing a common boundary can affect an adjoining hidden room. Use a test copy for initial evaluation, especially for overlapping 3D floors or scripted sectors.

### Placement history

**Builds → Remember** is on by default. Draw a room or move an independent sector into another room. In Sectors Mode select it and press **Ctrl+Shift+L**. Pick a single member of a recorded group to get an option to lift the whole group. The first Lift option is **Restore the area to before placement** when a verified record exists. Destructive placement keeps copies of erased sectors and checks the area for conflicting edits. When only **Restore before last placement** is available, it uses the original library copy and undoes the entire named placement regardless of selection. This fallback requires the placement to be the next Undo operation. **Builds → History** lists placements with intact outlines and can select or lift one directly.

The tool saves the current build before it restores the original map geometry and starts a fresh placement. To abandon the move, cancel placement and undo the restoration once. This is separate from the reusable Builds library. Changes to heights and textures on the build are taken from the current selection. Newly placed Things can be recognized by type and exact position when unique. Select moved or ambiguous Things explicitly if they should travel with the build.

- Records cover new drawn sectors, grids, fresh CELLS cuts, arenas, wall extensions, paste and prefab placement, and moves of detached groups. Previously attached drags, height-only edits and placements with no identifiable surviving build may lack a restoration record. History from older versions cannot recover sectors those versions never recorded.
- Simple islands lift out of the surrounding room without rebuilding it. For shared boundaries the editor checks affected rooms, restores their geometry and checks the result. Changed surroundings may require manual fill. If the original outline has been erased, use Undo or a previously saved build. The editor does not infer lost boundaries.
- **Builds → History limits** controls the placement count, RAM cache and per-map disk budget. Defaults are 2,048 placements, 512 MB of cached compressed records and 4 GB (4,096 MB) on disk. Settings are saved per portable editor. The dialog shows current usage and how many records would expire if you reduce the limits. Defaults restores the recommended values.
- Records compress independently. A full cache moves older records to disk. Only count and disk limits expire history, oldest first. The RAM budget covers the record cache. Indexes, the active operation and the rest of UDB need additional memory. Large captures spill to temporary storage. The editor may temporarily need space for a second archive during a save.
- Normal saves write the compressed companion file, for example OrbitDemo.wad.MAP01.udbplus. Older version 1 archives are converted on the next normal save. Keep it with the WAD. Renaming or changing map format may invalidate the history. Test runs and autosaves do not write it. Turning Remember off pauses capture and automatic matching. History is local and cannot recover unrecorded edits.
- Run Test-PlacementHistory.ps1 in a fresh PowerShell 7 process for the in-memory geometry fixture. This checks restoration and conflict handling separately from the interactive plugin.

### Builds

Click **Builds** on the toolbar to open the side panel in 2D or ISO. In Sectors Mode, select a room or group of rooms before merging them with other geometry. Type a name below the preview and press **Save new**. Selected Things inside the rooms are included. The library is stored locally under Builds beside the launchers. Both portable editors use that folder.

- **Place copy** or double-click inserts the saved geometry using UDB prefab placement with tag renumbering. Position the selection and confirm. Each confirmed copy gets its own numbered entry and starts finished with auto-add off. Cancelling does not create a build. Moving or lifting an existing linked build reuses its entry.
- **Move last** undoes the selected build’s most recent placement and starts placing it again. It works only while that placement is the next undo operation. Cancelling the replacement leaves the library copy available.
- **Select in map** selects all sectors of that entry, including its linked Things. In ISO it reveals hidden members. The saved file records the map location, level and geometry signatures. Older files can be matched when their full outline and sector count agree.
- **Edit Build** selects the linked rooms and shows a lilac boundary in plan and ISO. Only this build automatically takes in new cuts made within its sectors. The toolbar shows its name. Selecting a build or placing a new copy leaves auto-add off.
- **Finish Build** saves the updated prefab, clears the outline and stops automatic additions. Finish before placing or lifting another build. Save the map separately to preserve the actual geometry. **Update** can save a snapshot without ending an edit. **+ Sectors** and **− Sectors** change membership explicitly.
- **Detach** leaves map geometry and the saved prefab intact, and removes the link. Place a fresh copy or use Update with selected rooms to relink. Detach does not split shared walls. Ordinary edits to shared boundaries can still affect adjacent sectors.
- **History** lists linked builds together and hides their individual sub-edits. Where the previous placement and new edits can be combined safely, Lift restores the footprint from before the first placement. A manual link alone cannot recover a missing historical footprint.
- **Lift selected sectors** saves a new snapshot, lifts the selected group and starts independent placement. Detached parts can move together. A manual fill sector must touch every part. Leave the old footprint empty or pick one neighboring sector to extend into it. Eligible neighbors are sorted by shared wall length. Without a restore option, the default for an enclosed footprint is the first eligible room. An exterior footprint defaults to empty. A neighbor is omitted when its shared seam has an action or tag, or it would lose every wall. Check triggers after placement. Cancel placement and undo once to restore the source. Test on a copy first.
- **Remove** takes the snapshot out of the library without deleting any room from the map.

If stitching has already erased the original boundaries, undo the merge before saving. The plugin cannot reconstruct lost geometry. A map link requires the matching geometry. Save the map and use Update to keep the edited build snapshot current. Snapshots contain map geometry and use the receiving map's resource files. Build files and previous versions stay local.

### Drawing floor

Left-click a sector, linedef or vertex in a standard 2D tool or in ISO. The toolbar shows the sampled floor height in map units. Click the Z button to return to automatic heights. The height stays set until the next pick, reset or map close. Shared points in ISO use the nearest visible elevation. In plan view, click inside the desired sector if a shared point is ambiguous.

ISO shows a fixed blue grid at the drawing elevation. Mint lines mark wall intersections. CELLS keeps its own grid. A slim map elevation scale remains on the left. White marks zero. Mint marks the active drawing plane. Standard line, rectangle, ellipse, curve and grid drawing use this plane for new rooms, along with arena stamps and plain room, chain and hub extensions. The usual room height is preserved unless a ceiling override fits above the picked floor. Special constructions such as stairs and lifts keep their source-relative elevations. CELLS cuts and edits existing geometry at its own height.

### CELLS

In ISO, click CELLS on the right to switch to the grid tool. The active UDB grid spacing and origin define each square. Changing grid size clears the pending selection. Work inside flat, visible sectors with an unrotated grid. Select complete squares. If a wall crosses a square, reduce the grid size.

| Control | Result |
| --- | --- |
| Left drag / right drag | Paint / erase squares without cutting |
| Arrow keys | Shift the preview by one square |
| +8 / −8 or Page Up / Down | Raise or lower the floor, or the ceiling in CEIL view |
| Ctrl + wheel / Shift + wheel | Adjust floor / ceiling by 8 |
| Ctrl + arrow | Shift surface properties by one cell, swapping with the displaced cells |
| CUT or Enter | Cut and select the resulting sectors for regular editing |
| Escape | Clear the selection, then exit CELLS |
| Delete or Backspace | Clear the cell selection |
| Ctrl + Z | Undo a committed edit |

Height edits automatically cut the footprint and keep the squares active for further edits. Rectangles are combined within each room when possible. Movement cuts individual source and destination squares, then transfers heights, flats and brightness. Things, triggers, tags and wall textures stay in place. Try a copy of the map first.

### Thing sprites

The ISO cutaway uses loaded Thing sprites with directional frames, mirroring, sprite offsets and scale. In Things Mode (T), click the visible sprite to select, or right-drag to move. Hovered and selected Things show a direction ring. Missing sprites and ceiling view use markers. This is an overlay with back-to-front sprite ordering. Walls do not occlude it. Models, translucent effects and advanced lighting can differ from Visual Mode.

### Automatic wall textures

In 2D or ISO Sectors Mode, use Draw Settings → Sidedef texture overrides. New ceiling steps use Upper and floor steps use Lower. With those overrides disabled or blank, both use the default wall texture. Deleting a sector fills newly solid walls with the Middle default. Dragging and transforming geometry also check the moved and stitched boundaries for missing required textures. Existing textures are kept. This applies to height shortcuts, gradients and confirmed sector properties. Changes share the original undo record. Previously missing faces can be painted with Alt + right-click in ISO.

### Staging and validation

Run ./Build-Custom.ps1 -Stage to compile into GIT_Build/ISO without touching an active editor. Run ./Test-Custom.ps1 -Stage and ./Test-OrbitBindings.ps1 -Stage in fresh PowerShell 7 processes. Start-ISO.cmd uses that build. Start-UDBPlus.cmd installs a prepared Build/BuilderModes.pending file on startup if present, saving the prior plugin as Build/BuilderModes.previous. Close the standard editor before installing a pending update.

## First run

Open **Examples/Overlook.wad**, choose MAP01 and **GZDoom Doom UDMF** with Doom II resources. The example is a combat blockout with 20 imps, a clear perimeter, a west lift, an open balcony and a door leading to three connected rooms. It has no level exit. Use the center of the west opening to call the lift, board it and wait for it to return. Use the upper landing to call it from above.

To create the same layout in a new map, enter **Sectors Mode**, point to empty space, press **Ctrl+Shift+M** and enable **West lift + open balcony + 3 rooms**. Press Enter. The layout uses your map textures, actor flags and ceiling defaults, so finishes and lighting may differ from the example. The 128-unit rise assumes 32 vertical units per meter. The movement lane is reserved at spawn. It does not predict how a fight will play.

Point inside the arena and press **Ctrl+Shift+U**. Change 1152 to 1408 and press Enter. The arena expands, its actors spread out, and the wing moves with the rim while keeping its dimensions. Use Ctrl+Z to reverse the edit.

## Shortcuts

| Mode | Shortcut | Operation |
| --- | --- | --- |
| Sectors | Ctrl+Shift+M | Stamp Arena. Choose diameter, sides, thing type, count, lane, seed and optional player 1. Zero count creates empty geometry. |
| Sectors | Ctrl+Shift+U | Resize Linked Arena. Use an even diameter on an intact UDBPlus UDMF stamp. |
| Visual | Ctrl+Shift+B | Build from Wall. Aim at a plain exterior wall, choose a tool or type a command, check the plan and section, then press Enter. |
| Visual | Ctrl+Shift+E | Extrude Wall into Room. Four grid steps, minimum 32 units. |
| Visual | Ctrl+Shift+T | Repeat Wall Construction at another compatible wall in this Visual Mode session. |
| 2D or Visual | Ctrl+F9 | UDB's built-in Test map from current position uses the cursor or camera. Requires a configured source port. |

Rebind actions in Preferences → Controls. Escape cancels the preview. Each build or resize has a single undo step.

## Build from Wall commands

The command box opens focused. Type a command or choose from the dropdown. The last eight successful commands are saved in plugin settings. Width and depth are map units. Use full for the aimed wall width. Narrower widths follow the aim point with an 8-unit safety margin at each end. A wider room, chain, hub or loop adds a short entrance. A widened loop includes an automatic door.

| Command | What it builds |
| --- | --- |
| room full 256 | Full-width extension |
| door 96 128 | A closed use door and a short room |
| stairs 96 320 -128 | Descending stairs and a landing. Positive rise goes up. |
| lift full 320 128 | Repeatable lift with an enclosed landing |
| balcony full 240 128 | Central lift with open viewing areas to either side. Requires a wall at least 256 units wide. May raise the source ceiling for visibility. |
| loop 640 512 | Three rooms each with direct access to both others |
| chain 192 640 4 | Four rooms in sequence |
| hub 640 384 4 | A hall with four branches |
| resize full 64 | Push a rectangular end wall out by 64 units |

## Boundaries

- Use ordinary untagged sectors with flat floors and ceilings for wall building. Avoid scripted geometry, special blocking flags and control sectors. Doors and lifts require compatible ZDoom UDMF actions.
- The resize tool uses user_udbp_ fields on the arena sector. It expects the stamped geometry to remain intact. Moving or splitting the outline, adding extensions or stripping these fields can disable it. It checks nearby geometry conservatively. Independent hand-built rooms are not automatically linked.
- The sample is a separate UDMF export from the layout classes. It uses stock Doom II texture names and includes no game assets. Scripted tests cover geometry and connectivity. Interactive controls, save/reopen behavior, exit stability and in-game timing need playtesting.

## Rebuild and check

Use Windows x64 and PowerShell 7 with Roslyn and Windows tar. Run ./Build-Custom.ps1 then ./Test-Custom.ps1 in fresh PowerShell sessions. The build uses a checksum-verified official R4350 release, recompiles BuilderModes and embeds its modified action definitions. Native binaries and other resources come from R4350. The upstream solution remains available for a full source build.

Run node Examples/verify.cjs to inspect the sample without launching UDB. To regenerate the sample in a fresh PowerShell 7 session, run ./Examples/Generate.ps1. The development harness is excluded from the product.
