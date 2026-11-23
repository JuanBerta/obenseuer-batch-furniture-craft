using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using BepInEx.Unity.Mono.Configuration;
using HarmonyLib;
using UnityEngine;

namespace BatchFurnitureCraftMod
{
	/// <summary>
	/// Batch Furniture Craft: pick how many of a furniture blueprint to craft (or "all the materials allow"), press Craft once,
	/// and they are all made in ONE crafting session: the time of a single craft, the materials of all of them taken at the start,
	/// all the furniture delivered at the end. The game's own Craft does the first one; this takes the materials for the rest
	/// and adds the rest of the furniture when the session finishes.
	/// </summary>
	[BepInPlugin(Guid, "Obenseuer Batch Furniture Craft", Version)]
	public class BatchCraftPlugin : BaseUnityPlugin
	{
		public const string Guid = "com.juanberta.obenseuer.batchfurniturecraft";
		public const string Version = "2.0.0";

		internal static BatchCraftPlugin Instance;
		internal static ManualLogSource Log;
		internal static ConfigEntry<bool> Enabled, ShowOverlay, XpForEach;
		internal static ConfigEntry<KeyboardShortcut> MoreKey, LessKey, CraftAllKey;
		internal static ConfigEntry<int> BigStep, MaxAmount, ExtraTime;

		internal static int Amount = 1;            // what the player picked
		internal static bool PendingAll;           // Craft all key pressed: use the most the materials allow
		private static int pendingCount = 1;       // size of the batch the Craft call in progress will make
		private static string pendingTable;
		private static bool inDone;

		// batches in progress, per table (kept in a small file so closing the game mid-craft does not lose the extras)
		private static readonly Dictionary<string, int> active = new Dictionary<string, int>();
		private static string FilePath { get { return Path.Combine(Paths.ConfigPath, "com.juanberta.obenseuer.batchfurniturecraft.active.txt"); } }

		private static readonly PropertyInfo shopUiProp = AccessTools.Property(typeof(ShopController), "ShopUI");

		private ShopBaseUI overlayUi;
		private float nextLook;
		private GUIStyle box, label;
		private Texture2D bg;

		private void Awake()
		{
			Instance = this;
			Log = Logger;
			Enabled = Config.Bind("General", "Enabled", true, "Batch crafting at furniture crafting tables.");
			MoreKey = Config.Bind("Keys", "MoreKey", new KeyboardShortcut(KeyCode.PageUp), "In the furniture crafting menu: craft one more of the selected blueprint in the same session. Hold Shift for a bigger step.");
			LessKey = Config.Bind("Keys", "LessKey", new KeyboardShortcut(KeyCode.PageDown), "In the furniture crafting menu: craft one less. Hold Shift for a bigger step.");
			CraftAllKey = Config.Bind("Keys", "CraftAllKey", new KeyboardShortcut(KeyCode.PageUp, KeyCode.LeftControl), "In the furniture crafting menu: start crafting as many of the selected blueprint as your materials allow, all in one session.");
			BigStep = Config.Bind("Amount", "BigStep", 5, new ConfigDescription("Step used while Shift is held.", new AcceptableValueRange<int>(2, 50)));
			MaxAmount = Config.Bind("Amount", "MaxAmount", 99, new ConfigDescription("Most you can craft in one session.", new AcceptableValueRange<int>(1, 999)));
			ExtraTime = Config.Bind("Time", "ExtraTimePercent", 0, new ConfigDescription("Extra crafting time for each additional piece, as a percentage of one craft's time. 0 = the whole batch takes the time of a single craft; 100 = no time saved.", new AcceptableValueRange<int>(0, 100)));
			XpForEach = Config.Bind("Skills", "XpForEachPiece", true, "Give the crafting skill XP for every piece in the batch, as if you had crafted them one by one.");
			ShowOverlay = Config.Bind("Interface", "ShowOverlay", true, "Show the 'Craft x N' bar at the bottom of the furniture crafting menu.");
			LoadActive();
			try
			{
				var h = new Harmony(Guid);
				Patch(h, "Craft", nameof(CraftPrefix), nameof(CraftPostfix), null);
				Patch(h, "OnCraftingDone", nameof(DonePrefix), nameof(DonePostfix), nameof(DoneFinalizer));
				Patch(h, "StopCrafting", nameof(StopPrefix), null, null);
			}
			catch (Exception e) { Logger.LogError("Patching failed: " + e); }
			Logger.LogInfo("Obenseuer Batch Furniture Craft " + Version + " loaded.");
		}

		private void Patch(Harmony h, string method, string prefix, string postfix, string finalizer)
		{
			MethodInfo m = AccessTools.Method(typeof(ShopBaseUI), method);
			if (m == null) { Logger.LogWarning("ShopBaseUI." + method + " not found: batch crafting may not work."); return; }
			h.Patch(m,
				prefix: prefix != null ? new HarmonyMethod(typeof(BatchCraftPlugin), prefix) : null,
				postfix: postfix != null ? new HarmonyMethod(typeof(BatchCraftPlugin), postfix) : null,
				finalizer: finalizer != null ? new HarmonyMethod(typeof(BatchCraftPlugin), finalizer) : null);
		}

