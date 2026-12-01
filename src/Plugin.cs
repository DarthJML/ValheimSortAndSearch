using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace DarthJML.SortAndSearch
{
    public enum RecipeSortMode
    {
        Smart,
        Health,
        Stamina,
        Eitr,
        Name,
        Vanilla
    }

    public enum SearchAvailabilityMode
    {
        AllChestsAndInventory,
        CrateOnly,
        AllChestsOnly,
        InventoryOnly
    }

    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class SortAndSearchPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.darthjml.sortandsearch";
        public const string PluginName = "SortAndSearch";
        public const string PluginVersion = "1.0.0";

        internal static SortAndSearchPlugin Instance;
        internal static ManualLogSource Log;

        // General
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<bool> DebugLog;

        // Recipe Sorting & Filtering
        public static ConfigEntry<bool> RecipeSortEnabled;
        public static ConfigEntry<RecipeSortMode> ActiveRecipeSortMode;
        public static ConfigEntry<bool> CraftableFirst;
        public static ConfigEntry<bool> ShowFoodBadges;
        public static ConfigEntry<bool> RecipeSearchEnabled;

        // Base-Wide Storage Search & Pull
        public static ConfigEntry<bool> BaseSearchEnabled;
        public static ConfigEntry<float> SearchRadius;
        public static ConfigEntry<SearchAvailabilityMode> SearchAvailability;
        public static ConfigEntry<bool> AutoOpenOnCybercrate;
        public static ConfigEntry<bool> AutoOpenOnAnyChest;
        public static ConfigEntry<KeyboardShortcut> ToggleSearchKey;
        public static ConfigEntry<int> KeepInChest;
        public static ConfigEntry<bool> ShowPingBeams;

        // Visual
        public static ConfigEntry<float> CyberGlowIntensity;
        public static ConfigEntry<string> CyberColor;
        public static ConfigEntry<string> CyberEffect;
        public static ConfigEntry<float> CyberSpeed;

        internal static readonly Color DefaultCyan = new Color(0.36f, 0.94f, 1.0f, 1.0f);

        internal static readonly string[] ColorPresets =
            { "Cyan", "Gold", "Green", "Purple", "Red", "Blue", "Orange", "Pink", "White" };

        internal static string ActiveEffectMode()
        {
            string eff = (CyberEffect?.Value ?? "").Trim();
            string col = (CyberColor?.Value ?? "").Trim();
            if (col.Equals("Rainbow", StringComparison.OrdinalIgnoreCase)) return "Rainbow";
            if (col.Equals("Aurora", StringComparison.OrdinalIgnoreCase)) return "Aurora";
            if (eff.Equals("Rainbow", StringComparison.OrdinalIgnoreCase)) return "Rainbow";
            if (eff.Equals("Aurora", StringComparison.OrdinalIgnoreCase)) return "Aurora";
            if (eff.Equals("Solid", StringComparison.OrdinalIgnoreCase)) return "Solid";
            return "Pulse";
        }

        internal static bool IsAnimatedColorMode()
        {
            string eff = ActiveEffectMode();
            return eff == "Rainbow" || eff == "Aurora";
        }

        internal static float GetPulseFactor()
        {
            string eff = ActiveEffectMode();
            if (eff == "Solid") return 1f;
            float speed = CyberSpeed != null ? Mathf.Clamp(CyberSpeed.Value, 0.2f, 3f) : 1f;
            float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.6f * speed);
            if (eff == "Pulse") return 0.35f + 0.85f * wave;
            return 0.78f + 0.26f * wave;
        }

        internal static string CurrentColorLabel()
        {
            string raw = (CyberColor?.Value ?? "").Trim();
            return raw.Length == 0 ? "Cyan" : raw;
        }

        internal static Color ParseStaticColor(string raw)
        {
            string key = (raw ?? "").Trim();
            if (key.Length == 0 ||
                key.Equals("Cyan", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("CyberCyan", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("Default", StringComparison.OrdinalIgnoreCase))
                return DefaultCyan;
            if (key.Equals("Vanilla", StringComparison.OrdinalIgnoreCase)) return new Color(1.00f, 0.71f, 0.33f, 1f);
            if (key.Equals("Gold", StringComparison.OrdinalIgnoreCase)) return new Color(1.00f, 0.78f, 0.27f, 1f);
            if (key.Equals("Green", StringComparison.OrdinalIgnoreCase)) return new Color(0.23f, 1.00f, 0.48f, 1f);
            if (key.Equals("Purple", StringComparison.OrdinalIgnoreCase)) return new Color(0.76f, 0.36f, 1.00f, 1f);
            if (key.Equals("Red", StringComparison.OrdinalIgnoreCase)) return new Color(1.00f, 0.25f, 0.25f, 1f);
            if (key.Equals("Blue", StringComparison.OrdinalIgnoreCase)) return new Color(0.24f, 0.55f, 1.00f, 1f);
            if (key.Equals("Orange", StringComparison.OrdinalIgnoreCase)) return new Color(1.00f, 0.53f, 0.15f, 1f);
            if (key.Equals("Pink", StringComparison.OrdinalIgnoreCase)) return new Color(1.00f, 0.36f, 0.78f, 1f);
            if (key.Equals("White", StringComparison.OrdinalIgnoreCase)) return Color.white;

            string html = key.StartsWith("#", StringComparison.Ordinal) ? key : "#" + key;
            if (ColorUtility.TryParseHtmlString(html, out Color parsed))
            {
                parsed.a = 1f;
                return parsed;
            }
            return DefaultCyan;
        }

        private static Color EvaluateAurora(float t)
        {
            float p = Mathf.Repeat(t, 3f);
            Color cCyan = new Color(0.18f, 0.94f, 1.00f, 1f);
            Color cGreen = new Color(0.20f, 1.00f, 0.52f, 1f);
            Color cPurple = new Color(0.72f, 0.34f, 1.00f, 1f);
            if (p < 1f) return Color.Lerp(cCyan, cGreen, Mathf.SmoothStep(0f, 1f, p));
            if (p < 2f) return Color.Lerp(cGreen, cPurple, Mathf.SmoothStep(0f, 1f, p - 1f));
            return Color.Lerp(cPurple, cCyan, Mathf.SmoothStep(0f, 1f, p - 2f));
        }

        internal static Color GetAccentColor()
        {
            float speed = CyberSpeed != null ? Mathf.Clamp(CyberSpeed.Value, 0.2f, 3f) : 1f;
            string eff = ActiveEffectMode();
            if (eff == "Rainbow")
                return Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.16f * speed, 1f), 0.90f, 1f);
            if (eff == "Aurora")
                return EvaluateAurora(Time.unscaledTime * 0.35f * speed);
            return ParseStaticColor(CyberColor?.Value);
        }

        internal static readonly List<Container> Containers = new List<Container>();
        internal static int FocusGraceFrames;

        private Harmony _harmony;

        void Awake()
        {
            Instance = this;
            Log = Logger;

            RecipeSorter.ValidateReflection();

            // General
            Enabled = Config.Bind("General", "Enabled", true,
                "Master switch for Sort & Search.");
            DebugLog = Config.Bind("General", "Debug", false,
                "Write detailed logs for recipe sorting, base scans, UI init, and item pulls.");

            // Recipes
            RecipeSortEnabled = Config.Bind("Recipes", "SortEnabled", true,
                "Sort crafting and cooking recipes cleanly (Health/Stamina/Eitr food grouping, gear categories, etc.).");
            ActiveRecipeSortMode = Config.Bind("Recipes", "SortMode", RecipeSortMode.Smart,
                "Active recipe sort mode: Smart (groups foods by HP/Stam/Eitr and gear by type), Health, Stamina, Eitr, Name, or Vanilla.");
            CraftableFirst = Config.Bind("Recipes", "CraftableFirst", true,
                "Keep recipes you can craft right now at the top of the list.");
            ShowFoodBadges = Config.Bind("Recipes", "ShowFoodBadges", true,
                "Show compact color-coded stat badges ([HP], [ST], [EI]) on food recipes so you can tell food types apart at a glance.");
            RecipeSearchEnabled = Config.Bind("Recipes", "SearchBarEnabled", true,
                "Show a live search/filter bar inside the Craft & Upgrade tabs (matches item names, food stats, and ingredients).");

            // Base Search & Pull
            BaseSearchEnabled = Config.Bind("BaseSearch", "Enabled", true,
                "Add a native Valheim 'Search' tab beside Craft/Upgrade to search all nearby chests and pull items straight to your Bag or open Cybercrate/chest.");
            SearchRadius = Config.Bind("BaseSearch", "Radius", 32f,
                new ConfigDescription(
                    "How far (meters) to scan for chests. One floor tile = 2 m, so 32 m = 16 tiles (matches Robotic Inbox & AutoTorch).",
                    new AcceptableValueRange<float>(4f, 64f)));
            SearchAvailability = Config.Bind("BaseSearch", "Availability", SearchAvailabilityMode.AllChestsAndInventory,
                "Where the Search tab is shown: AllChestsAndInventory (anywhere while inventory or any chest is open), CrateOnly (only when a Robotic Inbox / Cybercrate is open), AllChestsOnly (when any chest is open), or InventoryOnly.");
            AutoOpenOnCybercrate = Config.Bind("BaseSearch", "AutoOpenOnCybercrate", true,
                "Automatically switch to the Search tab whenever you open a Robotic Inbox (Cybercrate).");
            AutoOpenOnAnyChest = Config.Bind("BaseSearch", "AutoOpenOnAnyChest", false,
                "Automatically switch to the Search tab whenever you open any regular chest.");
            ToggleSearchKey = Config.Bind("BaseSearch", "ToggleKey", new KeyboardShortcut(KeyCode.F6),
                "Hotkey to toggle the Search tab while your inventory or a chest is open.");
            KeepInChest = Config.Bind("BaseSearch", "KeepInChest", 1,
                new ConfigDescription(
                    "Default number of each item to leave behind in source chests when pulling, so Robotic Inbox (Cybercrate) keeps remembering which chest holds that item. Can be toggled live inside the Search tab.",
                    new AcceptableValueRange<int>(0, 500)));
            ShowPingBeams = Config.Bind("BaseSearch", "ShowPingBeams", true,
                "Allow the Ping button to place a temporary glowing cyan marker beam on chests holding a searched item.");

            // Visual
            CyberGlowIntensity = Config.Bind("Visual", "CyberGlowIntensity", 1.0f,
                new ConfigDescription(
                    "Strength of the Cybercrate rune glow on the Search tab and search boxes (0 = off, 1 = subtle default, 2 = bright).",
                    new AcceptableValueRange<float>(0f, 2f)));
            CyberColor = Config.Bind("Visual", "CyberColor", "Cyan",
                "Accent color for the Search tab glow, highlights, and Ping beams. Presets: Cyan, Gold, Green, Purple, Red, Blue, Orange, Pink, White, or any #RRGGBB hex code (matches Robotic Inbox & AutoTorch). Client-only, applies live.");
            CyberColor.SettingChanged += (_, __) => SearchUI.RefreshAccentColor();
            CyberEffect = Config.Bind("Visual", "CyberEffect", "Pulse",
                "Animation mode for the Search tab glow and Ping beams: Solid, Pulse (breathing), Rainbow (RGB cycle), or Aurora (Northern Lights). Client-only, applies live.");
            CyberEffect.SettingChanged += (_, __) => SearchUI.RefreshAccentColor();
            CyberSpeed = Config.Bind("Visual", "CyberSpeed", 1f,
                new ConfigDescription(
                    "Animation speed multiplier for Pulse, Rainbow, and Aurora effects (0.2 = very slow, 1 = normal, 3 = fast). Client-only.",
                    new AcceptableValueRange<float>(0.2f, 3f)));
            CyberSpeed.SettingChanged += (_, __) => SearchUI.RefreshAccentColor();

            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll();

            Logger.LogInfo($"{PluginName} v{PluginVersion} loaded (native Valheim UI, pairs with RoboticInbox / Cybercrate & AutoTorch).");
        }

        void Update()
        {
            if (!Enabled.Value) return;
            if (FocusGraceFrames > 0) FocusGraceFrames--;
            BaseSearchEngine.TickPings(Time.deltaTime);
            SearchUI.Tick();
        }

        void OnGUI()
        {
            if (!Enabled.Value) return;
            // Only lightweight world-space floating labels for active 3D chest pings.
            // All menus, tabs, search inputs, and buttons are native Valheim uGUI.
            BaseSearchEngine.DrawPingLabels();
        }

        void OnDestroy()
        {
            BaseSearchEngine.ClearPings();
            SearchUI.DestroyUI();
            _harmony?.UnpatchSelf();
        }
    }

    [HarmonyPatch(typeof(Container), "Awake")]
    internal static class Container_Awake_Patch
    {
        static void Postfix(Container __instance)
        {
            if (__instance != null && __instance.GetInventory() != null)
            {
                SortAndSearchPlugin.Containers.Add(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(Chat), nameof(Chat.HasFocus))]
    internal static class Chat_HasFocus_Patch
    {
        // The inventory, player input, and minimap all check chat focus before handling shortcuts.
        static void Postfix(ref bool __result)
        {
            if (SortAndSearchPlugin.Enabled.Value &&
                (SearchUI.IsTextInputFocused || SortAndSearchPlugin.FocusGraceFrames > 0))
            {
                __result = true;
            }
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "Awake")]
    internal static class InventoryGui_Awake_Patch
    {
        static void Postfix(InventoryGui __instance)
        {
            if (!SortAndSearchPlugin.Enabled.Value) return;
            try { SearchUI.Initialize(__instance); }
            catch (Exception e) { SortAndSearchPlugin.Log.LogError($"SortAndSearch: UI init failed: {e}"); }
        }
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Show))]
    internal static class InventoryGui_Show_Patch
    {
        static void Postfix(InventoryGui __instance, Container container)
        {
            if (!SortAndSearchPlugin.Enabled.Value) return;
            try { SearchUI.OnInventoryShow(__instance, container); }
            catch (Exception e) { SortAndSearchPlugin.Log.LogError($"SortAndSearch: OnInventoryShow error: {e}"); }
        }
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Hide))]
    internal static class InventoryGui_Hide_Patch
    {
        static void Postfix()
        {
            if (!SortAndSearchPlugin.Enabled.Value) return;
            SearchUI.OnInventoryHide();
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "UpdateCraftingPanel")]
    internal static class InventoryGui_UpdateCraftingPanel_Patch
    {
        static void Postfix(InventoryGui __instance)
        {
            if (!SortAndSearchPlugin.Enabled.Value) return;
            SearchUI.OnUpdateCraftingPanel(__instance);
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "UpdateRecipe")]
    internal static class InventoryGui_UpdateRecipe_Patch
    {
        static void Postfix(InventoryGui __instance)
        {
            if (!SortAndSearchPlugin.Enabled.Value) return;
            SearchUI.OnUpdateRecipe(__instance);
        }
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.OnTabCraftPressed))]
    internal static class InventoryGui_OnTabCraftPressed_Patch
    {
        static void Prefix(InventoryGui __instance)
        {
            if (!SortAndSearchPlugin.Enabled.Value) return;
            SearchUI.SetSearchTabActive(__instance, false, refreshRecipes: false);
        }
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.OnTabUpgradePressed))]
    internal static class InventoryGui_OnTabUpgradePressed_Patch
    {
        static void Prefix(InventoryGui __instance)
        {
            if (!SortAndSearchPlugin.Enabled.Value) return;
            SearchUI.SetSearchTabActive(__instance, false, refreshRecipes: false);
        }
    }
}
