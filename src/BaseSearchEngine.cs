using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace DarthJML.SortAndSearch
{
    internal enum SearchCategoryTab
    {
        All,
        Food,
        Gear,
        Materials,
        Ammo
    }

    internal enum PullAmountMode
    {
        OneStack,
        SingleItem,
        AllAvailable
    }

    internal sealed class ChestStock
    {
        public Container Container;
        public float Distance;
        public int Count;
        public bool IsOwnedLocally;
        public bool IsInUseRemote;
    }

    internal sealed class BaseSearchEntry
    {
        public string SharedName;
        public string LocalizedName;
        public string PrefabName;
        public Sprite Icon;
        public ItemDrop.ItemData SampleItem;
        public int TotalCount;
        public int AvailableToPull;
        public int MaxStackSize;
        public float NearestDistance;
        public List<ChestStock> Chests = new List<ChestStock>();
    }

    internal static class BaseSearchEngine
    {
        internal const string CybercratePrefabPrefix = "RoboticInbox";

        private static readonly AccessTools.FieldRef<Container, ZNetView> ContainerNView =
            AccessTools.FieldRefAccess<Container, ZNetView>("m_nview");
        private static readonly AccessTools.FieldRef<Container, uint> ContainerLastRevision =
            AccessTools.FieldRefAccess<Container, uint>("m_lastRevision");
        private static readonly Func<Container, long, bool> ContainerCheckAccess =
            AccessTools.MethodDelegate<Func<Container, long, bool>>(AccessTools.Method(typeof(Container), "CheckAccess"));
        private static readonly AccessTools.FieldRef<InventoryGui, Container> GuiCurrentContainer =
            AccessTools.FieldRefAccess<InventoryGui, Container>("m_currentContainer");

        private sealed class PingMarker
        {
            public Container Target;
            public GameObject BeamObject;
            public Material BeamMaterial;
            public float RemainingSeconds;
            public string Label;
        }

        private static readonly List<PingMarker> ActivePings = new List<PingMarker>();

        internal static string LastStatusMessage = "";
        internal static float LastStatusTime = -999f;
        internal static int LastScannedChestCount;

        internal static Container GetCurrentOpenContainer()
        {
            var gui = InventoryGui.instance;
            return gui != null ? GuiCurrentContainer(gui) : null;
        }

        internal static bool IsCybercrate(Container c)
        {
            if (c == null) return false;
            string prefab = Utils.GetPrefabName(c.gameObject);
            if (!string.IsNullOrEmpty(prefab) && prefab.StartsWith(CybercratePrefabPrefix, StringComparison.OrdinalIgnoreCase))
                return true;
            return !string.IsNullOrEmpty(c.m_name) &&
                   c.m_name.IndexOf("Robotic Inbox", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool CanRead(Container c, long playerId)
        {
            if (c == null || c.GetInventory() == null) return false;
            var nview = ContainerNView(c);
            if (nview == null || !nview.IsValid()) return false;
            if (c.GetComponentInParent<TombStone>() != null) return false;
            if (!ContainerCheckAccess(c, playerId)) return false;
            if (c.m_checkGuardStone && !PrivateArea.CheckAccess(c.transform.position, 0f, flash: false)) return false;
            return true;
        }

        internal static bool IsContainerInUseByAnyone(Container c)
        {
            if (c == null) return true;
            if (c.IsInUse()) return true;
            var nview = ContainerNView(c);
            if (nview == null || !nview.IsValid()) return true;
            var zdo = nview.GetZDO();
            return zdo != null && zdo.GetInt(ZDOVars.s_inUse) != 0;
        }

        internal static bool CanWrite(Container c, long playerId)
        {
            if (!CanRead(c, playerId)) return false;
            if (!c.IsOwner() || IsContainerInUseByAnyone(c)) return false;
            var nview = ContainerNView(c);
            return nview != null && nview.IsValid() && ContainerLastRevision(c) == nview.GetZDO().DataRevision;
        }

        internal static bool CanWriteDestination(Container c, long playerId)
        {
            // Destination is the container the local player currently has open!
            // It IS in use by us (m_inUse == true), so check ownership, validity, access, and revision.
            if (!CanRead(c, playerId)) return false;
            if (!c.IsOwner()) return false;
            var nview = ContainerNView(c);
            return nview != null && nview.IsValid() && ContainerLastRevision(c) == nview.GetZDO().DataRevision;
        }

        internal static List<BaseSearchEntry> ScanBase(
            string query,
            SearchCategoryTab tab,
            int keepInChest,
            Container excludeContainer)
        {
            var results = new List<BaseSearchEntry>();
            LastScannedChestCount = 0;

            var player = Player.m_localPlayer;
            if (player == null) return results;

            SortAndSearchPlugin.Containers.RemoveAll(c => c == null);
            long playerId = player.GetPlayerID();
            Vector3 origin = excludeContainer != null ? excludeContainer.transform.position : player.transform.position;
            float radius = SortAndSearchPlugin.SearchRadius.Value;
            float r2 = radius * radius;

            var byName = new Dictionary<string, BaseSearchEntry>(StringComparer.Ordinal);

            for (int i = 0; i < SortAndSearchPlugin.Containers.Count; i++)
            {
                var c = SortAndSearchPlugin.Containers[i];
                if (c == null || c == excludeContainer) continue;

                float distSq = (c.transform.position - origin).sqrMagnitude;
                if (distSq > r2) continue;
                if (!CanRead(c, playerId)) continue;

                LastScannedChestCount++;
                float dist = Mathf.Sqrt(distSq);
                bool owned = c.IsOwner();
                bool inUse = IsContainerInUseByAnyone(c);

                var inv = c.GetInventory();
                var items = inv.GetAllItems();
                if (items == null || items.Count == 0) continue;

                // Aggregate per-chest item counts first so KeepInChest math is exact per chest
                var perChestCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                var perChestSample = new Dictionary<string, ItemDrop.ItemData>(StringComparer.Ordinal);

                for (int j = 0; j < items.Count; j++)
                {
                    var item = items[j];
                    if (item == null || item.m_shared == null || item.m_stack <= 0) continue;
                    string key = item.m_shared.m_name;
                    if (!perChestCounts.TryGetValue(key, out int existing))
                    {
                        perChestCounts[key] = item.m_stack;
                        perChestSample[key] = item;
                    }
                    else
                    {
                        perChestCounts[key] = existing + item.m_stack;
                    }
                }

                foreach (var kv in perChestCounts)
                {
                    var sample = perChestSample[kv.Key];
                    var shared = sample.m_shared;

                    if (!MatchesCategoryTab(shared, tab)) continue;

                    string locName = RecipeSorter.LocalizeSafe(shared.m_name);
                    string prefabName = sample.m_dropPrefab != null ? sample.m_dropPrefab.name : "";
                    if (!MatchesSearchQuery(locName, prefabName, shared, query)) continue;

                    if (!byName.TryGetValue(kv.Key, out var entry))
                    {
                        entry = new BaseSearchEntry
                        {
                            SharedName = kv.Key,
                            LocalizedName = locName,
                            PrefabName = prefabName,
                            Icon = sample.GetIcon(),
                            SampleItem = sample,
                            MaxStackSize = Mathf.Max(1, shared.m_maxStackSize),
                            NearestDistance = dist
                        };
                        byName[kv.Key] = entry;
                    }

                    entry.TotalCount += kv.Value;
                    if (!inUse)
                    {
                        int pullable = Math.Max(0, kv.Value - keepInChest);
                        entry.AvailableToPull += pullable;
                    }
                    if (dist < entry.NearestDistance) entry.NearestDistance = dist;

                    entry.Chests.Add(new ChestStock
                    {
                        Container = c,
                        Distance = dist,
                        Count = kv.Value,
                        IsOwnedLocally = owned,
                        IsInUseRemote = inUse
                    });
                }
            }

            foreach (var entry in byName.Values)
            {
                entry.Chests.Sort((a, b) => a.Distance.CompareTo(b.Distance));
                results.Add(entry);
            }

            // Sort results: Food tab sorts by food power desc; otherwise prefix match first, then A-Z
            string qTrim = (query ?? "").Trim();
            results.Sort((a, b) =>
            {
                if (qTrim.Length > 0)
                {
                    bool aStarts = a.LocalizedName.StartsWith(qTrim, StringComparison.OrdinalIgnoreCase);
                    bool bStarts = b.LocalizedName.StartsWith(qTrim, StringComparison.OrdinalIgnoreCase);
                    if (aStarts != bStarts) return aStarts ? -1 : 1;
                }

                if (tab == SearchCategoryTab.Food)
                {
                    float aFood = a.SampleItem?.m_shared != null
                        ? (a.SampleItem.m_shared.m_food + a.SampleItem.m_shared.m_foodStamina + a.SampleItem.m_shared.m_foodEitr)
                        : 0f;
                    float bFood = b.SampleItem?.m_shared != null
                        ? (b.SampleItem.m_shared.m_food + b.SampleItem.m_shared.m_foodStamina + b.SampleItem.m_shared.m_foodEitr)
                        : 0f;
                    int cmp = bFood.CompareTo(aFood);
                    if (cmp != 0) return cmp;
                }

                return string.Compare(a.LocalizedName, b.LocalizedName, StringComparison.CurrentCultureIgnoreCase);
            });

            return results;
        }

        private static bool MatchesCategoryTab(ItemDrop.ItemData.SharedData shared, SearchCategoryTab tab)
        {
            if (tab == SearchCategoryTab.All) return true;
            var t = shared.m_itemType;
            switch (tab)
            {
                case SearchCategoryTab.Food:
                    return t == ItemDrop.ItemData.ItemType.Consumable;
                case SearchCategoryTab.Gear:
                    return t == ItemDrop.ItemData.ItemType.OneHandedWeapon ||
                           t == ItemDrop.ItemData.ItemType.TwoHandedWeapon ||
                           t == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft ||
                           t == ItemDrop.ItemData.ItemType.Bow ||
                           t == ItemDrop.ItemData.ItemType.Shield ||
                           t == ItemDrop.ItemData.ItemType.Helmet ||
                           t == ItemDrop.ItemData.ItemType.Chest ||
                           t == ItemDrop.ItemData.ItemType.Legs ||
                           t == ItemDrop.ItemData.ItemType.Shoulder ||
                           t == ItemDrop.ItemData.ItemType.Hands ||
                           t == ItemDrop.ItemData.ItemType.Tool ||
                           t == ItemDrop.ItemData.ItemType.Torch ||
                           t == ItemDrop.ItemData.ItemType.Utility ||
                           t == ItemDrop.ItemData.ItemType.Trinket ||
                           t == ItemDrop.ItemData.ItemType.Attach_Atgeir;
                case SearchCategoryTab.Materials:
                    return t == ItemDrop.ItemData.ItemType.Material ||
                           t == ItemDrop.ItemData.ItemType.Misc ||
                           t == ItemDrop.ItemData.ItemType.Trophy ||
                           t == ItemDrop.ItemData.ItemType.Fish;
                case SearchCategoryTab.Ammo:
                    return t == ItemDrop.ItemData.ItemType.Ammo ||
                           t == ItemDrop.ItemData.ItemType.AmmoNonEquipable;
                default:
                    return true;
            }
        }

        private static bool MatchesSearchQuery(string locName, string prefabName, ItemDrop.ItemData.SharedData shared, string rawQuery)
        {
            if (string.IsNullOrWhiteSpace(rawQuery)) return true;
            var foodArch = RecipeSorter.ClassifyFood(shared);
            string[] tokens = rawQuery.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string token in tokens)
            {
                bool hit = RecipeSorter.ContainsIgnoreCase(locName, token) ||
                           RecipeSorter.ContainsIgnoreCase(prefabName, token);

                if (!hit && foodArch != FoodArchetype.None)
                {
                    if (RecipeSorter.ContainsIgnoreCase("food", token) && foodArch != FoodArchetype.MeadOrPotion) hit = true;
                    else if ((RecipeSorter.ContainsIgnoreCase("health", token) || token.Equals("hp", StringComparison.OrdinalIgnoreCase)) && foodArch == FoodArchetype.Health) hit = true;
                    else if ((RecipeSorter.ContainsIgnoreCase("stamina", token) || token.Equals("stam", StringComparison.OrdinalIgnoreCase)) && foodArch == FoodArchetype.Stamina) hit = true;
                    else if (RecipeSorter.ContainsIgnoreCase("eitr", token) && foodArch == FoodArchetype.Eitr) hit = true;
                    else if (RecipeSorter.ContainsIgnoreCase("mead", token) && foodArch == FoodArchetype.MeadOrPotion) hit = true;
                }

                if (!hit) return false;
            }
            return true;
        }

        internal static void PullItem(BaseSearchEntry entry, Container destContainer, PullAmountMode mode, int keepInChest)
        {
            var player = Player.m_localPlayer;
            if (player == null || entry == null) return;
            long playerId = player.GetPlayerID();

            Inventory destInv;
            string destLabel;
            if (destContainer != null)
            {
                if (!CanWriteDestination(destContainer, playerId))
                {
                    SetStatus("Cannot write to open crate right now (syncing).");
                    return;
                }
                destInv = destContainer.GetInventory();
                destLabel = RecipeSorter.LocalizeSafe(destContainer.m_name);
            }
            else
            {
                destInv = player.GetInventory();
                destLabel = "Bag";
            }

            if (destInv == null) return;

            int desired;
            switch (mode)
            {
                case PullAmountMode.SingleItem:
                    desired = 1;
                    break;
                case PullAmountMode.AllAvailable:
                    desired = int.MaxValue;
                    break;
                default:
                    desired = Mathf.Max(1, entry.MaxStackSize);
                    break;
            }

            int totalMoved = 0;
            int skippedPeerOwned = 0;

            foreach (var stock in entry.Chests)
            {
                if (desired <= 0) break;
                var src = stock.Container;
                if (src == null || src == destContainer) continue;
                if (IsContainerInUseByAnyone(src)) continue;
                if (!CanRead(src, playerId)) continue;

                // Multiplayer safety: never force-claim a chest owned by another peer (prevents overwrite/dupe races
                // with RoboticInbox, AutoTorch, or AzuCraftyBoxes). Only write chests this client already owns and has synced.
                if (!CanWrite(src, playerId))
                {
                    skippedPeerOwned++;
                    continue;
                }

                int moved = ExecuteTransferFromChest(src, destInv, entry.SharedName, desired, keepInChest);
                totalMoved += moved;
                if (desired != int.MaxValue) desired -= moved;
            }

            if (totalMoved > 0)
            {
                if (InventoryGui.instance != null)
                    InventoryGui.instance.m_moveItemEffects.Create(player.transform.position, Quaternion.identity);

                string hint = (destContainer != null && IsCybercrate(destContainer))
                    ? " (grab before closing crate)"
                    : "";
                string msg = $"Pulled {totalMoved}x {entry.LocalizedName} -> {destLabel}{hint}";
                SetStatus(msg);
                if (SortAndSearchPlugin.DebugLog.Value)
                    SortAndSearchPlugin.Log.LogInfo($"SortAndSearch: {msg}");
            }
            else if (skippedPeerOwned > 0)
            {
                SetStatus($"{entry.LocalizedName} is in a chest owned by another player right now (use Ping to locate it).");
            }
            else if (entry.TotalCount > 0 && keepInChest > 0 && entry.AvailableToPull == 0)
            {
                SetStatus($"Keeping {keepInChest} in chest for Cybercrate (uncheck 'Keep {keepInChest}' to take last).");
            }
            else
            {
                SetStatus($"No room in {destLabel} (or chest in use) for {entry.LocalizedName}.");
            }
        }

        private static int ExecuteTransferFromChest(Container src, Inventory destInv, string sharedName, int maxToTake, int keepInChest)
        {
            if (src == null || destInv == null || maxToTake <= 0) return 0;
            var srcInv = src.GetInventory();
            if (srcInv == null) return 0;

            int totalInChest = srcInv.CountItems(sharedName, -1, false);
            int allowed = Math.Min(maxToTake, totalInChest - keepInChest);
            if (allowed <= 0) return 0;

            int movedTotal = 0;
            var snapshot = new List<ItemDrop.ItemData>(srcInv.GetAllItems());
            for (int i = 0; i < snapshot.Count && allowed > 0; i++)
            {
                var item = snapshot[i];
                if (item == null || item.m_shared == null || item.m_shared.m_name != sharedName) continue;
                if (item.m_stack <= 0) continue;

                int take = Math.Min(allowed, item.m_stack);
                if (!destInv.CanAddItem(item, take))
                {
                    int free = destInv.FindFreeStackSpace(sharedName, item.m_worldLevel);
                    if (free <= 0) continue;
                    take = Math.Min(take, free);
                }
                if (take <= 0) continue;

                // Measure exact gained delta before removing from source (zero dupe / zero loss)
                int before = destInv.CountItems(sharedName, -1, false);
                var copy = item.Clone();
                copy.m_stack = take;
                destInv.AddItem(copy);
                int gained = destInv.CountItems(sharedName, -1, false) - before;
                if (gained <= 0) continue;

                if (!srcInv.RemoveItem(item, gained))
                {
                    // Defensive rollback so a failed source removal can never duplicate items
                    destInv.RemoveItem(sharedName, gained, item.m_quality, false);
                    break;
                }
                movedTotal += gained;
                allowed -= gained;
            }

            return movedTotal;
        }

        internal static void PingChests(BaseSearchEntry entry)
        {
            if (entry == null || !SortAndSearchPlugin.ShowPingBeams.Value) return;
            ClearPings();

            int shown = 0;
            for (int i = 0; i < entry.Chests.Count && shown < 6; i++)
            {
                var stock = entry.Chests[i];
                if (stock.Container == null) continue;

                GameObject beam = CreatePingBeam(stock.Container.transform.position, out Material mat);
                ActivePings.Add(new PingMarker
                {
                    Target = stock.Container,
                    BeamObject = beam,
                    BeamMaterial = mat,
                    RemainingSeconds = 8f,
                    Label = $"{entry.LocalizedName} x{stock.Count} ({Mathf.RoundToInt(stock.Distance)}m)"
                });
                shown++;
            }

            if (shown > 0)
            {
                SetStatus($"Pinged {shown} chest{(shown == 1 ? "" : "s")} with {entry.LocalizedName} (8s).");
            }
        }

        private static GameObject CreatePingBeam(Vector3 chestPos, out Material createdMat)
        {
            createdMat = null;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "SortAndSearch_PingBeam";
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);

            go.transform.position = chestPos + Vector3.up * 2.2f;
            go.transform.localScale = new Vector3(0.22f, 2.2f, 0.22f);

            var rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                if (shader != null)
                {
                    createdMat = new Material(shader);
                    var accent = SortAndSearchPlugin.GetAccentColor();
                    createdMat.color = new Color(accent.r, accent.g, accent.b, 0.55f);
                    rend.material = createdMat;
                }
            }
            return go;
        }

        internal static void TickPings(float dt)
        {
            for (int i = ActivePings.Count - 1; i >= 0; i--)
            {
                var p = ActivePings[i];
                p.RemainingSeconds -= dt;
                if (p.RemainingSeconds <= 0f || p.Target == null)
                {
                    if (p.BeamObject != null) UnityEngine.Object.Destroy(p.BeamObject);
                    if (p.BeamMaterial != null) UnityEngine.Object.Destroy(p.BeamMaterial);
                    ActivePings.RemoveAt(i);
                }
                else if (p.BeamObject != null)
                {
                    float pulse = 0.18f + 0.07f * Mathf.Sin(Time.time * 6f);
                    p.BeamObject.transform.localScale = new Vector3(pulse, 2.2f, pulse);
                    if (p.BeamMaterial != null)
                    {
                        var accent = SortAndSearchPlugin.GetAccentColor();
                        p.BeamMaterial.color = new Color(accent.r, accent.g, accent.b, 0.55f);
                    }
                }
            }
        }

        internal static void DrawPingLabels()
        {
            if (ActivePings.Count == 0 || Camera.main == null) return;
            for (int i = 0; i < ActivePings.Count; i++)
            {
                var p = ActivePings[i];
                if (p.Target == null) continue;
                Vector3 screen = Camera.main.WorldToScreenPoint(p.Target.transform.position + Vector3.up * 1.4f);
                if (screen.z <= 0f) continue;

                float guiX = screen.x;
                float guiY = Screen.height - screen.y;
                var rect = new Rect(guiX - 110f, guiY - 14f, 220f, 24f);
                var prev = GUI.color;
                var accent = SortAndSearchPlugin.GetAccentColor();
                SearchUI.PingLabelStyle.normal.textColor = accent;
                GUI.color = accent;
                GUI.Label(rect, p.Label, SearchUI.PingLabelStyle);
                GUI.color = prev;
            }
        }

        internal static void ClearPings()
        {
            for (int i = 0; i < ActivePings.Count; i++)
            {
                if (ActivePings[i].BeamObject != null)
                    UnityEngine.Object.Destroy(ActivePings[i].BeamObject);
                if (ActivePings[i].BeamMaterial != null)
                    UnityEngine.Object.Destroy(ActivePings[i].BeamMaterial);
            }
            ActivePings.Clear();
        }

        internal static void SetStatus(string msg)
        {
            LastStatusMessage = msg;
            LastStatusTime = Time.unscaledTime;
        }
    }
}
