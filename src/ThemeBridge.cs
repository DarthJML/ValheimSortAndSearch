using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace DarthJML.SortAndSearch
{
    /// <summary>
    /// Optional reflection bridge to Robotic Inbox (Cybercrate) and AutoTorch so the in-game
    /// Theme Studio inside Sort & Search can style all three mods live with zero hard DLL dependencies.
    /// </summary>
    internal static class ThemeBridge
    {
        private const string CrateGuid = "com.darthjml.roboticinbox";
        private const string TorchGuid = "com.darthjml.autotorch";

        private static bool _probed;
        private static Type _crateType;
        private static MethodInfo _crateSetTheme;
        private static Type _torchType;
        private static MethodInfo _torchSetTheme;

        private static void EnsureProbed()
        {
            if (_probed) return;
            _probed = true;
            try
            {
                if (Chainloader.PluginInfos != null &&
                    Chainloader.PluginInfos.TryGetValue(CrateGuid, out var crateInfo) &&
                    crateInfo?.Instance != null)
                {
                    _crateType = crateInfo.Instance.GetType();
                    _crateSetTheme = _crateType.GetMethod("SetTheme", BindingFlags.Public | BindingFlags.Static);
                }
            }
            catch { }

            try
            {
                if (Chainloader.PluginInfos != null &&
                    Chainloader.PluginInfos.TryGetValue(TorchGuid, out var torchInfo) &&
                    torchInfo?.Instance != null)
                {
                    _torchType = torchInfo.Instance.GetType();
                    _torchSetTheme = _torchType.GetMethod("SetTheme", BindingFlags.Public | BindingFlags.Static);
                }
            }
            catch { }
        }

        internal static bool HasCrate
        {
            get { EnsureProbed(); return _crateType != null; }
        }

        internal static bool HasTorches
        {
            get { EnsureProbed(); return _torchType != null; }
        }

        private static T ReadConfig<T>(Type t, string fieldName, T fallback)
        {
            if (t == null) return fallback;
            try
            {
                var f = t.GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
                if (f?.GetValue(null) is ConfigEntry<T> entry) return entry.Value;
            }
            catch { }
            return fallback;
        }

        private static void WriteConfig<T>(Type t, string fieldName, T value)
        {
            if (t == null) return;
            try
            {
                var f = t.GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
                if (f?.GetValue(null) is ConfigEntry<T> entry) entry.Value = value;
            }
            catch { }
        }

        internal static string GetCrateColor() { EnsureProbed(); return ReadConfig(_crateType, "GlowColor", "Cyan"); }
        internal static string GetCrateEffect() { EnsureProbed(); return ReadConfig(_crateType, "GlowEffect", "Solid"); }
        internal static float GetCrateSpeed() { EnsureProbed(); return ReadConfig(_crateType, "GlowSpeed", 1f); }
        internal static float GetCrateIntensity() { EnsureProbed(); return ReadConfig(_crateType, "GlowIntensity", 3f); }

        internal static void SetCrate(string color, string effect, float speed, float intensity)
        {
            EnsureProbed();
            if (_crateType == null) return;
            try
            {
                if (_crateSetTheme != null)
                {
                    _crateSetTheme.Invoke(null, new object[] { color, effect, speed, intensity });
                    return;
                }
                if (!string.IsNullOrWhiteSpace(color)) WriteConfig(_crateType, "GlowColor", color.Trim());
                if (!string.IsNullOrWhiteSpace(effect)) WriteConfig(_crateType, "GlowEffect", effect.Trim());
                WriteConfig(_crateType, "GlowSpeed", Mathf.Clamp(speed, 0.2f, 3f));
                WriteConfig(_crateType, "GlowIntensity", Mathf.Clamp(intensity, 0f, 10f));
            }
            catch (Exception e)
            {
                if (SortAndSearchPlugin.DebugLog.Value) SortAndSearchPlugin.Log.LogWarning($"ThemeBridge crate err: {e.Message}");
            }
        }

        internal static string GetTorchColor() { EnsureProbed(); return ReadConfig(_torchType, "FlameColor", "Vanilla"); }
        internal static string GetTorchEffect() { EnsureProbed(); return ReadConfig(_torchType, "FlameEffect", "Solid"); }
        internal static float GetTorchSpeed() { EnsureProbed(); return ReadConfig(_torchType, "FlameSpeed", 1f); }
        internal static bool GetTorchWoodFires() { EnsureProbed(); return ReadConfig(_torchType, "ColorWoodFires", false); }

        internal static void SetTorches(string color, string effect, float speed, bool colorWoodFires)
        {
            EnsureProbed();
            if (_torchType == null) return;
            try
            {
                if (_torchSetTheme != null)
                {
                    _torchSetTheme.Invoke(null, new object[] { color, effect, speed, colorWoodFires });
                    return;
                }
                if (!string.IsNullOrWhiteSpace(color)) WriteConfig(_torchType, "FlameColor", color.Trim());
                if (!string.IsNullOrWhiteSpace(effect)) WriteConfig(_torchType, "FlameEffect", effect.Trim());
                WriteConfig(_torchType, "FlameSpeed", Mathf.Clamp(speed, 0.2f, 3f));
                WriteConfig(_torchType, "ColorWoodFires", colorWoodFires);
            }
            catch (Exception e)
            {
                if (SortAndSearchPlugin.DebugLog.Value) SortAndSearchPlugin.Log.LogWarning($"ThemeBridge torch err: {e.Message}");
            }
        }

        internal static string GetUiColor() => SortAndSearchPlugin.CurrentColorLabel();
        internal static string GetUiEffect() => SortAndSearchPlugin.ActiveEffectMode();
        internal static float GetUiSpeed() => SortAndSearchPlugin.CyberSpeed != null ? SortAndSearchPlugin.CyberSpeed.Value : 1f;

        internal static void SetUi(string color, string effect, float speed)
        {
            if (!string.IsNullOrWhiteSpace(color) && SortAndSearchPlugin.CyberColor != null)
                SortAndSearchPlugin.CyberColor.Value = color.Trim();
            if (!string.IsNullOrWhiteSpace(effect) && SortAndSearchPlugin.CyberEffect != null)
                SortAndSearchPlugin.CyberEffect.Value = effect.Trim();
            if (SortAndSearchPlugin.CyberSpeed != null)
                SortAndSearchPlugin.CyberSpeed.Value = Mathf.Clamp(speed, 0.2f, 3f);
            SortAndSearchPlugin.Instance?.Config.Save();
            SearchUI.RefreshAccentColor();
        }

        internal static void SyncAll(string color, string effect, float speed)
        {
            bool isVanilla = color != null && color.Equals("Vanilla", StringComparison.OrdinalIgnoreCase);
            string uiCrateColor = isVanilla ? "Cyan" : color;
            string crateEff = isVanilla ? "Solid" : effect;
            string uiEff = isVanilla ? "Pulse" : effect;
            string torchEff = isVanilla ? "Solid" : effect;

            SetUi(uiCrateColor, uiEff, speed);
            if (HasCrate) SetCrate(uiCrateColor, crateEff, speed, GetCrateIntensity());
            if (HasTorches) SetTorches(color, torchEff, speed, GetTorchWoodFires());
        }

        internal static string FormatShortState(string color, string effect)
        {
            if (string.Equals(effect, "Rainbow", StringComparison.OrdinalIgnoreCase)) return "Rainbow";
            if (string.Equals(effect, "Aurora", StringComparison.OrdinalIgnoreCase)) return "Aurora";
            string c = string.IsNullOrWhiteSpace(color) ? "Cyan" : color.Trim();
            if (string.Equals(effect, "Pulse", StringComparison.OrdinalIgnoreCase)) return c + " (Pulse)";
            return c;
        }
    }
}