		// ---- persistence ----

		private static void LoadActive()
		{
			try
			{
				if (!File.Exists(FilePath)) return;
				foreach (string line in File.ReadAllLines(FilePath))
				{
					int i = line.LastIndexOf('\t');
					int n;
					if (i > 0 && int.TryParse(line.Substring(i + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) active[line.Substring(0, i)] = n;
				}
			}
			catch (Exception e) { Log.LogWarning("Could not read the batch file: " + e.Message); }
		}

		private static void SaveActive()
		{
			try
			{
				var lines = new List<string>();
				foreach (var kv in active) lines.Add(kv.Key + "\t" + kv.Value.ToString(CultureInfo.InvariantCulture));
				File.WriteAllLines(FilePath, lines.ToArray());
			}
			catch (Exception e) { Log.LogWarning("Could not write the batch file: " + e.Message); }
		}

		private static string TableKey(BaseCrafting table)
		{
			if (table == null) return null;
			Vector3 p = table.transform.position;
			return table.gameObject.scene.name + "@" + Mathf.RoundToInt(p.x * 10f) + "," + Mathf.RoundToInt(p.y * 10f) + "," + Mathf.RoundToInt(p.z * 10f);
		}

		// ---- materials ----

		private static TaskItemBlueprint Selected(ShopBaseUI ui)
		{
			try { return ui != null && ui.currentSelection != null ? ui.currentSelection.buildObject.taskItem as TaskItemBlueprint : null; }
			catch (Exception) { return null; }
		}

		private static BuildingSystem.FurnitureInfo FirstOwned(Furniture.ReseourceItem r)
		{
			if (r.furniture != null) return BuildingSystem.instance.GetFurniture(r.furniture);
			if (r.furnitureGroup != null)
				foreach (Furniture f in r.furnitureGroup.furnitures)
				{
					var info = BuildingSystem.instance.GetFurniture(f);
					if (info != null) return info;   // the same one the game's Craft takes from
				}
			return null;
		}

		private static bool Has(TaskItemBlueprint bp, int n)
		{
			foreach (Furniture.ReseourceItem r in bp.resourceItems)
			{
				int need = r.amount * n;
				if (r.furniture != null || r.furnitureGroup != null)
				{
					var info = FirstOwned(r);
					if (info == null || info.amount < need) return false;
				}
				else if (r.item.Item.GetMetaOfType<OS.Items.ItemAmmodata>() != null)
				{
					if (Inventory.instance.FindAndGetTotalAmmo(r.item.ID) < need) return false;
				}
				else if (!Inventory.instance.CheckForItem(r.item.ID, need)) return false;
			}
			return true;
		}

		/// <summary>How many crafts the materials allow, up to the cap.</summary>
		private static int Affordable(TaskItemBlueprint bp, int cap)
		{
			int n = 0;
			while (n < cap && Has(bp, n + 1)) n++;
			return n;
		}

		private static void TakeExtra(TaskItemBlueprint bp, int extraCrafts)
		{
			foreach (Furniture.ReseourceItem r in bp.resourceItems)
			{
				int amount = r.amount * extraCrafts;
				if (r.furniture != null || r.furnitureGroup != null)
				{
					var info = FirstOwned(r);
					if (info != null) BuildingSystem.instance.RemoveFurniture(info, amount);
				}
				else if (r.item.Item.GetMetaOfType<OS.Items.ItemAmmodata>() != null)
				{
					for (int j = 0; j < amount; j++) Inventory.instance.FindAndChangeItemAmmo(r.item.ID);
				}
				else Inventory.instance.RemoveItems(r.item.ID, amount);
			}
		}

		// ---- the game's Craft button ----

		private static void CraftPrefix(ShopBaseUI __instance)
		{
			pendingCount = 1;
			pendingTable = null;
			if (!Enabled.Value) return;
			try
			{
				TaskItemBlueprint bp = Selected(__instance);
				if (bp == null || __instance.CurrentCrafting == null) return;
				int want = PendingAll ? MaxAmount.Value : Amount;
				if (want <= 1 && !PendingAll) return;
				int n = Affordable(bp, want);
				if (n > 1) { pendingCount = n; pendingTable = TableKey(__instance.CurrentCrafting); }
			}
			catch (Exception e) { Log.LogWarning("Batch check failed: " + e.Message); }
			finally { PendingAll = false; }
		}

		private static void CraftPostfix(ShopBaseUI __instance)
		{
			int n = pendingCount;
			string key = pendingTable;
			pendingCount = 1; pendingTable = null;
			if (n <= 1 || key == null || !__instance.IsCrafting()) return;
			try
			{
				TaskItemBlueprint bp = __instance.CurrentCrafting.currentBlueprint;
				if (bp == null) return;
				TakeExtra(bp, n - 1);
				if (ExtraTime.Value > 0) __instance.CurrentCrafting.craftingLength *= 1f + (n - 1) * ExtraTime.Value / 100f;
				active[key] = n;
				SaveActive();
				Notify("Batch started", n + " x " + Name(bp) + " in one session.");
			}
			catch (Exception e) { Log.LogWarning("Batch start failed: " + e.Message); }
		}

		private static string Name(TaskItemBlueprint bp)
		{
			try { return bp.result != null ? bp.result.title : "furniture"; } catch (Exception) { return "furniture"; }
		}

		// ---- finishing / cancelling ----

		private static void DonePrefix(ShopBaseUI __instance, ref int __state)
		{
			inDone = true;
			__state = 0;
			try { int n; if (active.TryGetValue(TableKey(__instance.CurrentCrafting) ?? "", out n)) __state = n; } catch (Exception) { }
		}

		private static void DoneFinalizer() { inDone = false; }

		private static void DonePostfix(ShopBaseUI __instance, TaskItemBlueprint blueprint, int __state)
		{
			if (__state <= 1) return;
			try
			{
				active.Remove(TableKey(__instance.CurrentCrafting) ?? "");
				SaveActive();
				int extra = __state - 1;
				if (blueprint != null && blueprint.result != null)
				{
					GameObject saved;
					BuildingSystem.instance.AddFurniture(blueprint.result, null, out saved, blueprint.Amount * extra);
					if (XpForEach.Value && blueprint.skill != PlayerStats.PlayerSkillType.None)
						for (int i = 0; i < extra; i++) PlayerStats.instance.SkillSuccess(blueprint.skill, 0.1f, false, 1f, (int)blueprint.GetProcessTime());
					Notify("Batch done", "Crafted " + __state + " x " + Name(blueprint) + ".");
				}
			}
			catch (Exception e) { Log.LogWarning("Batch finish failed: " + e.Message); }
		}

		private static void StopPrefix(ShopBaseUI __instance, bool cancel)
		{
			// a cancel that is not the game finishing a craft: the extras are lost with the rest of the materials, as in the game
			if (!cancel || inDone) return;
			try { if (active.Remove(TableKey(__instance.CurrentCrafting) ?? "")) SaveActive(); } catch (Exception) { }
		}

		private static void Notify(string title, string text)
		{
			try { if (Notifications.instance != null) Notifications.instance.CreateNotification(title, text); }
			catch (Exception) { }
		}

		// ---- amount keys and the bar ----

		private ShopBaseUI MenuUi()
		{
			if (Time.unscaledTime < nextLook) return overlayUi;
			nextLook = Time.unscaledTime + 0.5f;
			overlayUi = null;
			try
			{
				if (ShopController.instance == null || !ShopController.instance.menuIsOpen || shopUiProp == null) return null;
				var ui = shopUiProp.GetValue(ShopController.instance, null) as ShopBaseUI;
				if (ui != null && ui.CurrentCrafting is FurnitureCrafting) overlayUi = ui;
			}
			catch (Exception) { }
			return overlayUi;
		}

		private void Update()
		{
			if (!Enabled.Value) return;
			ShopBaseUI ui = MenuUi();
			if (ui == null || ui.IsCrafting()) return;
			bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
			int step = shift ? BigStep.Value : 1;
			if (CraftAllKey.Value.IsDown())
			{
				if (Selected(ui) == null || ui.currentSelection.shopSlotType != BuildingSystemShopSlot.ShopSlotType.ShopSlot) return;
				PendingAll = true;
				try { ui.InfoButtonPressed(); } catch (Exception e) { Log.LogWarning("Craft all failed: " + e.Message); }
				PendingAll = false;
			}
			else if (MoreKey.Value.IsDown()) Amount = Mathf.Min(MaxAmount.Value, Amount + step);
			else if (LessKey.Value.IsDown()) Amount = Mathf.Max(1, Amount - step);
		}

		private void OnGUI()
		{
			if (!Enabled.Value || !ShowOverlay.Value) return;
			ShopBaseUI ui = overlayUi;
			if (ui == null || ShopController.instance == null || !ShopController.instance.menuIsOpen) return;
			TaskItemBlueprint bp = Selected(ui);
			if (bp == null) return;
			if (box == null)
			{
				bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.08f, 0.88f)); bg.Apply();
				box = new GUIStyle(GUI.skin.box) { normal = { background = bg } };
				label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold };
				label.normal.textColor = new Color(0.95f, 0.9f, 0.75f);
			}
			string text;
			int running;
			if (ui.IsCrafting())
				text = active.TryGetValue(TableKey(ui.CurrentCrafting) ?? "", out running) ? "Batch of " + running + " in progress" : "Crafting";
			else
			{
				int can = Affordable(bp, MaxAmount.Value);
				text = "Craft x" + Mathf.Min(Amount, Mathf.Max(1, can)) + " in one session (can make " + can + ")   [" + MoreKey.Value + " / " + LessKey.Value + ", Shift = " + BigStep.Value + "]   All: " + CraftAllKey.Value;
			}
			float w = 700f, h = 34f;
			Rect r = new Rect((Screen.width - w) / 2f, Screen.height - h - 28f, w, h);
			GUI.Box(r, GUIContent.none, box);
			GUI.Label(r, text, label);
		}
	}
}
