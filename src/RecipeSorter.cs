using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace DarthJML.SortAndSearch
{
    internal enum FoodArchetype
    {
        None,
        Health,
        Stamina,
        Eitr,
        Balanced,
        MeadOrPotion
    }

    internal static class RecipeSorter
    {
        internal static string RecipeFilterText = "";
        internal static int LastMatchedCount;
        internal static int LastTotalCount;

        private static readonly FieldInfo AvailableRecipesField =
            AccessTools.Field(typeof(InventoryGui), "m_availableRecipes");
        private static readonly FieldInfo RecipeListBaseSizeField =
            AccessTools.Field(typeof(InventoryGui), "m_recipeListBaseSize");
        private static readonly MethodInfo UpdateCraftingPanelMethod =
            AccessTools.Method(typeof(InventoryGui), "UpdateCraftingPanel");

        private static readonly Type RecipeDataPairType =
            AccessTools.Inner(typeof(InventoryGui), "RecipeDataPair");
        private static readonly PropertyInfo PairRecipeProp =
            RecipeDataPairType != null ? AccessTools.Property(RecipeDataPairType, "Recipe") : null;
        private static readonly PropertyInfo PairItemDataProp =
            RecipeDataPairType != null ? AccessTools.Property(RecipeDataPairType, "ItemData") : null;
        private static readonly PropertyInfo PairElementProp =
            RecipeDataPairType != null ? AccessTools.Property(RecipeDataPairType, "InterfaceElement") : null;
        private static readonly PropertyInfo PairCanCraftProp =
            RecipeDataPairType != null ? AccessTools.Property(RecipeDataPairType, "CanCraft") : null;

        internal static void ValidateReflection()
        {
            if (AvailableRecipesField == null || UpdateCraftingPanelMethod == null ||
                RecipeDataPairType == null || PairRecipeProp == null || PairElementProp == null)
            {
                SortAndSearchPlugin.Log.LogWarning("SortAndSearch: one or more InventoryGui reflection targets were not found; recipe sorting may be degraded.");
            }
        }

        internal static void RefreshCraftingList()
        {
            var gui = InventoryGui.instance;
            if (gui == null || !InventoryGui.IsVisible() || UpdateCraftingPanelMethod == null) return;
            try
            {
                UpdateCraftingPanelMethod.Invoke(gui, new object[] { false });
                if (gui.m_recipeListScroll != null)
                {
                    gui.m_recipeListScroll.value = 1f;
                }
            }
            catch (Exception e)
            {
                if (SortAndSearchPlugin.DebugLog.Value)
                    SortAndSearchPlugin.Log.LogWarning($"SortAndSearch: RefreshCraftingList error: {e.Message}");
            }
        }

        internal static void CycleSortMode()
        {
            int next = ((int)SortAndSearchPlugin.ActiveRecipeSortMode.Value + 1) % Enum.GetValues(typeof(RecipeSortMode)).Length;
            SortAndSearchPlugin.ActiveRecipeSortMode.Value = (RecipeSortMode)next;
            RefreshCraftingList();
        }

        internal static FoodArchetype ClassifyFood(ItemDrop.ItemData.SharedData shared)
        {
            if (shared == null || shared.m_itemType != ItemDrop.ItemData.ItemType.Consumable)
                return FoodArchetype.None;

            float hp = shared.m_food;
            float st = shared.m_foodStamina;
            float ei = shared.m_foodEitr;

            if (hp <= 0f && st <= 0f && ei <= 0f)
                return FoodArchetype.MeadOrPotion;

            if (ei > 0f && ei >= hp && ei >= st)
                return FoodArchetype.Eitr;

            // Balanced if HP and Stamina are close (within 15%) and neither is zero
            float maxHs = Mathf.Max(hp, st);
            float minHs = Mathf.Min(hp, st);
            if (hp > 0f && st > 0f && (maxHs - minHs) <= maxHs * 0.15f)
                return FoodArchetype.Balanced;

            if (hp >= st)
                return FoodArchetype.Health;

            return FoodArchetype.Stamina;
        }

        internal static string GetFoodBadgeText(ItemDrop.ItemData.SharedData shared, bool richText)
        {
            var arch = ClassifyFood(shared);
            switch (arch)
            {
                case FoodArchetype.Health:
                    return richText
                        ? $" <color=#ff8a8a>[HP {Mathf.RoundToInt(shared.m_food)}]</color>"
                        : $"[HP {Mathf.RoundToInt(shared.m_food)}]";
                case FoodArchetype.Stamina:
                    return richText
                        ? $" <color=#ffe066>[ST {Mathf.RoundToInt(shared.m_foodStamina)}]</color>"
                        : $"[ST {Mathf.RoundToInt(shared.m_foodStamina)}]";
                case FoodArchetype.Eitr:
                    return richText
                        ? $" <color=#c59bff>[EI {Mathf.RoundToInt(shared.m_foodEitr)}]</color>"
                        : $"[EI {Mathf.RoundToInt(shared.m_foodEitr)}]";
                case FoodArchetype.Balanced:
                    return richText
                        ? $" <color=#9be59b>[BAL {Mathf.RoundToInt(shared.m_food)}/{Mathf.RoundToInt(shared.m_foodStamina)}]</color>"
                        : $"[BAL {Mathf.RoundToInt(shared.m_food)}/{Mathf.RoundToInt(shared.m_foodStamina)}]";
                case FoodArchetype.MeadOrPotion:
                    return richText
                        ? " <color=#7de0ff>[MEAD]</color>"
                        : "[MEAD]";
                default:
                    return "";
            }
        }

        internal static bool MatchesFilter(Recipe recipe, string rawQuery)
        {
            if (string.IsNullOrWhiteSpace(rawQuery)) return true;
            if (recipe == null || recipe.m_item == null || recipe.m_item.m_itemData == null) return false;

            var shared = recipe.m_item.m_itemData.m_shared;
            string locName = LocalizeSafe(shared.m_name);
            string prefabName = recipe.m_item.gameObject != null ? recipe.m_item.gameObject.name : "";
            var foodArch = ClassifyFood(shared);

            string[] tokens = rawQuery.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string token in tokens)
            {
                bool hit = false;

                if (ContainsIgnoreCase(locName, token) || ContainsIgnoreCase(prefabName, token))
                    hit = true;

                // Category/stat shortcut keywords
                if (!hit && foodArch != FoodArchetype.None)
                {
                    if (ContainsIgnoreCase("food", token) && foodArch != FoodArchetype.MeadOrPotion) hit = true;
                    else if ((ContainsIgnoreCase("health", token) || token.Equals("hp", StringComparison.OrdinalIgnoreCase)) && foodArch == FoodArchetype.Health) hit = true;
                    else if ((ContainsIgnoreCase("stamina", token) || token.Equals("stam", StringComparison.OrdinalIgnoreCase) || token.Equals("st", StringComparison.OrdinalIgnoreCase)) && foodArch == FoodArchetype.Stamina) hit = true;
                    else if ((ContainsIgnoreCase("eitr", token) || token.Equals("magic", StringComparison.OrdinalIgnoreCase)) && foodArch == FoodArchetype.Eitr) hit = true;
                    else if (ContainsIgnoreCase("balanced", token) && foodArch == FoodArchetype.Balanced) hit = true;
                    else if ((ContainsIgnoreCase("mead", token) || ContainsIgnoreCase("potion", token)) && foodArch == FoodArchetype.MeadOrPotion) hit = true;
                }

                if (!hit && MatchesItemTypeKeyword(shared.m_itemType, token))
                    hit = true;

                // Match required ingredients too (typing "iron" finds everything using Iron!)
                if (!hit && recipe.m_resources != null)
                {
                    for (int i = 0; i < recipe.m_resources.Length; i++)
                    {
                        var req = recipe.m_resources[i];
                        if (req?.m_resItem?.m_itemData?.m_shared == null) continue;
                        string resName = LocalizeSafe(req.m_resItem.m_itemData.m_shared.m_name);
                        string resPrefab = req.m_resItem.gameObject != null ? req.m_resItem.gameObject.name : "";
                        if (ContainsIgnoreCase(resName, token) || ContainsIgnoreCase(resPrefab, token))
                        {
                            hit = true;
                            break;
                        }
                    }
                }

                if (!hit) return false;
            }
            return true;
        }

        private static bool MatchesItemTypeKeyword(ItemDrop.ItemData.ItemType t, string token)
        {
            if (ContainsIgnoreCase("weapon", token) && IsWeapon(t)) return true;
            if (ContainsIgnoreCase("armor", token) && IsArmor(t)) return true;
            if (ContainsIgnoreCase("shield", token) && t == ItemDrop.ItemData.ItemType.Shield) return true;
            if ((ContainsIgnoreCase("ammo", token) || ContainsIgnoreCase("arrow", token) || ContainsIgnoreCase("bolt", token)) &&
                (t == ItemDrop.ItemData.ItemType.Ammo || t == ItemDrop.ItemData.ItemType.AmmoNonEquipable)) return true;
            if (ContainsIgnoreCase("tool", token) && t == ItemDrop.ItemData.ItemType.Tool) return true;
            return false;
        }

        private static bool IsWeapon(ItemDrop.ItemData.ItemType t) =>
            t == ItemDrop.ItemData.ItemType.OneHandedWeapon ||
            t == ItemDrop.ItemData.ItemType.TwoHandedWeapon ||
            t == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft ||
            t == ItemDrop.ItemData.ItemType.Bow ||
            t == ItemDrop.ItemData.ItemType.Attach_Atgeir ||
            t == ItemDrop.ItemData.ItemType.Torch;

        private static bool IsArmor(ItemDrop.ItemData.ItemType t) =>
            t == ItemDrop.ItemData.ItemType.Helmet ||
            t == ItemDrop.ItemData.ItemType.Chest ||
            t == ItemDrop.ItemData.ItemType.Legs ||
            t == ItemDrop.ItemData.ItemType.Shoulder ||
            t == ItemDrop.ItemData.ItemType.Hands;

        private static int GetSmartGroupRank(ItemDrop.ItemData.SharedData shared)
        {
            if (shared == null) return 999;

            if (shared.m_itemType == ItemDrop.ItemData.ItemType.Consumable)
            {
                switch (ClassifyFood(shared))
                {
                    case FoodArchetype.Health: return 10;
                    case FoodArchetype.Stamina: return 20;
                    case FoodArchetype.Eitr: return 30;
                    case FoodArchetype.Balanced: return 40;
                    default: return 50; // Meads / potions
                }
            }

            if (IsWeapon(shared.m_itemType)) return 100 + (int)shared.m_skillType;
            if (shared.m_itemType == ItemDrop.ItemData.ItemType.Shield) return 200;

            if (IsArmor(shared.m_itemType))
            {
                // Keep matching armor slots grouped cleanly
                switch (shared.m_itemType)
                {
                    case ItemDrop.ItemData.ItemType.Helmet: return 300;
                    case ItemDrop.ItemData.ItemType.Chest: return 301;
                    case ItemDrop.ItemData.ItemType.Legs: return 302;
                    case ItemDrop.ItemData.ItemType.Shoulder: return 303;
                    default: return 304;
                }
            }

            if (shared.m_itemType == ItemDrop.ItemData.ItemType.Ammo ||
                shared.m_itemType == ItemDrop.ItemData.ItemType.AmmoNonEquipable) return 400;

            if (shared.m_itemType == ItemDrop.ItemData.ItemType.Tool ||
                shared.m_itemType == ItemDrop.ItemData.ItemType.Utility ||
                shared.m_itemType == ItemDrop.ItemData.ItemType.Trinket) return 500;

            if (shared.m_itemType == ItemDrop.ItemData.ItemType.Material) return 600;

            return 700 + (int)shared.m_itemType;
        }

        private static float GetFoodPrimaryScore(ItemDrop.ItemData.SharedData shared)
        {
            if (shared == null) return 0f;
            switch (ClassifyFood(shared))
            {
                case FoodArchetype.Health: return shared.m_food * 100f + shared.m_foodStamina;
                case FoodArchetype.Stamina: return shared.m_foodStamina * 100f + shared.m_food;
                case FoodArchetype.Eitr: return shared.m_foodEitr * 100f + shared.m_food + shared.m_foodStamina;
                case FoodArchetype.Balanced: return (shared.m_food + shared.m_foodStamina + shared.m_foodEitr) * 100f;
                default: return 0f;
            }
        }

        private static int GetMaterialTierHint(Recipe recipe)
        {
            // Rough progression tier from primary metal/material in recipe so Bronze / Iron / Silver / Blackmetal / Carapace / Flametal cluster nicely
            if (recipe?.m_resources == null) return 0;
            int best = 0;
            foreach (var r in recipe.m_resources)
            {
                string n = r?.m_resItem?.gameObject?.name;
                if (string.IsNullOrEmpty(n)) continue;
                int tier = 0;
                if (n.IndexOf("Flametal", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("AskHide", StringComparison.OrdinalIgnoreCase) >= 0) tier = 80;
                else if (n.IndexOf("Carapace", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Eitr", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("ScaleHide", StringComparison.OrdinalIgnoreCase) >= 0) tier = 70;
                else if (n.IndexOf("BlackMetal", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("LinenThread", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("LoxPelt", StringComparison.OrdinalIgnoreCase) >= 0) tier = 60;
                else if (n.IndexOf("Silver", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("WolfPelt", StringComparison.OrdinalIgnoreCase) >= 0) tier = 50;
                else if (n.IndexOf("Iron", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Root", StringComparison.OrdinalIgnoreCase) >= 0) tier = 40;
                else if (n.IndexOf("Bronze", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("TrollHide", StringComparison.OrdinalIgnoreCase) >= 0) tier = 30;
                else if (n.IndexOf("Copper", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Tin", StringComparison.OrdinalIgnoreCase) >= 0) tier = 25;
                else if (n.IndexOf("Flint", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("DeerHide", StringComparison.OrdinalIgnoreCase) >= 0) tier = 20;
                else if (n.IndexOf("LeatherScraps", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Wood", StringComparison.OrdinalIgnoreCase) >= 0) tier = 10;
                if (tier > best) best = tier;
            }
            return best;
        }

        private struct EntryWrapper
        {
            public object RawPair;
            public Recipe Recipe;
            public ItemDrop.ItemData ItemData;
            public GameObject Element;
            public bool CanCraft;
            public ItemDrop.ItemData.SharedData Shared;
            public string LocalizedName;
            public int SmartGroup;
            public int TierHint;
            public float FoodPrimary;
        }

        internal static void ApplySortingAndBadges(InventoryGui gui)
        {
            if (gui == null || AvailableRecipesField == null || PairRecipeProp == null) return;
            var mode = SortAndSearchPlugin.ActiveRecipeSortMode.Value;
            if (!SortAndSearchPlugin.RecipeSortEnabled.Value) return;

            var list = AvailableRecipesField.GetValue(gui) as IList;
            if (list == null || list.Count == 0) return;

            var wrappers = new List<EntryWrapper>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                object raw = list[i];
                var recipe = PairRecipeProp.GetValue(raw) as Recipe;
                var itemData = PairItemDataProp?.GetValue(raw) as ItemDrop.ItemData;
                var elem = PairElementProp?.GetValue(raw) as GameObject;
                bool canCraft = PairCanCraftProp != null && (bool)PairCanCraftProp.GetValue(raw);
                var shared = recipe?.m_item?.m_itemData?.m_shared;
                string locName = shared != null ? LocalizeSafe(shared.m_name) : "";

                wrappers.Add(new EntryWrapper
                {
                    RawPair = raw,
                    Recipe = recipe,
                    ItemData = itemData,
                    Element = elem,
                    CanCraft = canCraft,
                    Shared = shared,
                    LocalizedName = locName,
                    SmartGroup = GetSmartGroupRank(shared),
                    TierHint = GetMaterialTierHint(recipe),
                    FoodPrimary = GetFoodPrimaryScore(shared)
                });
            }

            bool craftableFirst = SortAndSearchPlugin.CraftableFirst.Value;

            if (mode != RecipeSortMode.Vanilla)
            {
                wrappers.Sort((a, b) =>
                {
                    if (craftableFirst)
                    {
                        int c = b.CanCraft.CompareTo(a.CanCraft);
                        if (c != 0) return c;
                    }

                    switch (mode)
                    {
                        case RecipeSortMode.Smart:
                        {
                            // Armor: group by tier DESC first so full sets sit together, then slot (Helmet->Chest->Legs->Cape)
                            bool aArmor = a.Shared != null && IsArmor(a.Shared.m_itemType);
                            bool bArmor = b.Shared != null && IsArmor(b.Shared.m_itemType);
                            int aMajor = aArmor ? 300 : a.SmartGroup;
                            int bMajor = bArmor ? 300 : b.SmartGroup;
                            int g = aMajor.CompareTo(bMajor);
                            if (g != 0) return g;

                            if (aArmor && bArmor)
                            {
                                int t = b.TierHint.CompareTo(a.TierHint);
                                if (t != 0) return t;
                                int slot = a.SmartGroup.CompareTo(b.SmartGroup);
                                if (slot != 0) return slot;
                            }
                            else if (a.SmartGroup <= 40) // Foods: highest stat first!
                            {
                                int f = b.FoodPrimary.CompareTo(a.FoodPrimary);
                                if (f != 0) return f;
                            }
                            else if (a.SmartGroup >= 100 && a.SmartGroup < 200) // Weapons: higher tier first
                            {
                                int t = b.TierHint.CompareTo(a.TierHint);
                                if (t != 0) return t;
                            }
                            break;
                        }
                        case RecipeSortMode.Health:
                        {
                            float ah = a.Shared != null ? a.Shared.m_food : 0f;
                            float bh = b.Shared != null ? b.Shared.m_food : 0f;
                            int cmp = bh.CompareTo(ah);
                            if (cmp != 0) return cmp;
                            break;
                        }
                        case RecipeSortMode.Stamina:
                        {
                            float as_ = a.Shared != null ? a.Shared.m_foodStamina : 0f;
                            float bs = b.Shared != null ? b.Shared.m_foodStamina : 0f;
                            int cmp = bs.CompareTo(as_);
                            if (cmp != 0) return cmp;
                            break;
                        }
                        case RecipeSortMode.Eitr:
                        {
                            float ae = a.Shared != null ? a.Shared.m_foodEitr : 0f;
                            float be = b.Shared != null ? b.Shared.m_foodEitr : 0f;
                            int cmp = be.CompareTo(ae);
                            if (cmp != 0) return cmp;
                            break;
                        }
                        case RecipeSortMode.Name:
                            break;
                    }

                    int nameCmp = string.Compare(a.LocalizedName, b.LocalizedName, StringComparison.CurrentCultureIgnoreCase);
                    if (nameCmp != 0) return nameCmp;

                    int qa = a.ItemData != null ? a.ItemData.m_quality : 0;
                    int qb = b.ItemData != null ? b.ItemData.m_quality : 0;
                    return qb.CompareTo(qa);
                });

                list.Clear();
                for (int i = 0; i < wrappers.Count; i++)
                {
                    list.Add(wrappers[i].RawPair);
                }
            }

            // Re-position UI elements + optionally append compact food stat badges
            bool showBadges = SortAndSearchPlugin.ShowFoodBadges.Value;
            float baseSize = RecipeListBaseSizeField != null ? (float)RecipeListBaseSizeField.GetValue(gui) : 0f;
            float height = Mathf.Max(baseSize, wrappers.Count * gui.m_recipeListSpace);
            if (gui.m_recipeListRoot != null)
            {
                gui.m_recipeListRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            }

            for (int k = 0; k < wrappers.Count; k++)
            {
                var elem = wrappers[k].Element;
                if (elem == null) continue;
                var rt = elem.transform as RectTransform;
                if (rt != null)
                {
                    rt.anchoredPosition = new Vector2(0f, k * -gui.m_recipeListSpace);
                }

                if (showBadges && wrappers[k].Shared != null &&
                    wrappers[k].Shared.m_itemType == ItemDrop.ItemData.ItemType.Consumable)
                {
                    string badge = GetFoodBadgeText(wrappers[k].Shared, richText: true);
                    if (!string.IsNullOrEmpty(badge))
                    {
                        var nameTransform = elem.transform.Find("name");
                        var txt = nameTransform != null ? nameTransform.GetComponent<TMP_Text>() : null;
                        if (txt != null && !txt.text.Contains("["))
                        {
                            txt.text += badge;
                        }
                    }
                }
            }
        }

        internal static string LocalizeSafe(string token)
        {
            if (string.IsNullOrEmpty(token)) return "";
            return Localization.instance != null ? Localization.instance.Localize(token) : token;
        }

        internal static bool ContainsIgnoreCase(string haystack, string needle)
        {
            if (string.IsNullOrEmpty(haystack) || string.IsNullOrEmpty(needle)) return false;
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "UpdateRecipeList")]
    internal static class InventoryGui_UpdateRecipeList_Patch
    {
        static void Prefix(ref List<Recipe> recipes)
        {
            if (!SortAndSearchPlugin.Enabled.Value || recipes == null) return;
            RecipeSorter.LastTotalCount = recipes.Count;

            if (!SortAndSearchPlugin.RecipeSearchEnabled.Value || string.IsNullOrWhiteSpace(RecipeSorter.RecipeFilterText))
            {
                RecipeSorter.LastMatchedCount = recipes.Count;
                return;
            }

            var filtered = new List<Recipe>(recipes.Count);
            for (int i = 0; i < recipes.Count; i++)
            {
                if (RecipeSorter.MatchesFilter(recipes[i], RecipeSorter.RecipeFilterText))
                    filtered.Add(recipes[i]);
            }
            RecipeSorter.LastMatchedCount = filtered.Count;
            recipes = filtered;
        }

        static void Postfix(InventoryGui __instance)
        {
            if (!SortAndSearchPlugin.Enabled.Value) return;
            try
            {
                RecipeSorter.ApplySortingAndBadges(__instance);
            }
            catch (Exception e)
            {
                if (SortAndSearchPlugin.DebugLog.Value)
                    SortAndSearchPlugin.Log.LogError($"SortAndSearch: Recipe sort error: {e}");
            }
        }
    }
}
