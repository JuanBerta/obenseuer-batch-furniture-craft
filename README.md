# Obenseuer Batch Furniture Craft (BepInEx 6)

![Batch Furniture Craft](release/header.png)

Craft several pieces of furniture in **one crafting session**: the time of a single craft, the materials for all of them taken when you start, and all the furniture delivered when it finishes.

## How to use
1. Open a furniture crafting table and select a blueprint.
2. Press **PageUp / PageDown** to choose how many (hold Shift to step by 5).
3. Press **Craft** once.

Or press **Ctrl + PageUp** to craft as many as your materials allow. The bar at the bottom of the menu shows how many that is.

- The crafting time is that of one piece (configurable).
- Skill XP is given for every piece (configurable).
- If you close the game mid-craft, the batch is remembered.
- Cancelling a craft loses the materials, as in the game.
- The mod does not add anything to your save file. A batch in progress is kept in a small file in `BepInEx/config`.

Works on its own. If you also use Bank Inventory, its bar at the top of the menu takes materials from the bank; the batch amount is chosen separately with PageUp / PageDown.

## Install
Requires Obenseuer with BepInEx 6 (x64). Extract the release zip into the Obenseuer folder.

## Config
`BepInEx/config/com.juanberta.obenseuer.batchfurniturecraft.cfg`: General (Enabled), Keys (MoreKey, LessKey, CraftAllKey), Amount (BigStep 5, MaxAmount 99), Time (ExtraTimePercent: 0 = the whole batch takes one craft's time, 100 = no time saved), Skills (XpForEachPiece), Interface (ShowOverlay).

## Building
`dotnet build -c Release` (references the DLLs of your own game install; set `ObenseuerDir` if it is not in the default Steam folder).

## Made with AI
This mod was written with the assistance of AI (Claude by Anthropic) under my direction.
