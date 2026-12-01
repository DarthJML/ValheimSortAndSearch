using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DarthJML.SortAndSearch
{
    /// <summary>
    /// 100% native Valheim uGUI integration inside InventoryGui.m_crafting:
    /// - Adds a native 'Search' tab directly beside Craft & Upgrade with a subtle Cybercrate cyan rune glow.
    /// - Embeds a native Valheim recipe sort/filter bar cleanly inside the Craft & Upgrade tabs.
    /// - Renders Base Storage Search results using cloned Valheim panel & row assets (zero hard-corner IMGUI boxes).
    /// </summary>
    internal static class SearchUI
    {
        // Cybercrate rune palette
        private static Color CyberCyan => SortAndSearchPlugin.GetAccentColor();
        private static readonly Color ValheimGold = new Color(0.96f, 0.83f, 0.50f, 1.0f);
        private static readonly Color ValheimText = new Color(0.94f, 0.92f, 0.87f, 1.0f);
        private static readonly Color ValheimMuted = new Color(0.73f, 0.76f, 0.80f, 1.0f);
        private static readonly Color DarkPanelBg = new Color(0.11f, 0.12f, 0.14f, 0.98f);
        private static readonly Color DarkInputBg = new Color(0.05f, 0.06f, 0.08f, 0.94f);
        private static readonly Color RowTintEven = new Color(0.18f, 0.19f, 0.22f, 0.85f);
        private static readonly Color RowTintOdd = new Color(0.13f, 0.14f, 0.17f, 0.85f);

        private static bool _initialized;
        private static InventoryGui _gui;

        // Cached Valheim native assets cloned directly from InventoryGui
        private static TMP_FontAsset _valheimFont;
        private static Material _valheimFontMat;
        private static Sprite _valheimPanelSprite;
        private static Sprite _valheimButtonSprite;
        private static Selectable.Transition _valheimButtonTransition;
        private static SpriteState _valheimButtonSpriteState;
        private static Sprite _valheimInsetSprite;
        private static Sprite _valheimRowSprite;
        private static Sprite _softGlowSprite;
        private static Sprite _roundedRectSprite;

        private const float RecipeBarHeight = 28f;
        private const float RecipeBarGap = 4f;
        private static readonly Vector3[] Corners = new Vector3[4];
        private static TabGeometry _craftTabGeometry;
        private static TabGeometry _upgradeTabGeometry;
        private static Rect _laidOutTabParentRect;
        private static Rect _laidOutCraftingRect;
        private static int _laidOutTabs = -1;
        private static bool _tabRectsModified;

        private readonly struct TabGeometry
        {
            private readonly Vector2 _anchorMin, _anchorMax, _offsetMin, _offsetMax;

            internal TabGeometry(RectTransform rt)
            {
                _anchorMin = rt.anchorMin;
                _anchorMax = rt.anchorMax;
                _offsetMin = rt.offsetMin;
                _offsetMax = rt.offsetMax;
            }

            internal void Restore(RectTransform rt)
            {
                rt.anchorMin = _anchorMin;
                rt.anchorMax = _anchorMax;
                rt.offsetMin = _offsetMin;
                rt.offsetMax = _offsetMax;
            }
        }

        // Native Search Tab button
        private static Button _searchTabButton;
        private static TMP_Text _searchTabLabel;
        private static Color _nativeTabTextColor;
        private static Material _searchTabGlowMaterial;
        private static float _lastGlowStrength = -1f;
        private static Image _searchTabGlow;
        private static GameObject _craftTabReturn;
        private static GameObject _upgradeTabReturn;
        private static Button _vanillaTabBeforeSearch;

        // Native Recipe Sort/Filter bar inside Craft & Upgrade
        private static GameObject _recipeBarRoot;
        private static RectTransform _recipeScrollRect;
        private static RectTransform _recipeScrollbarRect;
        private static Traverse _recipeListBaseSize;
        private static float _originalRecipeListBaseSize;
        private static bool _recipeBarReserved;
        private static Button _sortModeButton;
        private static TMP_Text _sortModeLabel;
        private static Button _craftableButton;
        private static TMP_Text _craftableLabel;
        private static Image _craftableGlow;
        private static TMP_InputField _recipeFilterInput;
        private static GameObject _recipeClearBtn;
        private static Image _recipeInputGlow;

        // Native Search Tab panel inside m_crafting
        private static GameObject _searchPanelRoot;
        private static CanvasGroup _vanillaRecipeList;
        private static CanvasGroup _vanillaRecipeDetails;
        private static Image _searchPanelGlow;
        private static TMP_InputField _baseSearchInput;
        private static Image _baseSearchInputGlow;
        private static GameObject _baseClearBtn;
        private static TMP_Text _chestStatsText;
        private static TMP_Text _itemCountText;
        private static TMP_Text _statusFooterText;
        private static Button _keepOneButton;
        private static TMP_Text _keepOneLabel;
        private static Image _keepOneGlow;
        private static Button _colorButton;
        private static TMP_Text _colorLabel;
        private static Image _colorGlow;
        private static GameObject _searchBodyRoot;
        private static GameObject _themeBodyRoot;
        private static bool _inThemeView;
        private static int _themeTarget; // 0 = All 3 (Sync), 1 = Crate, 2 = Torches, 3 = Search UI
        private static readonly Dictionary<int, (TMP_Text label, Image glow)> _themeTargetUi = new Dictionary<int, (TMP_Text, Image)>();
        private static readonly Dictionary<string, (TMP_Text label, Image glow)> _themeColorUi = new Dictionary<string, (TMP_Text, Image)>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, (TMP_Text label, Image glow)> _themeEffectUi = new Dictionary<string, (TMP_Text, Image)>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, (TMP_Text label, Image glow, float speed)> _themeSpeedUi = new Dictionary<string, (TMP_Text, Image, float)>(StringComparer.OrdinalIgnoreCase);
        private static TMP_Text _themeCrateGlowText;
        private static TMP_Text _themeWoodFiresLabel;
        private static Image _themeWoodFiresGlow;
        private static TMP_Text _themeSummaryText;
        private static RectTransform _resultsContent;
        private static ScrollRect _resultsScrollRect;
        private static GameObject _emptyResults;
        private static Container _resultsDestination;
        private static bool _scrollResultsToTop;

        private static readonly Dictionary<SearchCategoryTab, Button> _catButtons = new Dictionary<SearchCategoryTab, Button>();
        private static readonly Dictionary<SearchCategoryTab, Image> _catGlows = new Dictionary<SearchCategoryTab, Image>();
        private static readonly Dictionary<SearchCategoryTab, TMP_Text> _catLabels = new Dictionary<SearchCategoryTab, TMP_Text>();
        private static readonly Dictionary<string, ResultRow> ResultRows = new Dictionary<string, ResultRow>(StringComparer.Ordinal);
        private static readonly HashSet<string> StaleResultKeys = new HashSet<string>(StringComparer.Ordinal);

        private sealed class ResultRow
        {
            internal GameObject Root;
            internal Image Background;
            internal Image Icon;
            internal TMP_Text Name;
            internal TMP_Text Stats;
            internal TMP_Text BagLabel;
            internal Button DestinationButton;
            internal TMP_Text DestinationLabel;
            internal Button PingButton;
            internal BaseSearchEntry Entry;
        }

        // State
        internal static bool InSearchTab;
        private static string _baseQuery = "";
        private static SearchCategoryTab _activeTab = SearchCategoryTab.All;
        private static bool _keepOneEnabled = true;
        private static bool _resultsDirty = true;
        private static float _nextAutoRefresh;
        private static Container _lastContainerRef;

        // Lightweight ping style (world-space 3D chest ping label only)
        private static GUIStyle _pingLabelStyle;
        internal static GUIStyle PingLabelStyle
        {
            get
            {
                if (_pingLabelStyle == null)
                {
                    _pingLabelStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 13,
                        fontStyle = FontStyle.Bold,
                        alignment = TextAnchor.MiddleCenter
                    };
                    _pingLabelStyle.normal.textColor = CyberCyan;
                }
                return _pingLabelStyle;
            }
        }

        internal static void MarkResultsDirty() => _resultsDirty = true;

        internal static void Initialize(InventoryGui gui)
        {
            if (gui == null || gui.m_crafting == null || gui.m_tabCraft == null || gui.m_tabUpgrade == null)
                return;

            if (_initialized && _gui == gui && _searchTabButton != null)
                return;

            DestroyUI();
            _gui = gui;

            CacheNativeAssets(gui);
            _craftTabGeometry = new TabGeometry((RectTransform)gui.m_tabCraft.transform);
            _upgradeTabGeometry = new TabGeometry((RectTransform)gui.m_tabUpgrade.transform);
            BuildSearchTabButton(gui);
            BuildRecipeSortBar(gui);
            BuildSearchTabPanel(gui);

            _initialized = true;
            InSearchTab = false;
            ApplyTabVisibilityAndLayout(gui, BaseSearchEngine.GetCurrentOpenContainer());

            if (SortAndSearchPlugin.DebugLog.Value)
            {
                SortAndSearchPlugin.Log.LogInfo("SortAndSearch: Native Valheim uGUI initialized inside InventoryGui.m_crafting.");
            }
        }

        internal static void DestroyUI()
        {
            SetRecipeBarSpace(false);
            if (_tabRectsModified && _gui != null)
                RestoreTabGeometry((RectTransform)_gui.m_tabCraft.transform, (RectTransform)_gui.m_tabUpgrade.transform);
            _tabRectsModified = false;
            if (_searchTabButton != null) UnityEngine.Object.Destroy(_searchTabButton.gameObject);
            if (_craftTabReturn != null) UnityEngine.Object.Destroy(_craftTabReturn);
            if (_upgradeTabReturn != null) UnityEngine.Object.Destroy(_upgradeTabReturn);
            if (_recipeBarRoot != null) UnityEngine.Object.Destroy(_recipeBarRoot);
            if (_searchPanelRoot != null) UnityEngine.Object.Destroy(_searchPanelRoot);
            SetRecipeLayerVisible(true);
            if (_vanillaRecipeList != null) UnityEngine.Object.Destroy(_vanillaRecipeList);
            if (_vanillaRecipeDetails != null) UnityEngine.Object.Destroy(_vanillaRecipeDetails);
            if (_searchTabGlowMaterial != null) UnityEngine.Object.Destroy(_searchTabGlowMaterial);
            _vanillaRecipeList = null;
            _vanillaRecipeDetails = null;
            _searchTabGlowMaterial = null;
            _lastGlowStrength = -1f;

            _searchTabButton = null;
            _craftTabReturn = null;
            _upgradeTabReturn = null;
            _vanillaTabBeforeSearch = null;
            _searchTabLabel = null;
            _searchTabGlow = null;
            _recipeBarRoot = null;
            _recipeScrollRect = null;
            _recipeScrollbarRect = null;
            _recipeListBaseSize = null;
            _searchPanelRoot = null;
            _searchBodyRoot = null;
            _themeBodyRoot = null;
            _inThemeView = false;
            _themeTargetUi.Clear();
            _themeColorUi.Clear();
            _themeEffectUi.Clear();
            _themeSpeedUi.Clear();
            _themeCrateGlowText = null;
            _themeWoodFiresLabel = null;
            _themeWoodFiresGlow = null;
            _themeSummaryText = null;
            _colorButton = null;
            _colorLabel = null;
            _colorGlow = null;
            _recipeFilterInput = null;
            _baseSearchInput = null;
            _resultsContent = null;
            _resultsScrollRect = null;
            _catButtons.Clear();
            _catGlows.Clear();
            _catLabels.Clear();
            ResultRows.Clear();
            StaleResultKeys.Clear();
            _baseQuery = "";
            _emptyResults = null;
            _resultsDestination = null;
            _initialized = false;
            _laidOutTabs = -1;
            InSearchTab = false;
            _gui = null;
        }

        private static void CacheNativeAssets(InventoryGui gui)
        {
            var sampleText = gui.m_tabCraft.transform.Find("Text")?.GetComponent<TMP_Text>() ?? gui.m_recipeName;
            _valheimFont = sampleText != null ? sampleText.font : null;
            _valheimFontMat = sampleText != null ? sampleText.fontSharedMaterial : null;

            // Use the actual crafting frame and the inset sprite from the vanilla recipe viewport.
            _valheimPanelSprite = gui.m_crafting.Find("Bkg")?.GetComponent<Image>()?.sprite;
            var recipeScroll = gui.m_recipeListRoot?.GetComponentInParent<ScrollRect>(true);
            _valheimInsetSprite = recipeScroll?.GetComponent<Image>()?.sprite;
            _valheimRowSprite = gui.m_recipeElementPrefab?.transform.Find("bkg")?.GetComponent<Image>()?.sprite;

            var sampleBtn = gui.m_craftButton != null ? gui.m_craftButton : gui.m_tabCraft;
            _valheimButtonSprite = (sampleBtn.targetGraphic as Image)?.sprite;
            _valheimButtonTransition = sampleBtn.transition;
            _valheimButtonSpriteState = sampleBtn.spriteState;

            if (_softGlowSprite == null)
                _softGlowSprite = CreateSoftGlowFrameSprite(64, 14, 10);
            if (_roundedRectSprite == null)
                _roundedRectSprite = CreateRoundedPanelSprite(48, 10);
        }

        private static void RestoreTabGeometry(RectTransform craft, RectTransform upgrade)
        {
            _craftTabGeometry.Restore(craft);
            _upgradeTabGeometry.Restore(upgrade);
        }

        private static Rect GetLocalRect(RectTransform rt, RectTransform parent)
        {
            rt.GetWorldCorners(Corners);
            Vector2 min = parent.InverseTransformPoint(Corners[0]);
            Vector2 max = min;
            for (int i = 1; i < Corners.Length; i++)
            {
                Vector2 corner = parent.InverseTransformPoint(Corners[i]);
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static void PlaceTab(RectTransform rt, Rect parentRect, float left, float bottom, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(left + width * rt.pivot.x - parentRect.xMin,
                                              bottom + height * rt.pivot.y - parentRect.yMax);
        }

        private static void BuildSearchTabButton(InventoryGui gui)
        {
            // Configure the cloned tab before re-enabling it so ButtonSfx binds to our click event.
            var clone = UnityEngine.Object.Instantiate(gui.m_tabUpgrade.gameObject, gui.m_tabUpgrade.transform.parent, false);
            clone.SetActive(false);
            clone.name = "Tab_SortAndSearch";
            clone.transform.SetSiblingIndex(gui.m_tabUpgrade.transform.GetSiblingIndex() + 1);
            if (clone.TryGetComponent<UIGamePad>(out var vanillaShortcut)) UnityEngine.Object.DestroyImmediate(vanillaShortcut);
            if (clone.TryGetComponent<ButtonTextColor>(out var vanillaTint)) UnityEngine.Object.DestroyImmediate(vanillaTint);

            _searchTabButton = clone.GetComponent<Button>();
            _searchTabButton.onClick = new Button.ButtonClickedEvent();
            _searchTabButton.interactable = true;
            _searchTabButton.onClick.AddListener(() => SetSearchTabActive(_gui, true));

            // Strip any gamepad hint child so the tab label stays centered and crisp
            for (int i = clone.transform.childCount - 1; i >= 0; i--)
            {
                var ch = clone.transform.GetChild(i);
                if (ch.name.IndexOf("gamepad", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ch.name.IndexOf("hint", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    UnityEngine.Object.DestroyImmediate(ch.gameObject);
                }
            }

            _craftTabReturn = BuildSelectedTabReturn(gui.m_tabCraft, gui.OnTabCraftPressed);
            _upgradeTabReturn = BuildSelectedTabReturn(gui.m_tabUpgrade, gui.OnTabUpgradePressed);

            _searchTabLabel = clone.transform.Find("Text")?.GetComponent<TMP_Text>() ?? clone.GetComponentInChildren<TMP_Text>(true);
            if (_searchTabLabel != null)
            {
                _nativeTabTextColor = _searchTabLabel.color;
                _searchTabLabel.text = "Search";
                _searchTabLabel.raycastTarget = false;
                AddSearchTabTextGlow();
            }

            _searchTabGlow = CreateGlowOverlay(clone.transform, "CyberGlow", expand: 5f, alpha: 0f);
        }

        private static void AddSearchTabTextGlow()
        {
            Material nativeMaterial = _searchTabLabel.fontSharedMaterial;
            if (nativeMaterial == null || !nativeMaterial.HasProperty(ShaderUtilities.ID_GlowColor)) return;
            _searchTabGlowMaterial = new Material(nativeMaterial);
            _searchTabGlowMaterial.EnableKeyword(ShaderUtilities.Keyword_Glow);
            _searchTabGlowMaterial.SetFloat(ShaderUtilities.ID_GlowOffset, 0f);
            _searchTabGlowMaterial.SetFloat(ShaderUtilities.ID_GlowInner, 0.04f);
            _searchTabGlowMaterial.SetFloat(ShaderUtilities.ID_GlowOuter, 0.22f);
            _searchTabGlowMaterial.SetFloat(ShaderUtilities.ID_GlowPower, 0.65f);
            _searchTabGlowMaterial.SetColor(ShaderUtilities.ID_GlowColor, Color.clear);
            _searchTabLabel.fontSharedMaterial = _searchTabGlowMaterial;
            _searchTabLabel.UpdateMeshPadding();
        }

        private static GameObject BuildSelectedTabReturn(Button vanillaTab, UnityEngine.Events.UnityAction onClick)
        {
            // Valheim needs the selected vanilla button to stay disabled. A separate hit target
            // lets that same tab receive a click while Search is up, without changing InCraftTab().
            var go = new GameObject("SortAndSearch_ReturnToTab", typeof(RectTransform), typeof(Image), typeof(Button));
            go.SetActive(false);
            go.transform.SetParent(vanillaTab.transform, false);
            StretchFill(go.GetComponent<RectTransform>());
            go.GetComponent<Image>().color = Color.clear;
            var button = go.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(onClick);
            return go;
        }

        private static void BuildRecipeSortBar(InventoryGui gui)
        {
            if (gui.m_recipeListRoot == null) return;
            var scrollRect = gui.m_recipeListRoot.GetComponentInParent<ScrollRect>(true);
            if (scrollRect == null) return;

            var scrollRT = scrollRect.transform as RectTransform;
            if (scrollRT == null || scrollRT.parent == null) return;

            _recipeScrollRect = scrollRT;
            if (gui.m_recipeListScroll != null && gui.m_recipeListScroll.transform.parent == scrollRT.parent)
                _recipeScrollbarRect = (RectTransform)gui.m_recipeListScroll.transform;
            var baseSize = Traverse.Create(gui).Field("m_recipeListBaseSize");
            if (baseSize.FieldExists())
            {
                _recipeListBaseSize = baseSize;
                _originalRecipeListBaseSize = baseSize.GetValue<float>();
            }
            else
            {
                SortAndSearchPlugin.Log.LogWarning("SortAndSearch: m_recipeListBaseSize not found; vanilla minimum recipe list height is unchanged.");
            }

            _recipeBarRoot = new GameObject("SortAndSearch_RecipeBar", typeof(RectTransform));
            _recipeBarRoot.transform.SetParent(scrollRT.parent, false);
            var barRT = _recipeBarRoot.GetComponent<RectTransform>();
            barRT.anchorMin = new Vector2(scrollRT.anchorMin.x, scrollRT.anchorMax.y);
            barRT.anchorMax = scrollRT.anchorMax;
            barRT.pivot = new Vector2(scrollRT.pivot.x, 1f);
            Vector2 topRight = scrollRT.offsetMax;
            barRT.offsetMin = new Vector2(scrollRT.offsetMin.x, topRight.y - RecipeBarHeight);
            barRT.offsetMax = topRight;

            var hlg = _recipeBarRoot.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4f;
            hlg.padding = new RectOffset(0, 0, 0, 0);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            _sortModeButton = CreateValheimButton(_recipeBarRoot.transform, "SortModeBtn", "Smart", 52f, CyberCyan, out _sortModeLabel, out _);
            _sortModeButton.onClick.AddListener(() =>
            {
                RecipeSorter.CycleSortMode();
                UpdateRecipeBarLabels();
            });

            _craftableButton = CreateValheimButton(_recipeBarRoot.transform, "CraftableBtn", "Craft+", 44f, ValheimText, out _craftableLabel, out _craftableGlow);
            _craftableButton.onClick.AddListener(() =>
            {
                SortAndSearchPlugin.CraftableFirst.Value = !SortAndSearchPlugin.CraftableFirst.Value;
                RecipeSorter.RefreshCraftingList();
                UpdateRecipeBarLabels();
            });

            _recipeFilterInput = CreateValheimInputField(
                _recipeBarRoot.transform,
                "RecipeFilterInput",
                "Filter…",
                out _recipeInputGlow,
                out _recipeClearBtn);

            _recipeFilterInput.onValueChanged.AddListener(val =>
            {
                RecipeSorter.RecipeFilterText = val ?? "";
                if (_recipeClearBtn != null) _recipeClearBtn.SetActive(!string.IsNullOrEmpty(val));
                RecipeSorter.RefreshCraftingList();
            });

            if (_recipeClearBtn != null)
            {
                _recipeClearBtn.GetComponent<Button>().onClick.AddListener(() =>
                {
                    _recipeFilterInput.text = "";
                    RecipeSorter.RecipeFilterText = "";
                    RecipeSorter.RefreshCraftingList();
                });
                _recipeClearBtn.SetActive(false);
            }

            SetRecipeBarSpace(SortAndSearchPlugin.RecipeSortEnabled.Value || SortAndSearchPlugin.RecipeSearchEnabled.Value);
            UpdateRecipeBarLabels();
        }

        private static bool SetRecipeBarSpace(bool reserve)
        {
            if (_recipeBarReserved == reserve) return false;
            _recipeBarReserved = reserve;
            const float inset = RecipeBarHeight + RecipeBarGap;
            var delta = new Vector2(0f, reserve ? -inset : inset);
            if (_recipeScrollRect != null) _recipeScrollRect.offsetMax += delta;
            if (_recipeScrollbarRect != null) _recipeScrollbarRect.offsetMax += delta;
            if (_gui != null && _recipeListBaseSize != null)
                _recipeListBaseSize.SetValue(reserve ? Mathf.Max(0f, _originalRecipeListBaseSize - inset) : _originalRecipeListBaseSize);
            return true;
        }

        private static void BuildSearchTabPanel(InventoryGui gui)
        {
            var list = _recipeScrollRect != null ? _recipeScrollRect.parent : null;
            var details = gui.m_recipeName != null ? gui.m_recipeName.transform.parent : null;
            if (list != null && list.parent == gui.m_crafting) _vanillaRecipeList = list.gameObject.AddComponent<CanvasGroup>();
            if (details != null && details.parent == gui.m_crafting) _vanillaRecipeDetails = details.gameObject.AddComponent<CanvasGroup>();

            _searchPanelRoot = new GameObject("SortAndSearch_SearchTabPanel", typeof(RectTransform));
            _searchPanelRoot.transform.SetParent(gui.m_crafting, false);
            _searchPanelRoot.transform.SetAsLastSibling();

            var panelRT = _searchPanelRoot.GetComponent<RectTransform>();
            panelRT.anchorMin = new Vector2(0f, 0f);
            panelRT.anchorMax = new Vector2(1f, 1f);
            panelRT.pivot = new Vector2(0.5f, 0.5f);

            panelRT.offsetMin = new Vector2(12f, 12f);
            panelRT.offsetMax = new Vector2(-12f, -82f);

            var bgImg = _searchPanelRoot.AddComponent<Image>();
            bgImg.sprite = _valheimInsetSprite ?? _valheimPanelSprite ?? _roundedRectSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = DarkPanelBg;
            bgImg.raycastTarget = true;

            _searchPanelGlow = CreateGlowOverlay(_searchPanelRoot.transform, "PanelCyberGlow", expand: 5f, alpha: 0f);

            var inner = new GameObject("InnerLayout", typeof(RectTransform));
            inner.transform.SetParent(_searchPanelRoot.transform, false);
            _searchBodyRoot = inner;
            var innerRT = inner.GetComponent<RectTransform>();
            innerRT.anchorMin = Vector2.zero;
            innerRT.anchorMax = Vector2.one;
            innerRT.offsetMin = new Vector2(10f, 10f);
            innerRT.offsetMax = new Vector2(-10f, -10f);

            var vlg = inner.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // --- ROW 1: Search Input Box ---
            var searchRow = CreateRow(inner.transform, "SearchInputRow", 32f, 6f);
            _baseSearchInput = CreateValheimInputField(
                searchRow.transform,
                "BaseSearchInput",
                "Search iron, pie, food, health, wood...",
                out _baseSearchInputGlow,
                out _baseClearBtn);

            _baseSearchInput.onValueChanged.AddListener(val =>
            {
                _baseQuery = val ?? "";
                if (_baseClearBtn != null) _baseClearBtn.SetActive(!string.IsNullOrEmpty(_baseQuery));
                _resultsDirty = true;
                _scrollResultsToTop = true;
            });

            if (_baseClearBtn != null)
            {
                _baseClearBtn.GetComponent<Button>().onClick.AddListener(() => _baseSearchInput.text = "");
                _baseClearBtn.SetActive(false);
            }

            // --- ROW 2: Category Tabs (All | Food | Gear | Mats | Ammo) ---
            var catRow = CreateRow(inner.transform, "CategoryTabsRow", 26f, 4f);
            AddCategoryButton(catRow.transform, "All", SearchCategoryTab.All);
            AddCategoryButton(catRow.transform, "Food", SearchCategoryTab.Food);
            AddCategoryButton(catRow.transform, "Gear", SearchCategoryTab.Gear);
            AddCategoryButton(catRow.transform, "Mats", SearchCategoryTab.Materials);
            AddCategoryButton(catRow.transform, "Ammo", SearchCategoryTab.Ammo);
            UpdateCategoryTabVisuals();

            // --- ROW 3: Cybercrate Keep-1 Toggle + Theme Color + Chest/Item Stats ---
            var metaRow = CreateRow(inner.transform, "MetaRow", 24f, 5f);
            _keepOneButton = CreateValheimButton(metaRow.transform, "KeepOneToggle", "[✓] Keep 1", 112f, CyberCyan, out _keepOneLabel, out _keepOneGlow);
            _keepOneButton.onClick.AddListener(() =>
            {
                _keepOneEnabled = !_keepOneEnabled;
                UpdateKeepOneVisual();
                _resultsDirty = true;
            });

            _colorButton = CreateValheimButton(metaRow.transform, "ColorToggle", "Theme", 86f, CyberCyan, out _colorLabel, out _colorGlow);
            _colorButton.onClick.AddListener(() => SetThemeViewVisible(true));
            UpdateColorButtonVisual();

            var statsSpacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            statsSpacer.transform.SetParent(metaRow.transform, false);
            statsSpacer.GetComponent<LayoutElement>().flexibleWidth = 1f;

            _chestStatsText = CreateText(metaRow.transform, "ChestStats", "", 12f, ValheimMuted, TextAlignmentOptions.MidlineRight);
            var csLE = _chestStatsText.gameObject.AddComponent<LayoutElement>();
            csLE.minWidth = 98f;
            csLE.preferredWidth = 128f;

            _itemCountText = CreateText(metaRow.transform, "ItemCount", "", 12f, ValheimGold, TextAlignmentOptions.MidlineRight);
            var icLE = _itemCountText.gameObject.AddComponent<LayoutElement>();
            icLE.minWidth = 52f;
            icLE.preferredWidth = 60f;

            // --- ROW 4: Scrollable Native Results List ---
            var scrollContainer = new GameObject("ResultsScrollArea", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            scrollContainer.transform.SetParent(inner.transform, false);
            var scLE = scrollContainer.GetComponent<LayoutElement>();
            scLE.flexibleHeight = 1f;
            scLE.minHeight = 120f;

            var scBg = scrollContainer.GetComponent<Image>();
            scBg.sprite = _valheimInsetSprite ?? _roundedRectSprite;
            scBg.type = Image.Type.Sliced;
            scBg.color = new Color(0.04f, 0.05f, 0.07f, 0.72f);

            _resultsScrollRect = scrollContainer.AddComponent<ScrollRect>();
            _resultsScrollRect.horizontal = false;
            _resultsScrollRect.vertical = true;
            _resultsScrollRect.movementType = ScrollRect.MovementType.Clamped;
            _resultsScrollRect.scrollSensitivity = 32f;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(scrollContainer.transform, false);
            var vpRT = viewport.GetComponent<RectTransform>();
            vpRT.anchorMin = Vector2.zero;
            vpRT.anchorMax = Vector2.one;
            vpRT.offsetMin = new Vector2(4f, 4f);
            vpRT.offsetMax = new Vector2(-18f, -4f);
            _resultsScrollRect.viewport = vpRT;

            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            _resultsContent = content.GetComponent<RectTransform>();
            _resultsContent.anchorMin = new Vector2(0f, 1f);
            _resultsContent.anchorMax = new Vector2(1f, 1f);
            _resultsContent.pivot = new Vector2(0.5f, 1f);
            _resultsContent.anchoredPosition = Vector2.zero;
            _resultsContent.sizeDelta = new Vector2(0f, 0f);

            var contentVlg = content.GetComponent<VerticalLayoutGroup>();
            contentVlg.spacing = 3f;
            contentVlg.padding = new RectOffset(2, 2, 2, 2);
            contentVlg.childControlWidth = true;
            contentVlg.childControlHeight = true;
            contentVlg.childForceExpandWidth = true;
            contentVlg.childForceExpandHeight = false;

            var csf = content.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _resultsScrollRect.content = _resultsContent;
            _emptyResults = new GameObject("EmptyNotice", typeof(RectTransform), typeof(LayoutElement));
            _emptyResults.transform.SetParent(_resultsContent, false);
            _emptyResults.GetComponent<LayoutElement>().minHeight = 46f;
            var emptyText = CreateText(_emptyResults.transform, "Text",
                "No matching items in nearby accessible chests.", 15f, ValheimMuted, TextAlignmentOptions.Center);
            StretchFill(emptyText.rectTransform);
            _emptyResults.SetActive(false);

            if (gui.m_recipeListScroll != null)
            {
                var sbObj = UnityEngine.Object.Instantiate(gui.m_recipeListScroll.gameObject, scrollContainer.transform, false);
                sbObj.name = "SearchScrollbar";
                sbObj.SetActive(true);
                var sbRT = sbObj.GetComponent<RectTransform>();
                sbRT.anchorMin = new Vector2(1f, 0f);
                sbRT.anchorMax = new Vector2(1f, 1f);
                sbRT.pivot = new Vector2(1f, 0.5f);
                sbRT.offsetMin = new Vector2(-14f, 4f);
                sbRT.offsetMax = new Vector2(-2f, -4f);

                var sb = sbObj.GetComponent<Scrollbar>();
                sb.onValueChanged = new Scrollbar.ScrollEvent();
                _resultsScrollRect.verticalScrollbar = sb;
                _resultsScrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            }

            // --- ROW 5: Status & Modifier Footer ---
            var footerRow = CreateRow(inner.transform, "FooterRow", 20f, 4f);
            _statusFooterText = CreateText(footerRow.transform, "StatusFooter",
                "Click = stack  ·  Shift = 1  ·  Ctrl = all", 11.5f, ValheimMuted, TextAlignmentOptions.MidlineLeft);
            _statusFooterText.textWrappingMode = TextWrappingModes.NoWrap;
            _statusFooterText.overflowMode = TextOverflowModes.Ellipsis;
            _statusFooterText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            BuildThemeStudioPanel(_searchPanelRoot.transform);
            _searchPanelRoot.SetActive(false);
            UpdateKeepOneVisual();
        }

        private static void SetThemeViewVisible(bool visible)
        {
            _inThemeView = visible;
            if (visible) BlurSearchInputs();
            if (_searchBodyRoot != null) _searchBodyRoot.SetActive(!visible);
            if (_themeBodyRoot != null) _themeBodyRoot.SetActive(visible);
            if (visible) RefreshThemeStudioVisuals();
        }

        private static void BuildThemeStudioPanel(Transform panelParent)
        {
            var root = new GameObject("ThemeStudioBody", typeof(RectTransform));
            root.transform.SetParent(panelParent, false);
            _themeBodyRoot = root;
            var rt = root.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(10f, 10f);
            rt.offsetMax = new Vector2(-10f, -10f);

            var vlg = root.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header: Title + Sync All + Back to Search
            var headerRow = CreateRow(root.transform, "ThemeHeaderRow", 28f, 6f);
            var title = CreateText(headerRow.transform, "ThemeTitle", "BASE THEME STUDIO", 15f, ValheimGold, TextAlignmentOptions.MidlineLeft);
            title.fontStyle = FontStyles.Bold;
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var syncBtn = CreateValheimButton(headerRow.transform, "SyncAllBtn", "Sync All", 78f, CyberCyan, out _, out _);
            syncBtn.onClick.AddListener(() =>
            {
                GetActiveTargetValues(out string col, out string eff, out float spd);
                ThemeBridge.SyncAll(col, eff, spd);
                RefreshThemeStudioVisuals();
            });

            var backBtn = CreateValheimButton(headerRow.transform, "BackToSearchBtn", "Back", 62f, ValheimText, out _, out _);
            backBtn.onClick.AddListener(() => SetThemeViewVisible(false));

            // Row 1: Target selector (All 3 | Crate | Torches | Search UI)
            var targetRow = CreateRow(root.transform, "ThemeTargetRow", 26f, 4f);
            AddThemeTargetButton(targetRow.transform, 0, "All 3");
            if (ThemeBridge.HasCrate) AddThemeTargetButton(targetRow.transform, 1, "Crate");
            if (ThemeBridge.HasTorches) AddThemeTargetButton(targetRow.transform, 2, "Torches");
            AddThemeTargetButton(targetRow.transform, 3, "Search UI");

            // Row 2-3: Color Swatches (2 rows x 5)
            var colorLabel = CreateText(root.transform, "ColorHdr", "Color", 12.5f, ValheimMuted, TextAlignmentOptions.MidlineLeft);
            colorLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            var swatchRow1 = CreateRow(root.transform, "SwatchRow1", 28f, 4f);
            foreach (var name in new[] { "Cyan", "Gold", "Green", "Purple", "Red" })
                AddThemeColorButton(swatchRow1.transform, name);

            var swatchRow2 = CreateRow(root.transform, "SwatchRow2", 28f, 4f);
            foreach (var name in new[] { "Blue", "Orange", "Pink", "White", "Vanilla" })
                AddThemeColorButton(swatchRow2.transform, name);

            // Row 4: Effect modes (Solid | Pulse | Rainbow | Aurora)
            var effectLabel = CreateText(root.transform, "EffectHdr", "RGB / Glow Effect", 12.5f, ValheimMuted, TextAlignmentOptions.MidlineLeft);
            effectLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            var effectRow = CreateRow(root.transform, "EffectRow", 28f, 4f);
            foreach (var eff in new[] { "Solid", "Pulse", "Rainbow", "Aurora" })
                AddThemeEffectButton(effectRow.transform, eff);

            // Row 5: Speed (Slow | Med | Fast)
            var speedLabel = CreateText(root.transform, "SpeedHdr", "Effect Speed", 12.5f, ValheimMuted, TextAlignmentOptions.MidlineLeft);
            speedLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            var speedRow = CreateRow(root.transform, "SpeedRow", 26f, 4f);
            AddThemeSpeedButton(speedRow.transform, "Slow", 0.5f);
            AddThemeSpeedButton(speedRow.transform, "Med", 1.0f);
            AddThemeSpeedButton(speedRow.transform, "Fast", 2.0f);

            // Row 6: Mod-specific live controls (Crate brightness + AutoTorch Wood Fires)
            if (ThemeBridge.HasCrate || ThemeBridge.HasTorches)
            {
                var optLabel = CreateText(root.transform, "OptHdr", "Options", 12.5f, ValheimMuted, TextAlignmentOptions.MidlineLeft);
                optLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

                var optRow = CreateRow(root.transform, "OptRow", 28f, 5f);
                if (ThemeBridge.HasCrate)
                {
                    var minusBtn = CreateValheimButton(optRow.transform, "CrateGlowMinus", "-", 32f, ValheimText, out _, out _, withGlow: false);
                    minusBtn.onClick.AddListener(() => AdjustCrateGlow(-1f));

                    _themeCrateGlowText = CreateText(optRow.transform, "CrateGlowVal", "Crate Glow: 3", 12.5f, ValheimText, TextAlignmentOptions.Center);
                    var cgLE = _themeCrateGlowText.gameObject.AddComponent<LayoutElement>();
                    cgLE.minWidth = 92f;
                    cgLE.preferredWidth = 104f;

                    var plusBtn = CreateValheimButton(optRow.transform, "CrateGlowPlus", "+", 32f, ValheimText, out _, out _, withGlow: false);
                    plusBtn.onClick.AddListener(() => AdjustCrateGlow(1f));
                }

                var optSpacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
                optSpacer.transform.SetParent(optRow.transform, false);
                optSpacer.GetComponent<LayoutElement>().flexibleWidth = 1f;

                if (ThemeBridge.HasTorches)
                {
                    var woodBtn = CreateValheimButton(optRow.transform, "WoodFiresToggle", "[ ] Color Hearths", 136f, ValheimText, out _themeWoodFiresLabel, out _themeWoodFiresGlow);
                    woodBtn.onClick.AddListener(() =>
                    {
                        bool next = !ThemeBridge.GetTorchWoodFires();
                        ThemeBridge.SetTorches(ThemeBridge.GetTorchColor(), ThemeBridge.GetTorchEffect(), ThemeBridge.GetTorchSpeed(), next);
                        RefreshThemeStudioVisuals();
                    });
                }
            }

            // Flex spacer + Live summary footer
            var flex = new GameObject("ThemeFlexSpacer", typeof(RectTransform), typeof(LayoutElement));
            flex.transform.SetParent(root.transform, false);
            flex.GetComponent<LayoutElement>().flexibleHeight = 1f;

            _themeSummaryText = CreateText(root.transform, "ThemeSummary", "", 12f, ValheimMuted, TextAlignmentOptions.MidlineLeft);
            _themeSummaryText.textWrappingMode = TextWrappingModes.Normal;
            var sumLE = _themeSummaryText.gameObject.AddComponent<LayoutElement>();
            sumLE.minHeight = 32f;

            root.SetActive(false);
        }

        private static void AddThemeTargetButton(Transform parent, int id, string label)
        {
            var btn = CreateValheimButton(parent, "Target_" + id, label, 0f, ValheimText, out var txt, out var glow);
            var le = btn.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 54f;
            btn.onClick.AddListener(() =>
            {
                _themeTarget = id;
                RefreshThemeStudioVisuals();
            });
            _themeTargetUi[id] = (txt, glow);
        }

        private static void AddThemeColorButton(Transform parent, string name)
        {
            Color swatch = SortAndSearchPlugin.ParseStaticColor(name);
            var btn = CreateValheimButton(parent, "Color_" + name, name, 0f, swatch, out var txt, out var glow);
            var le = btn.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 48f;
            btn.onClick.AddListener(() => ApplyThemeColor(name));
            _themeColorUi[name] = (txt, glow);
        }

        private static void AddThemeEffectButton(Transform parent, string eff)
        {
            var btn = CreateValheimButton(parent, "Effect_" + eff, eff, 0f, ValheimText, out var txt, out var glow);
            var le = btn.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 60f;
            btn.onClick.AddListener(() => ApplyThemeEffect(eff));
            _themeEffectUi[eff] = (txt, glow);
        }

        private static void AddThemeSpeedButton(Transform parent, string label, float speed)
        {
            var btn = CreateValheimButton(parent, "Speed_" + label, label, 0f, ValheimText, out var txt, out var glow);
            var le = btn.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 56f;
            btn.onClick.AddListener(() => ApplyThemeSpeed(speed));
            _themeSpeedUi[label] = (txt, glow, speed);
        }

        private static void GetActiveTargetValues(out string color, out string effect, out float speed)
        {
            if (_themeTarget == 1 && ThemeBridge.HasCrate)
            {
                color = ThemeBridge.GetCrateColor();
                effect = ThemeBridge.GetCrateEffect();
                speed = ThemeBridge.GetCrateSpeed();
            }
            else if (_themeTarget == 2 && ThemeBridge.HasTorches)
            {
                color = ThemeBridge.GetTorchColor();
                effect = ThemeBridge.GetTorchEffect();
                speed = ThemeBridge.GetTorchSpeed();
            }
            else
            {
                color = ThemeBridge.GetUiColor();
                effect = ThemeBridge.GetUiEffect();
                speed = ThemeBridge.GetUiSpeed();
            }
        }

        private static void ApplyThemeColor(string color)
        {
            GetActiveTargetValues(out _, out string curEff, out float curSpd);
            bool isVanilla = color.Equals("Vanilla", StringComparison.OrdinalIgnoreCase);
            string nextEff = (curEff == "Rainbow" || curEff == "Aurora" || isVanilla) ? "Solid" : curEff;

            if (_themeTarget == 0)
            {
                ThemeBridge.SyncAll(color, nextEff, curSpd);
            }
            else if (_themeTarget == 1 && ThemeBridge.HasCrate)
            {
                ThemeBridge.SetCrate(isVanilla ? "Cyan" : color, nextEff, curSpd, ThemeBridge.GetCrateIntensity());
            }
            else if (_themeTarget == 2 && ThemeBridge.HasTorches)
            {
                ThemeBridge.SetTorches(color, nextEff, curSpd, ThemeBridge.GetTorchWoodFires());
            }
            else
            {
                ThemeBridge.SetUi(isVanilla ? "Cyan" : color, isVanilla ? "Pulse" : nextEff, curSpd);
            }
            RefreshThemeStudioVisuals();
        }

        private static void ApplyThemeEffect(string effect)
        {
            GetActiveTargetValues(out string curCol, out _, out float curSpd);
            if (_themeTarget == 0)
            {
                string col = curCol;
                if ((effect == "Rainbow" || effect == "Aurora") && col.Equals("Vanilla", StringComparison.OrdinalIgnoreCase))
                    col = "Cyan";
                ThemeBridge.SyncAll(col, effect, curSpd);
            }
            else if (_themeTarget == 1 && ThemeBridge.HasCrate)
            {
                ThemeBridge.SetCrate(curCol, effect, curSpd, ThemeBridge.GetCrateIntensity());
            }
            else if (_themeTarget == 2 && ThemeBridge.HasTorches)
            {
                ThemeBridge.SetTorches(curCol, effect, curSpd, ThemeBridge.GetTorchWoodFires());
            }
            else
            {
                ThemeBridge.SetUi(curCol, effect, curSpd);
            }
            RefreshThemeStudioVisuals();
        }

        private static void ApplyThemeSpeed(float speed)
        {
            if (_themeTarget == 0)
            {
                ThemeBridge.SetUi(ThemeBridge.GetUiColor(), ThemeBridge.GetUiEffect(), speed);
                if (ThemeBridge.HasCrate) ThemeBridge.SetCrate(ThemeBridge.GetCrateColor(), ThemeBridge.GetCrateEffect(), speed, ThemeBridge.GetCrateIntensity());
                if (ThemeBridge.HasTorches) ThemeBridge.SetTorches(ThemeBridge.GetTorchColor(), ThemeBridge.GetTorchEffect(), speed, ThemeBridge.GetTorchWoodFires());
            }
            else if (_themeTarget == 1 && ThemeBridge.HasCrate)
            {
                ThemeBridge.SetCrate(ThemeBridge.GetCrateColor(), ThemeBridge.GetCrateEffect(), speed, ThemeBridge.GetCrateIntensity());
            }
            else if (_themeTarget == 2 && ThemeBridge.HasTorches)
            {
                ThemeBridge.SetTorches(ThemeBridge.GetTorchColor(), ThemeBridge.GetTorchEffect(), speed, ThemeBridge.GetTorchWoodFires());
            }
            else
            {
                ThemeBridge.SetUi(ThemeBridge.GetUiColor(), ThemeBridge.GetUiEffect(), speed);
            }
            RefreshThemeStudioVisuals();
        }

        private static void AdjustCrateGlow(float delta)
        {
            if (!ThemeBridge.HasCrate) return;
            float next = Mathf.Clamp(Mathf.Round(ThemeBridge.GetCrateIntensity() + delta), 0f, 10f);
            ThemeBridge.SetCrate(ThemeBridge.GetCrateColor(), ThemeBridge.GetCrateEffect(), ThemeBridge.GetCrateSpeed(), next);
            RefreshThemeStudioVisuals();
        }

        private static void RefreshThemeStudioVisuals()
        {
            if (_themeBodyRoot == null) return;
            GetActiveTargetValues(out string col, out string eff, out float spd);
            float glow = GlowStrength;

            foreach (var kv in _themeTargetUi)
            {
                bool active = kv.Key == _themeTarget;
                if (kv.Value.label != null) kv.Value.label.color = active ? CyberCyan : ValheimText;
                if (kv.Value.glow != null) kv.Value.glow.color = active ? CyanGlow(0.28f * glow) : Color.clear;
            }

            foreach (var kv in _themeColorUi)
            {
                Color sw = SortAndSearchPlugin.ParseStaticColor(kv.Key);
                bool active = eff != "Rainbow" && eff != "Aurora" && kv.Key.Equals(col, StringComparison.OrdinalIgnoreCase);
                if (kv.Value.label != null) kv.Value.label.color = sw;
                if (kv.Value.glow != null) kv.Value.glow.color = active ? new Color(sw.r, sw.g, sw.b, Mathf.Clamp01(0.36f * glow)) : Color.clear;
            }

            foreach (var kv in _themeEffectUi)
            {
                bool active = kv.Key.Equals(eff, StringComparison.OrdinalIgnoreCase);
                if (kv.Value.label != null) kv.Value.label.color = active ? CyberCyan : ValheimText;
                if (kv.Value.glow != null) kv.Value.glow.color = active ? CyanGlow(0.28f * glow) : Color.clear;
            }

            foreach (var kv in _themeSpeedUi)
            {
                bool active = Mathf.Abs(kv.Value.speed - spd) < 0.2f;
                if (kv.Value.label != null) kv.Value.label.color = active ? CyberCyan : ValheimText;
                if (kv.Value.glow != null) kv.Value.glow.color = active ? CyanGlow(0.26f * glow) : Color.clear;
            }

            if (_themeCrateGlowText != null && ThemeBridge.HasCrate)
                _themeCrateGlowText.text = $"Crate Glow: {ThemeBridge.GetCrateIntensity():0.#}";

            if (_themeWoodFiresLabel != null && ThemeBridge.HasTorches)
            {
                bool on = ThemeBridge.GetTorchWoodFires();
                _themeWoodFiresLabel.text = on ? "[✓] Color Hearths" : "[ ] Color Hearths";
                _themeWoodFiresLabel.color = on ? CyberCyan : ValheimMuted;
                if (_themeWoodFiresGlow != null)
                    _themeWoodFiresGlow.color = on ? CyanGlow(0.24f * glow) : Color.clear;
            }

            if (_themeSummaryText != null)
            {
                var parts = new List<string>();
                if (ThemeBridge.HasCrate)
                    parts.Add("Crate: " + ThemeBridge.FormatShortState(ThemeBridge.GetCrateColor(), ThemeBridge.GetCrateEffect()));
                if (ThemeBridge.HasTorches)
                    parts.Add("Torches: " + ThemeBridge.FormatShortState(ThemeBridge.GetTorchColor(), ThemeBridge.GetTorchEffect()));
                parts.Add("UI: " + ThemeBridge.FormatShortState(ThemeBridge.GetUiColor(), ThemeBridge.GetUiEffect()));
                string hex = ColorUtility.ToHtmlStringRGB(CyberCyan);
                _themeSummaryText.text = $"<color=#{hex}>{string.Join("   ·   ", parts)}</color>\nKeys: F7 Crate · F8 Torches · F6 Search";
            }
        }

        private static void SetRecipeLayerVisible(bool visible)
        {
            SetVisibility(_vanillaRecipeList, visible);
            SetVisibility(_vanillaRecipeDetails, visible);

            void SetVisibility(CanvasGroup group, bool show)
            {
                if (group == null) return;
                group.alpha = show ? 1f : 0f;
                group.interactable = show;
                group.blocksRaycasts = show;
            }
        }

        internal static void OnInventoryShow(InventoryGui gui, Container container)
        {
            Initialize(gui);
            _keepOneEnabled = SortAndSearchPlugin.KeepInChest.Value > 0;
            UpdateKeepOneVisual();
            _lastContainerRef = container;
            _resultsDirty = true;

            bool allowed = IsBaseSearchAllowed(container);
            bool autoOpen = allowed && container != null &&
                ((BaseSearchEngine.IsCybercrate(container) && SortAndSearchPlugin.AutoOpenOnCybercrate.Value) ||
                 SortAndSearchPlugin.AutoOpenOnAnyChest.Value);

            ApplyTabVisibilityAndLayout(gui, container, forceLayout: true);
            SetSearchTabActive(gui, autoOpen);
        }

        internal static void OnInventoryHide()
        {
            if (_inThemeView) SetThemeViewVisible(false);
            SetSearchTabActive(_gui, false, refreshRecipes: false);
            BlurSearchInputs();
            SortAndSearchPlugin.FocusGraceFrames = 0;
            _lastContainerRef = null;

            if (_recipeFilterInput != null && !string.IsNullOrEmpty(_recipeFilterInput.text))
            {
                _recipeFilterInput.SetTextWithoutNotify("");
                RecipeSorter.RecipeFilterText = "";
                if (_recipeClearBtn != null) _recipeClearBtn.SetActive(false);
            }
            if (_searchPanelRoot != null) _searchPanelRoot.SetActive(false);
        }

        internal static void OnUpdateCraftingPanel(InventoryGui gui)
        {
            if (!_initialized) Initialize(gui);
            ApplyTabVisibilityAndLayout(gui, BaseSearchEngine.GetCurrentOpenContainer());
            UpdateRecipeBarLabels();
        }

        internal static void OnUpdateRecipe(InventoryGui gui)
        {
            if (!InSearchTab || gui == null) return;
            if (gui.m_craftingStationName != null)
            {
                Container open = BaseSearchEngine.GetCurrentOpenContainer();
                gui.m_craftingStationName.text = BaseSearchEngine.IsCybercrate(open)
                    ? "<color=#6ef6ff>Cybercrate Search</color>"
                    : "<color=#6ef6ff>Base Search</color>";
            }
            if (gui.m_craftingStationIcon != null) gui.m_craftingStationIcon.gameObject.SetActive(false);
            if (gui.m_craftingStationLevelRoot != null) gui.m_craftingStationLevelRoot.gameObject.SetActive(false);
        }

        internal static void SetSearchTabActive(InventoryGui gui, bool active, bool refreshRecipes = true)
        {
            if (!_initialized || gui == null || _gui != gui) return;
            if (active && !IsBaseSearchAllowed(BaseSearchEngine.GetCurrentOpenContainer())) active = false;
            if (InSearchTab == active) return;

            InSearchTab = active;
            BlurSearchInputs();
            SetRecipeLayerVisible(!active);
            _searchPanelRoot.SetActive(active);
            _searchTabButton.interactable = !active;
            if (_recipeBarRoot != null)
                _recipeBarRoot.SetActive(!active && (SortAndSearchPlugin.RecipeSortEnabled.Value || SortAndSearchPlugin.RecipeSearchEnabled.Value));

            if (active)
            {
                _vanillaTabBeforeSearch = gui.InCraftTab() ? gui.m_tabCraft : gui.InUpradeTab() ? gui.m_tabUpgrade : null;
                RefreshSearchResults();
            }
            else
            {
                Button previous = _vanillaTabBeforeSearch;
                _vanillaTabBeforeSearch = null;
                // If the station no longer exposes the previous tab, leave vanilla's fallback alone.
                if (previous != null && previous.gameObject.activeSelf && previous.interactable)
                {
                    gui.m_tabCraft.interactable = previous != gui.m_tabCraft;
                    gui.m_tabUpgrade.interactable = previous != gui.m_tabUpgrade;
                    if (refreshRecipes) RecipeSorter.RefreshCraftingList();
                }
            }
            UpdateReturnTargets(gui);
        }

        private static void UpdateReturnTargets(InventoryGui gui)
        {
            _craftTabReturn.SetActive(InSearchTab && !gui.m_tabCraft.interactable);
            _upgradeTabReturn.SetActive(InSearchTab && !gui.m_tabUpgrade.interactable);
        }

        private static bool IsFocused(TMP_InputField input) => input != null && input.isActiveAndEnabled && input.isFocused;

        internal static bool IsTextInputFocused => IsFocused(_recipeFilterInput) || IsFocused(_baseSearchInput);

        private static void BlurSearchInputs()
        {
            if (IsFocused(_recipeFilterInput)) _recipeFilterInput.DeactivateInputField();
            if (IsFocused(_baseSearchInput)) _baseSearchInput.DeactivateInputField();
            var events = EventSystem.current;
            if (events == null) return;
            var selected = events.currentSelectedGameObject;
            if ((_recipeFilterInput != null && _recipeFilterInput.gameObject == selected) ||
                (_baseSearchInput != null && _baseSearchInput.gameObject == selected))
                events.SetSelectedGameObject(null);
        }

        internal static void Tick()
        {
            if (!InventoryGui.IsVisible() || !_initialized || _gui == null) return;

            bool recipeFocused = IsFocused(_recipeFilterInput);
            bool baseFocused = IsFocused(_baseSearchInput);
            // TMP may consume Esc before this Update. onEndEdit protects vanilla input
            // either way; clear any lingering EventSystem selection as well.
            if ((recipeFocused || baseFocused || SortAndSearchPlugin.FocusGraceFrames > 0) &&
                ZInput.GetKeyDown(KeyCode.Escape))
            {
                BlurSearchInputs();
                return;
            }

            Container current = BaseSearchEngine.GetCurrentOpenContainer();
            ApplyTabVisibilityAndLayout(_gui, current);
            if (current != _lastContainerRef)
            {
                _lastContainerRef = current;
                _resultsDirty = true;
            }

            if (!recipeFocused && !baseFocused &&
                IsBaseSearchAllowed(current) &&
                SortAndSearchPlugin.ToggleSearchKey.Value.IsDown())
            {
                SetSearchTabActive(_gui, !InSearchTab);
                if (InSearchTab && _baseSearchInput != null)
                {
                    _baseSearchInput.ActivateInputField();
                }
            }

            AnimateCyberGlow(recipeFocused, baseFocused);

            if (InSearchTab)
            {
                UpdateStatusFooter();
                if (_resultsDirty || Time.unscaledTime >= _nextAutoRefresh)
                {
                    RefreshSearchResults();
                }
            }
        }

        internal static void RefreshAccentColor()
        {
            _lastGlowStrength = -1f;
            var c = CyberCyan;
            if (_pingLabelStyle != null) _pingLabelStyle.normal.textColor = c;
            if (_sortModeLabel != null) _sortModeLabel.color = c;
            if (_recipeFilterInput != null)
            {
                _recipeFilterInput.caretColor = c;
                _recipeFilterInput.selectionColor = new Color(c.r, c.g, c.b, 0.38f);
            }
            if (_baseSearchInput != null)
            {
                _baseSearchInput.caretColor = c;
                _baseSearchInput.selectionColor = new Color(c.r, c.g, c.b, 0.38f);
            }
            if (_recipeClearBtn != null)
            {
                var t = _recipeClearBtn.GetComponentInChildren<TMP_Text>(true);
                if (t != null) t.color = c;
            }
            if (_baseClearBtn != null)
            {
                var t = _baseClearBtn.GetComponentInChildren<TMP_Text>(true);
                if (t != null) t.color = c;
            }
            foreach (var row in ResultRows.Values)
            {
                if (row?.BagLabel != null) row.BagLabel.color = c;
            }
            UpdateRecipeBarLabels();
            UpdateCategoryTabVisuals();
            UpdateKeepOneVisual();
            UpdateColorButtonVisual();
            UpdateStatusFooter();
        }

        private static void UpdateColorButtonVisual()
        {
            if (_colorLabel != null)
            {
                _colorLabel.text = "Theme";
                _colorLabel.color = CyberCyan;
            }
            if (_colorGlow != null)
                _colorGlow.color = CyanGlow(0.24f * GlowStrength);
        }

        private static float GlowStrength => Mathf.Clamp(SortAndSearchPlugin.CyberGlowIntensity.Value, 0f, 2f);

        private static Color CyanGlow(float alpha) => new Color(CyberCyan.r, CyberCyan.g, CyberCyan.b, Mathf.Clamp01(alpha));

        private static void AnimateCyberGlow(bool recipeFocused, bool baseFocused)
        {
            float strength = GlowStrength;
            float pulse = SortAndSearchPlugin.GetPulseFactor();
            bool animatedColor = SortAndSearchPlugin.IsAnimatedColorMode();

            if (strength != _lastGlowStrength || animatedColor)
            {
                _lastGlowStrength = strength;
                if (_searchTabLabel != null)
                    _searchTabLabel.color = Color.Lerp(_nativeTabTextColor, CyberCyan, 0.72f * strength);
                if (_sortModeLabel != null) _sortModeLabel.color = CyberCyan;
                UpdateRecipeBarLabels();
                UpdateCategoryTabVisuals();
                UpdateKeepOneVisual();
                UpdateColorButtonVisual();
                if (_inThemeView) RefreshThemeStudioVisuals();
            }
            if (_searchTabGlowMaterial != null)
                _searchTabGlowMaterial.SetColor(ShaderUtilities.ID_GlowColor, CyanGlow(0.30f * pulse * strength));
            if (_searchTabGlow != null)
                _searchTabGlow.color = CyanGlow((InSearchTab ? 0.42f : 0.24f) * pulse * strength);
            if (_searchPanelGlow != null)
                _searchPanelGlow.color = CyanGlow(0.22f * pulse * strength);
            if (_baseSearchInputGlow != null)
                _baseSearchInputGlow.color = CyanGlow((baseFocused ? 0.52f : 0.17f) * strength);
            if (_recipeInputGlow != null)
                _recipeInputGlow.color = CyanGlow((recipeFocused ? 0.48f : 0.14f) * strength);
        }

        private static bool IsBaseSearchAllowed(Container current)
        {
            if (!SortAndSearchPlugin.BaseSearchEnabled.Value) return false;
            switch (SortAndSearchPlugin.SearchAvailability.Value)
            {
                case SearchAvailabilityMode.CrateOnly:
                    return BaseSearchEngine.IsCybercrate(current);
                case SearchAvailabilityMode.AllChestsOnly:
                    return current != null;
                case SearchAvailabilityMode.InventoryOnly:
                    return current == null;
                default:
                    return true;
            }
        }

        private static void ApplyTabVisibilityAndLayout(InventoryGui gui, Container current, bool forceLayout = false)
        {
            if (!_initialized || _gui != gui || _searchTabButton == null) return;
            bool showSearchTab = IsBaseSearchAllowed(current);
            _searchTabButton.gameObject.SetActive(showSearchTab);
            if (!showSearchTab && InSearchTab) SetSearchTabActive(gui, false);
            UpdateReturnTargets(gui);

            if (_recipeBarRoot != null)
            {
                bool sort = SortAndSearchPlugin.RecipeSortEnabled.Value;
                bool filter = SortAndSearchPlugin.RecipeSearchEnabled.Value;
                _sortModeButton.gameObject.SetActive(sort);
                _craftableButton.gameObject.SetActive(sort);
                _recipeFilterInput.gameObject.SetActive(filter);
                _recipeBarRoot.SetActive(!InSearchTab && (sort || filter));
                if (SetRecipeBarSpace(sort || filter)) RecipeSorter.RefreshCraftingList();
            }

            var craft = (RectTransform)gui.m_tabCraft.transform;
            var upgrade = (RectTransform)gui.m_tabUpgrade.transform;
            var search = (RectTransform)_searchTabButton.transform;
            var parent = search.parent as RectTransform;
            if (parent == null) return;
            if (forceLayout) Canvas.ForceUpdateCanvases();

            bool craftVisible = craft.gameObject.activeSelf;
            bool upgradeVisible = upgrade.gameObject.activeSelf;
            int mask = (craftVisible ? 1 : 0) | (upgradeVisible ? 2 : 0) | (showSearchTab ? 4 : 0);
            Rect parentRect = parent.rect;
            Rect craftingRect = gui.m_crafting.rect;
            if (!forceLayout && mask == _laidOutTabs && parentRect == _laidOutTabParentRect && craftingRect == _laidOutCraftingRect)
                return;

            if (_tabRectsModified)
            {
                RestoreTabGeometry(craft, upgrade);
                _tabRectsModified = false;
            }

            if (parent.TryGetComponent<LayoutGroup>(out _))
            {
                // Search is a sibling of Upgrade; a native layout group owns their geometry.
                LayoutRebuilder.ForceRebuildLayoutImmediate(parent);
            }
            else if (showSearchTab && craft.parent == parent)
            {
                Rect c = GetLocalRect(craft, parent);
                Rect u = GetLocalRect(upgrade, parent);
                float left = Mathf.Min(c.xMin, u.xMin);
                float right = Mathf.Max(Mathf.Max(c.xMax, u.xMax), GetLocalRect(gui.m_crafting, parent).xMax - 10f);
                float gap = Mathf.Clamp(Mathf.Max(c.xMin, u.xMin) - Mathf.Min(c.xMax, u.xMax), 2f, 12f);
                int count = (craftVisible ? 1 : 0) + (upgradeVisible ? 1 : 0) + 1;
                // Keep native tab widths when there is room beside Upgrade; only compress a narrow layout.
                float width = Mathf.Min(Mathf.Max(c.width, u.width), (right - left - gap * (count - 1)) / count);
                Rect reference = craftVisible ? c : u;
                if (width <= 0f || reference.height <= 0f) return;

                if (craftVisible)
                {
                    PlaceTab(craft, parentRect, left, reference.yMin, width, reference.height);
                    left += width + gap;
                }
                if (upgradeVisible)
                {
                    PlaceTab(upgrade, parentRect, left, reference.yMin, width, reference.height);
                    left += width + gap;
                }
                PlaceTab(search, parentRect, left, reference.yMin, width, reference.height);
                _tabRectsModified = true;
            }

            _laidOutTabs = mask;
            _laidOutTabParentRect = parentRect;
            _laidOutCraftingRect = craftingRect;
            if (!showSearchTab) return;

            // Both the tab bottom and crafting top are in crafting-local coordinates.
            float tabBottom = GetLocalRect(search, gui.m_crafting).yMin;
            if (craftVisible) tabBottom = Mathf.Min(tabBottom, GetLocalRect(craft, gui.m_crafting).yMin);
            if (upgradeVisible) tabBottom = Mathf.Min(tabBottom, GetLocalRect(upgrade, gui.m_crafting).yMin);
            var panel = (RectTransform)_searchPanelRoot.transform;
            panel.offsetMax = new Vector2(panel.offsetMax.x, -Mathf.Max(0f, craftingRect.yMax - tabBottom + 6f));
        }

        private static void RefreshSearchResults()
        {
            _resultsDirty = false;
            _nextAutoRefresh = Time.unscaledTime + 0.9f;
            if (_resultsContent == null) return;

            _resultsDestination = BaseSearchEngine.GetCurrentOpenContainer();
            var entries = BaseSearchEngine.ScanBase(_baseQuery, _activeTab, KeepCount, _resultsDestination);
            _chestStatsText.text = $"{BaseSearchEngine.LastScannedChestCount} chests · {Mathf.RoundToInt(SortAndSearchPlugin.SearchRadius.Value)}m";
            _itemCountText.text = $"{entries.Count} {(entries.Count == 1 ? "item" : "items")}";

            // Preserve the Button object under the pointer across the periodic rescan.
            StaleResultKeys.UnionWith(ResultRows.Keys);
            bool hasDestination = _resultsDestination != null;
            string destinationLabel = BaseSearchEngine.IsCybercrate(_resultsDestination) ? "Crate" : "Chest";
            bool showPing = SortAndSearchPlugin.ShowPingBeams.Value;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (!ResultRows.TryGetValue(entry.SharedName, out var row))
                {
                    row = BuildResultRow(entry.SharedName);
                    ResultRows.Add(entry.SharedName, row);
                }
                StaleResultKeys.Remove(entry.SharedName);
                UpdateResultRow(row, entry, i, hasDestination, destinationLabel, showPing);
            }

            foreach (string key in StaleResultKeys)
            {
                var root = ResultRows[key].Root;
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
                ResultRows.Remove(key);
            }
            StaleResultKeys.Clear();
            _emptyResults.SetActive(entries.Count == 0);

            if (_scrollResultsToTop)
            {
                _scrollResultsToTop = false;
                _resultsScrollRect.StopMovement();
                _resultsContent.anchoredPosition = Vector2.zero;
            }
        }

        private static ResultRow BuildResultRow(string key)
        {
            var row = new GameObject("SearchRow_" + key, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(_resultsContent, false);

            var le = row.GetComponent<LayoutElement>();
            le.minHeight = 42f;
            le.preferredHeight = 42f;

            var bg = row.GetComponent<Image>();
            bg.sprite = _valheimRowSprite ?? _valheimInsetSprite ?? _roundedRectSprite;
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.padding = new RectOffset(6, 6, 4, 4);
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconGo.transform.SetParent(row.transform, false);
            var iconLE = iconGo.GetComponent<LayoutElement>();
            iconLE.minWidth = 30f;
            iconLE.preferredWidth = 30f;
            iconLE.minHeight = 30f;
            iconLE.preferredHeight = 30f;
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var textCol = new GameObject("TextCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            textCol.transform.SetParent(row.transform, false);
            var tcLE = textCol.GetComponent<LayoutElement>();
            tcLE.flexibleWidth = 1f;
            tcLE.minHeight = 34f;
            var tcVlg = textCol.GetComponent<VerticalLayoutGroup>();
            tcVlg.spacing = 0f;
            tcVlg.childControlWidth = true;
            tcVlg.childControlHeight = true;
            tcVlg.childForceExpandWidth = true;
            tcVlg.childForceExpandHeight = false;

            var nameTxt = CreateText(textCol.transform, "Name", "", 16f, ValheimText, TextAlignmentOptions.BottomLeft);
            nameTxt.overflowMode = TextOverflowModes.Ellipsis;
            nameTxt.textWrappingMode = TextWrappingModes.NoWrap;
            nameTxt.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

            var subTxt = CreateText(textCol.transform, "Sub", "", 12f, ValheimMuted, TextAlignmentOptions.TopLeft);
            subTxt.overflowMode = TextOverflowModes.Ellipsis;
            subTxt.textWrappingMode = TextWrappingModes.NoWrap;
            subTxt.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;

            var bagBtn = CreateValheimButton(row.transform, "BagBtn", "Bag", 50f, CyberCyan, out var bagLabel, out _, withGlow: false);
            var destinationBtn = CreateValheimButton(row.transform, "DestinationBtn", "Chest", 58f, ValheimGold, out var destinationLabel, out _, withGlow: false);
            var pingBtn = CreateValheimButton(row.transform, "PingBtn", "Ping", 44f, ValheimText, out _, out _, withGlow: false);
            bagBtn.GetComponent<LayoutElement>().minHeight = 28f;
            destinationBtn.GetComponent<LayoutElement>().minHeight = 28f;
            pingBtn.GetComponent<LayoutElement>().minHeight = 28f;

            var result = new ResultRow
            {
                Root = row,
                Background = bg,
                Icon = iconImg,
                Name = nameTxt,
                Stats = subTxt,
                BagLabel = bagLabel,
                DestinationButton = destinationBtn,
                DestinationLabel = destinationLabel,
                PingButton = pingBtn
            };
            bagBtn.onClick.AddListener(() => PullFromRow(result, toOpenContainer: false));
            destinationBtn.onClick.AddListener(() => PullFromRow(result, toOpenContainer: true));
            pingBtn.onClick.AddListener(() =>
            {
                BaseSearchEngine.PingChests(result.Entry);
                UpdateStatusFooter();
            });
            return result;
        }

        private static void UpdateResultRow(ResultRow row, BaseSearchEntry entry, int index, bool hasDestination, string destinationLabel, bool showPing)
        {
            row.Entry = entry;
            row.Background.color = index % 2 == 0 ? RowTintEven : RowTintOdd;
            row.Icon.sprite = entry.Icon;
            row.Icon.enabled = entry.Icon != null;
            string foodTag = SortAndSearchPlugin.ShowFoodBadges.Value && entry.SampleItem?.m_shared != null
                ? RecipeSorter.GetFoodBadgeText(entry.SampleItem.m_shared, richText: true)
                : "";
            row.Name.text = entry.LocalizedName + foodTag;
            row.Stats.text = $"{entry.TotalCount} total · {entry.Chests.Count} {(entry.Chests.Count == 1 ? "chest" : "chests")} · {Mathf.RoundToInt(entry.NearestDistance)}m";
            row.DestinationButton.gameObject.SetActive(hasDestination);
            row.DestinationLabel.text = destinationLabel;
            row.PingButton.gameObject.SetActive(showPing);
            if (row.Root.transform.GetSiblingIndex() != index) row.Root.transform.SetSiblingIndex(index);
        }

        private static int KeepCount => _keepOneEnabled ? Math.Max(1, SortAndSearchPlugin.KeepInChest.Value) : 0;

        private static void PullFromRow(ResultRow row, bool toOpenContainer)
        {
            var current = BaseSearchEngine.GetCurrentOpenContainer();
            _resultsDirty = true;
            if (current != _resultsDestination || (toOpenContainer && current == null)) return;

            BaseSearchEngine.PullItem(row.Entry, toOpenContainer ? current : null, ReadPullModifier(), KeepCount);
            UpdateStatusFooter();
        }

        private static PullAmountMode ReadPullModifier()
        {
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                return PullAmountMode.AllAvailable;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                return PullAmountMode.SingleItem;
            return PullAmountMode.OneStack;
        }

        private static void UpdateRecipeBarLabels()
        {
            if (_sortModeLabel != null)
            {
                _sortModeLabel.text = SortAndSearchPlugin.ActiveRecipeSortMode.Value.ToString();
            }
            if (_craftableLabel != null)
            {
                bool cf = SortAndSearchPlugin.CraftableFirst.Value;
                _craftableLabel.text = cf ? "Craft+" : "All";
                _craftableLabel.color = cf ? CyberCyan : ValheimMuted;
                if (_craftableGlow != null)
                    _craftableGlow.color = cf
                        ? CyanGlow(0.24f * GlowStrength)
                        : Color.clear;
            }
        }

        private static void UpdateCategoryTabVisuals()
        {
            float glow = GlowStrength;
            foreach (var kv in _catButtons)
            {
                bool active = kv.Key == _activeTab;
                if (_catLabels.TryGetValue(kv.Key, out var lbl) && lbl != null)
                    lbl.color = active ? CyberCyan : ValheimText;
                if (_catGlows.TryGetValue(kv.Key, out var gl) && gl != null)
                    gl.color = active ? CyanGlow(0.24f * glow) : Color.clear;
            }
        }

        private static void UpdateKeepOneVisual()
        {
            if (_keepOneLabel == null) return;
            int keepCfg = Math.Max(1, SortAndSearchPlugin.KeepInChest.Value);
            _keepOneLabel.text = _keepOneEnabled ? $"[✓] Keep {keepCfg}" : "[ ] Take Last";
            _keepOneLabel.color = _keepOneEnabled ? CyberCyan : ValheimGold;
            if (_keepOneGlow != null)
                _keepOneGlow.color = _keepOneEnabled
                    ? CyanGlow(0.24f * GlowStrength)
                    : Color.clear;
        }

        private static void UpdateStatusFooter()
        {
            if (_statusFooterText == null) return;
            if (!string.IsNullOrEmpty(BaseSearchEngine.LastStatusMessage) && Time.unscaledTime - BaseSearchEngine.LastStatusTime < 8f)
            {
                string hex = ColorUtility.ToHtmlStringRGB(CyberCyan);
                _statusFooterText.text = $"<color=#{hex}>{BaseSearchEngine.LastStatusMessage}</color>";
            }
            else
            {
                _statusFooterText.text = "Click = stack   ·   Shift+Click = 1   ·   Ctrl+Click = all";
            }
        }

        // ---------------- Native uGUI Component Builders ----------------

        private static GameObject CreateRow(Transform parent, string name, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            return go;
        }

        private static void AddCategoryButton(Transform parent, string label, SearchCategoryTab tab)
        {
            var btn = CreateValheimButton(parent, "Cat_" + label, label, 0f, ValheimText, out var txt, out var glow);
            var le = btn.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 36f;
            btn.onClick.AddListener(() =>
            {
                _activeTab = tab;
                UpdateCategoryTabVisuals();
                _resultsDirty = true;
                _scrollResultsToTop = true;
            });
            _catButtons[tab] = btn;
            _catLabels[tab] = txt;
            _catGlows[tab] = glow;
        }

        private static Button CreateValheimButton(
            Transform parent,
            string name,
            string text,
            float width,
            Color textColor,
            out TMP_Text labelOut,
            out Image glowOut,
            bool withGlow = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            var le = go.GetComponent<LayoutElement>();
            if (width > 0f)
            {
                le.minWidth = width;
                le.preferredWidth = width;
            }

            var img = go.GetComponent<Image>();
            img.sprite = _valheimButtonSprite ?? _roundedRectSprite;
            img.type = Image.Type.Sliced;
            img.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            if (_valheimButtonTransition == Selectable.Transition.SpriteSwap && _valheimButtonSprite != null)
            {
                btn.transition = Selectable.Transition.SpriteSwap;
                btn.spriteState = _valheimButtonSpriteState;
            }
            else
            {
                var colors = btn.colors;
                colors.normalColor = new Color(0.84f, 0.86f, 0.90f, 1f);
                colors.highlightedColor = Color.white;
                colors.pressedColor = new Color(0.65f, 0.78f, 0.82f, 1f);
                colors.selectedColor = colors.normalColor;
                btn.colors = colors;
            }

            glowOut = withGlow ? CreateGlowOverlay(go.transform, "Glow", expand: 3f, alpha: 0f) : null;

            labelOut = CreateText(go.transform, "Label", text, 12f, textColor, TextAlignmentOptions.Center);
            labelOut.fontStyle = FontStyles.Bold;
            labelOut.enableAutoSizing = true;
            labelOut.fontSizeMin = 9.5f;
            labelOut.textWrappingMode = TextWrappingModes.NoWrap;
            labelOut.fontSizeMax = 14f;
            StretchFill(labelOut.rectTransform, 3f);

            return btn;
        }

        private static TMP_InputField CreateValheimInputField(
            Transform parent,
            string name,
            string placeholder,
            out Image glowOut,
            out GameObject clearBtnOut)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            var input = root.AddComponent<TMP_InputField>();

            var le = root.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 80f;

            var bg = root.GetComponent<Image>();
            bg.sprite = _valheimInsetSprite ?? _roundedRectSprite;
            bg.type = Image.Type.Sliced;
            bg.color = DarkInputBg;

            glowOut = CreateGlowOverlay(root.transform, "InputCyberGlow", expand: 3f, alpha: 0f);

            var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(root.transform, false);
            var taRT = textArea.GetComponent<RectTransform>();
            taRT.anchorMin = Vector2.zero;
            taRT.anchorMax = Vector2.one;
            taRT.offsetMin = new Vector2(8f, 2f);
            taRT.offsetMax = new Vector2(-24f, -2f);

            var ph = CreateText(textArea.transform, "Placeholder", placeholder, 12f, new Color(0.56f, 0.65f, 0.70f, 0.85f), TextAlignmentOptions.MidlineLeft);
            ph.fontStyle = FontStyles.Italic;
            ph.textWrappingMode = TextWrappingModes.NoWrap;
            StretchFill(ph.rectTransform);

            var txt = CreateText(textArea.transform, "Text", "", 12.5f, ValheimText, TextAlignmentOptions.MidlineLeft);
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            StretchFill(txt.rectTransform);

            var clearGo = new GameObject("ClearBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            clearGo.transform.SetParent(root.transform, false);
            var clearRT = clearGo.GetComponent<RectTransform>();
            clearRT.anchorMin = new Vector2(1f, 0.5f);
            clearRT.anchorMax = new Vector2(1f, 0.5f);
            clearRT.pivot = new Vector2(1f, 0.5f);
            clearRT.sizeDelta = new Vector2(20f, 20f);
            clearRT.anchoredPosition = new Vector2(-3f, 0f);
            clearGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            var clearTxt = CreateText(clearGo.transform, "X", "×", 14f, CyberCyan, TextAlignmentOptions.Center);
            clearTxt.fontStyle = FontStyles.Bold;
            StretchFill(clearTxt.rectTransform);
            clearBtnOut = clearGo;

            input.textViewport = taRT;
            input.textComponent = txt;
            input.placeholder = ph;
            input.targetGraphic = bg;
            input.transition = Selectable.Transition.None;
            input.caretColor = CyberCyan;
            input.customCaretColor = true;
            input.caretWidth = 2;
            input.selectionColor = new Color(CyberCyan.r, CyberCyan.g, CyberCyan.b, 0.38f);
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.richText = false;
            input.restoreOriginalTextOnEscape = false;
            input.onEndEdit.AddListener(_ => SortAndSearchPlugin.FocusGraceFrames = 2);

            root.SetActive(true);
            return input;
        }

        private static TMP_Text CreateText(Transform parent, string name, string value, float size, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (_valheimFont != null) tmp.font = _valheimFont;
            if (_valheimFontMat != null) tmp.fontSharedMaterial = _valheimFontMat;
            tmp.text = value;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Image CreateGlowOverlay(Transform parent, string name, float expand, float alpha)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.transform.SetAsLastSibling();
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-expand, -expand);
            rt.offsetMax = new Vector2(expand, expand);

            var img = go.GetComponent<Image>();
            img.sprite = _softGlowSprite;
            img.type = Image.Type.Sliced;
            img.color = new Color(CyberCyan.r, CyberCyan.g, CyberCyan.b, alpha);
            img.raycastTarget = false;
            return img;
        }

        private static void StretchFill(RectTransform rt, float pad = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
        }

        /// <summary>
        /// Smooth 9-sliced rounded cyan glow frame sprite with soft feathered alpha falloff (zero hard corners).
        /// </summary>
        private static Sprite CreateSoftGlowFrameSprite(int size, int cornerRadius, int feather)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;

            float half = size * 0.5f;
            float innerHalf = half - feather;
            float r = Mathf.Max(2f, cornerRadius);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs((x + 0.5f) - half) - (innerHalf - r);
                    float py = Mathf.Abs((y + 0.5f) - half) - (innerHalf - r);
                    float outside = Mathf.Sqrt(Mathf.Max(px, 0f) * Mathf.Max(px, 0f) + Mathf.Max(py, 0f) * Mathf.Max(py, 0f));
                    float inside = Mathf.Min(Mathf.Max(px, py), 0f);
                    float sd = outside + inside - r;

                    float a;
                    if (sd >= 0f)
                    {
                        float t = Mathf.Clamp01(1f - sd / feather);
                        a = t * t * t * 0.92f;
                    }
                    else
                    {
                        float t = Mathf.Clamp01(1f - (-sd) / 3.2f);
                        a = t * t * 0.85f;
                    }

                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();

            float border = feather + r;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
        }

        /// <summary>
        /// Smooth 9-sliced rounded dark fill sprite for inputs and scroll areas (zero harsh square corners).
        /// </summary>
        private static Sprite CreateRoundedPanelSprite(int size, int cornerRadius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;

            float half = size * 0.5f;
            float innerHalf = half - 1.5f;
            float r = Mathf.Max(2f, cornerRadius);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs((x + 0.5f) - half) - (innerHalf - r);
                    float py = Mathf.Abs((y + 0.5f) - half) - (innerHalf - r);
                    float outside = Mathf.Sqrt(Mathf.Max(px, 0f) * Mathf.Max(px, 0f) + Mathf.Max(py, 0f) * Mathf.Max(py, 0f));
                    float inside = Mathf.Min(Mathf.Max(px, py), 0f);
                    float sd = outside + inside - r;

                    float a = Mathf.Clamp01(0.5f - sd);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();

            float border = r + 2f;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
        }
    }
}
