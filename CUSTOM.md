# UDBPlus • visual construction preview

Start **Start-UDBPlus.cmd** from the checkout. It launches the Build folder in portable mode so the editor can keep preferences alongside this build. Configure your game resources in that copy. Decline upstream updater prompts to keep the custom plugin. Test on a disposable map first.

## Try the arena in three operations

1. Make a GZDoom Doom UDMF map with Doom II resources. In **Sectors Mode**, point into empty space and press **Ctrl+Shift+M**. The default diameter is 1,152 with 32 sides, 20 imps (type 3001) and 128 units of clear perimeter. Set count to zero for geometry only. Player 1 is optional and defaults on when absent. Review the preview and press Enter.
2. In **Visual Mode**, aim at the middle of the western exterior wall. Press **Ctrl+Shift+B**. Choose **Lift + landing**, leave full width, set depth 320 and rise 128. Press Enter. The lift starts high. Use the entrance to lower it, board and wait. Use it from upstairs to return.
3. Aim at the far end of the upper landing. Press **Ctrl+Shift+B** and choose **Three-room loop**, width 512 and depth 512. The layout widens behind a 32-unit entry door. Each pair of rooms has an opening. Playtest both routes in your source port.

The landing is enclosed. Open a sightline separately if you want a balcony overlooking the arena. The 128-unit rise assumes 32 units per meter. The actor lane describes initial placement only.

## Shortcuts

| Mode | Default | Action |
| --- | --- | --- |
| Sectors | Ctrl+Shift+M | Stamp Arena with actor type, count, seed and clear lane |
| Visual | Ctrl+Shift+B | Build from Wall with a plan and section preview |
| Visual | Ctrl+Shift+E | Extrude Wall into Room by four grid steps, minimum 32 |
| Visual | Ctrl+Shift+T | Repeat Wall Construction at another compatible wall during the same Visual Mode session |

Rebind by action name in Preferences → Controls. Esc cancels previews. Each operation has one undo step. Narrow openings follow the aim point with a minimum margin of 8 units. Use full width if the map format cannot split a diagonal edge cleanly.

## Construction options

- Room or corridor, closed door with room, stairs with positive or negative rise, or a lift with an upper landing.
- Chain connects 2–12 rooms. Hub connects 2–12 branches to a shared hall. Loop connects three rooms directly. Set width larger than the wall to add a short connector. A widened loop uses a door.
- Push existing wall moves the end of a rectangular space outward. It requires two unbranched perpendicular returns. It does not regenerate attached rooms.
- Doors and lifts require compatible ZDoom UDMF specials. Use ordinary untagged sectors with flat floors and ceilings. Avoid scripted geometry, special blocking flags and control sectors. Existing geometry inside the footprint blocks construction.

## Build and verification

Use Windows x64, PowerShell 7 with Roslyn and Windows tar. Run ./Build-Custom.ps1 followed by ./Test-Custom.ps1 in a fresh PowerShell process. The build uses a checksum-verified official R4350 release, recompiles BuilderModes and replaces the action definitions. Native binaries and other resources come from R4350. The upstream solution remains available for full builds.

The window-free tests cover layout connectivity, clearance, geometry clipping and action packaging. They do not verify the interactive dialogs, runtime door and lift timing, or save/reload behavior. The development harness used for map checks is excluded from this build.
