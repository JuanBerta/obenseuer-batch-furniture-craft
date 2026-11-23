# Obenseuer Batch Furniture Craft (BepInEx 6)

Craft several pieces of furniture in **one crafting session**: the time of a single craft (for example 1 hour in-game), the materials for all of them taken when you start, all the furniture delivered when it finishes.

Open a furniture crafting table, select a blueprint, press **PageUp / PageDown** to choose how many (hold Shift to step by 5), then press **Craft** once. Or press **Ctrl + PageUp** to craft as many as your materials allow.

The game's own Craft makes the first piece; the mod takes the materials for the rest at the start and adds the rest of the furniture when the session ends. Skill XP is given for every piece (config). If you close the game mid-craft the batch is remembered. Cancelling a craft loses the materials, as in the game.

## Install
Extract into the Obenseuer folder (BepInEx 6 required).

## Config
`BepInEx/config/com.juanberta.obenseuer.batchfurniturecraft.cfg`: General (Enabled), Keys (MoreKey PageUp, LessKey PageDown, CraftAllKey Ctrl+PageUp), Amount (BigStep 5, MaxAmount 99), Time (ExtraTimePercent 0 = the whole batch takes one craft's time, 100 = no time saved), Skills (XpForEachPiece), Interface (ShowOverlay).
