using System;
using System.Collections;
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
	/// Batch Furniture Craft: pick how many of a furniture blueprint to craft at a furniture crafting table, press Craft once,
	/// and the table crafts them one after another. Every craft is the game's own (materials taken one craft at a time,
	/// crafting time, tiredness check, skill XP), so this only presses Craft again when one finishes. Cancel, close the menu,
	/// change blueprint or run out of materials and the batch ends.
	/// </summary>
	[BepInPlugin(Guid, "Obenseuer Batch Furniture Craft", Version)]
	public class BatchCraftPlugin : BaseUnityPlugin
	{
		public const string Guid = "com.juanberta.obenseuer.batchfurniturecraft";
		public const string Version = "1.1.0";

		internal static BatchCraftPlugin Instance;
		internal static ManualLogSource Log;
		internal static ConfigEntry<bool> Enabled;
		internal static ConfigEntry<KeyboardShortcut> MoreKey, LessKey, CraftAllKey;
		internal static ConfigEntry<int> BigStep, MaxAmount;
		internal static ConfigEntry<bool> ShowOverlay;

		// batch state
		internal static int Amount = 1;      // what the player picked
		internal static int Remaining;       // crafts still to start after the current one
		internal static int Done;            // crafts finished in this batch
		internal static int Total;           // size of this batch
		internal static TaskItemBlueprint Blueprint;
		internal static ShopBaseUI Ui;
		internal static bool Ours, InDone, PendingAll, AllRun;

		private static readonly MethodInfo craft = AccessTools.Method(typeof(ShopBaseUI), "Craft");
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
			MoreKey = Config.Bind("Keys", "MoreKey", new KeyboardShortcut(KeyCode.PageUp), "In the furniture crafting menu: craft one more of the selected blueprint. Hold Shift for a bigger step.");
			LessKey = Config.Bind("Keys", "LessKey", new KeyboardShortcut(KeyCode.PageDown), "In the furniture crafting menu: craft one less. Hold Shift for a bigger step.");
			CraftAllKey = Config.Bind("Keys", "CraftAllKey", new KeyboardShortcut(KeyCode.PageUp, KeyCode.LeftControl), "In the furniture crafting menu: craft the selected blueprint again and again until the materials run out (or you cancel, get too tired or close the menu).");
			BigStep = Config.Bind("Amount", "BigStep", 5, new ConfigDescription("Step used while Shift is held.", new AcceptableValueRange<int>(2, 50)));
			MaxAmount = Config.Bind("Amount", "MaxAmount", 99, new ConfigDescription("Most you can queue in one batch.", new AcceptableValueRange<int>(1, 999)));
			ShowOverlay = Config.Bind("Interface", "ShowOverlay", true, "Show the 'Craft x N' bar at the bottom of the furniture crafting menu.");
			try
			{
				var h = new Harmony(Guid);
				Patch(h, "Craft", prefix: nameof(CraftPrefix), postfix: nameof(CraftPostfix));
				Patch(h, "OnCraftingDone", prefix: nameof(DonePrefix), postfix: nameof(DonePostfix), finalizer: nameof(DoneFinalizer));
				Patch(h, "StopCrafting", prefix: nameof(StopPrefix));
				Patch(h, "CloseMenu", prefix: nameof(ClosePrefix));
			}
			catch (Exception e) { Logger.LogError("Patching failed: " + e); }
			Logger.LogInfo("Obenseuer Batch Furniture Craft " + Version + " loaded.");
		}

		private void Patch(Harmony h, string method, string prefix = null, string postfix = null, string finalizer = null)
		{
			MethodInfo m = AccessTools.Method(typeof(ShopBaseUI), method);
			if (m == null) { Logger.LogWarning("ShopBaseUI." + method + " not found: batch crafting may not work."); return; }
			h.Patch(m,
				prefix: prefix != null ? new HarmonyMethod(typeof(BatchCraftPlugin), prefix) : null,
				postfix: postfix != null ? new HarmonyMethod(typeof(BatchCraftPlugin), postfix) : null,
				finalizer: finalizer != null ? new HarmonyMethod(typeof(BatchCraftPlugin), finalizer) : null);
		}

		// ---- the game's Craft button ----

		private static TaskItemBlueprint Selected(ShopBaseUI ui)
		{
			try { return ui != null && ui.currentSelection != null ? ui.currentSelection.buildObject.taskItem as TaskItemBlueprint : null; }
			catch (Exception) { return null; }
		}

		private static void CraftPrefix(ShopBaseUI __instance)
		{
			if (!Ours && Enabled.Value) { Remaining = 0; Done = 0; Total = 0; Blueprint = null; AllRun = false; }
		}

		private static void CraftPostfix(ShopBaseUI __instance)
		{
			if (!Enabled.Value) return;
			bool started = __instance.IsCrafting();
			if (Ours)
			{
				if (!started) EndBatch("not enough materials, or you are too tired");
				return;
			}
			bool all = PendingAll;
			PendingAll = false;
			if (started && all)
			{
				Ui = __instance;
				Blueprint = Selected(__instance);
				Total = 0;
				AllRun = true;
				Remaining = int.MaxValue;
				Done = 0;
				return;
			}
			if (started && Amount > 1)
			{
				Ui = __instance;
				Blueprint = Selected(__instance);
				Total = Amount;
				Remaining = Amount - 1;
				Done = 0;
			}
		}

		private static void DonePrefix() { InDone = true; }
		private static void DoneFinalizer() { InDone = false; }

		private static void DonePostfix(ShopBaseUI __instance)
		{
			if (Remaining <= 0 || Blueprint == null)
			{
				if (Total > 1 && Remaining <= 0 && Blueprint != null) Notify("Batch done", "Crafted " + (Done + 1) + " of " + Total + ".");
				Reset();
				return;
			}
			Done++;
			Instance.StartCoroutine(Next(__instance));
		}

		private static void StopPrefix(bool cancel)
		{
			// the player cancelled the craft in progress (not the game finishing one): the batch ends
			if (cancel && !InDone && Remaining > 0) { Notify("Batch cancelled", "Crafted " + CountText() + "."); Reset(); }
		}

		private static void ClosePrefix()
		{
			if (Remaining > 0) Notify("Batch cancelled", "Menu closed after " + CountText() + ".");
			Reset();
		}

		private static IEnumerator Next(ShopBaseUI ui)
		{
			yield return new WaitForSecondsRealtime(0.4f);   // the game refreshes the menu 0.2 s after a craft
			if (Remaining <= 0 || ui == null || ui != Ui) { Reset(); yield break; }
			if (ui.CurrentCrafting == null || ui.IsCrafting()) { Reset(); yield break; }
			if (Selected(ui) != Blueprint) { EndBatch("you changed blueprint"); yield break; }
			if (!Blueprint.PlayerHasResources()) { EndBatch("not enough materials"); yield break; }
			Remaining--;
			Ours = true;
			try { craft.Invoke(ui, null); }
			catch (Exception e) { Log.LogWarning("Craft failed: " + e.Message); Reset(); }
			finally { Ours = false; }
		}

		private static void EndBatch(string why)
		{
			if (Total > 1 || AllRun) Notify("Batch stopped", "Crafted " + CountText() + ": " + why + ".");
			Reset();
		}

		private static string CountText() { return AllRun ? Done.ToString() : Done + " of " + Total; }

		private static void Reset() { Remaining = 0; Done = 0; Total = 0; Blueprint = null; Ours = false; AllRun = false; PendingAll = false; }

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
			if (ui == null) return;
			if (Remaining > 0 || ui.IsCrafting()) return;   // the amount is fixed while a batch runs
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
			if (Selected(ui) == null) return;
			if (box == null)
			{
				bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.08f, 0.88f)); bg.Apply();
				box = new GUIStyle(GUI.skin.box) { normal = { background = bg } };
				label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold };
				label.normal.textColor = new Color(0.95f, 0.9f, 0.75f);
			}
			string text;
			if (AllRun && (Remaining > 0 || ui.IsCrafting())) text = "Craft all: crafting #" + (Done + 1);
			else if (Remaining > 0 || (Total > 1 && ui.IsCrafting())) text = "Batch: crafting " + (Done + 1) + " of " + Total;
			else text = "Craft x" + Amount + "   [" + MoreKey.Value + " / " + LessKey.Value + ", Shift = " + BigStep.Value + "]   Craft all: " + CraftAllKey.Value;
			float w = 560f, h = 34f;
			Rect r = new Rect((Screen.width - w) / 2f, Screen.height - h - 28f, w, h);
			GUI.Box(r, GUIContent.none, box);
			GUI.Label(r, text, label);
		}
	}
}
