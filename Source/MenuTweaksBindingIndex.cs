using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.MenuTweaks;

internal static class MenuTweaksBindingIndex {
    public static List<MenuTweaksGlobalBindingEntry> Collect() {
        List<MenuTweaksGlobalBindingEntry> entries = new();

        foreach (EverestModule module in Everest.Modules) {
            if (module == null || module.SettingsType == null || module._Settings == null) {
                continue;
            }

            PropertyInfo[] properties;
            try {
                properties = module.SettingsType.GetProperties(BindingFlags.Instance | BindingFlags.Public);
            } catch (Exception e) {
                Logger.Warn(nameof(MenuTweaksModule), $"Failed to inspect settings for {GetModuleName(module)}.");
                Logger.LogDetailed(e);
                continue;
            }

            foreach (PropertyInfo property in properties) {
                if (!property.CanRead || !typeof(ButtonBinding).IsAssignableFrom(property.PropertyType)) {
                    continue;
                }

                ButtonBinding binding;
                try {
                    binding = property.GetValue(module._Settings) as ButtonBinding;
                } catch (Exception e) {
                    Logger.Warn(nameof(MenuTweaksModule), $"Failed to read binding {property.Name} from {GetModuleName(module)}.");
                    Logger.LogDetailed(e);
                    continue;
                }

                if (binding == null) {
                    continue;
                }

                entries.Add(new MenuTweaksGlobalBindingEntry(
                    GetModuleName(module),
                    module.Metadata?.VersionString ?? string.Empty,
                    property.Name,
                    GetSettingName(property),
                    CleanKeys(binding.Keys),
                    CleanMouseButtons(binding.MouseButtons)
                ));
            }
        }

        entries.Sort((a, b) => {
            int module = string.Compare(a.ModuleName, b.ModuleName, StringComparison.OrdinalIgnoreCase);
            return module != 0
                ? module
                : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
        });

        return entries;
    }

    private static string GetModuleName(EverestModule module) {
        return module.Metadata?.Name ?? module.GetType().Name;
    }

    private static string GetSettingName(PropertyInfo property) {
        string dialogKey = property.GetCustomAttribute<SettingNameAttribute>()?.Name;
        if (!string.IsNullOrWhiteSpace(dialogKey) && Dialog.Has(dialogKey)) {
            return Dialog.Clean(dialogKey);
        }

        return property.Name.SpacedPascalCase();
    }

    private static List<Keys> CleanKeys(List<Keys> keys) {
        return keys?
            .Where(key => key != Keys.None)
            .Distinct()
            .ToList() ?? new List<Keys>();
    }

    private static List<MInput.MouseData.MouseButtons> CleanMouseButtons(List<MInput.MouseData.MouseButtons> buttons) {
        return buttons?
            .Distinct()
            .ToList() ?? new List<MInput.MouseData.MouseButtons>();
    }
}

internal sealed class MenuTweaksGlobalBindingEntry {
    public string ModuleName { get; }
    public string ModuleVersion { get; }
    public string PropertyName { get; }
    public string DisplayName { get; }
    public List<Keys> Keys { get; }
    public List<MInput.MouseData.MouseButtons> MouseButtons { get; }

    public bool IsUnbound => Keys.Count == 0 && MouseButtons.Count == 0;

    public MenuTweaksGlobalBindingEntry(
        string moduleName,
        string moduleVersion,
        string propertyName,
        string displayName,
        List<Keys> keys,
        List<MInput.MouseData.MouseButtons> mouseButtons
    ) {
        ModuleName = moduleName;
        ModuleVersion = moduleVersion;
        PropertyName = propertyName;
        DisplayName = displayName;
        Keys = keys;
        MouseButtons = mouseButtons;
    }

}
