# Obenseuer Batch Furniture Craft (BepInEx 6)

Craft several pieces of furniture in one go at a furniture crafting table.

Open a furniture crafting table, select a blueprint, press **PageUp / PageDown** to choose how many (hold Shift to step by 5), then press **Craft** once. The table crafts them one after another.

**Craft all:** press **Ctrl + PageUp** to craft the selected blueprint again and again until the materials run out.

Every craft is the game's own: materials are taken one craft at a time, crafting time passes, the tiredness check applies and the crafting skill gains XP. The mod only presses Craft again when one finishes. The batch ends when you cancel, close the menu, pick another blueprint, run out of materials or get too tired to keep crafting. A notification says how many were made.

## Install
Extract into the Obenseuer folder (BepInEx 6 required).

## Config
`BepInEx/config/com.juanberta.obenseuer.batchfurniturecraft.cfg`: General (Enabled), Keys (MoreKey PageUp, LessKey PageDown, CraftAllKey Ctrl+PageUp), Amount (BigStep 5, MaxAmount 99), Interface (ShowOverlay).
