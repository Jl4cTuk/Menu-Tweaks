using Celeste.Mod;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MenuTweaks;

public enum MenuTweaksFilterMode {
    Linear = 0,
    Point = 1,
    Anisotropic = 2
}

public class MenuTweaksModuleSettings : EverestModuleSettings {
    [SettingName("MenuTweaks_Setting_Enabled")]
    public bool Enabled {
        get => _enabled;
        set {
            if (_enabled == value) {
                return;
            }
            bool enabling = !_enabled && value;
            _enabled = value;
            MenuTweaksModule.RequestMainMenuRebuild();
            if (enabling) {
                MenuTweaksModule.RequestSelectFirstButton();
            }
        }
    }

    private bool _enabled = false;

    [SettingIgnore]
    public bool HidePico8 { get; set; } = true;

    [SettingIgnore]
    public bool HideOptions { get; set; } = false;

    [SettingIgnore]
    public bool HideModOptions { get; set; } = false;

    [SettingIgnore]
    public bool HideCredits { get; set; } = true;

    [SettingIgnore]
    public bool HideExit { get; set; } = true;

    [SettingIgnore]
    public bool HideButtonTips { get; set; } = true;

    [SettingIgnore]
    public Keys HotkeyClimb { get; set; } = Keys.None;

    [SettingIgnore]
    public Keys HotkeyPico8 { get; set; } = Keys.None;

    [SettingIgnore]
    public Keys HotkeyOptions { get; set; } = Keys.D1;

    [SettingIgnore]
    public Keys HotkeyModOptions { get; set; } = Keys.D2;

    [SettingIgnore]
    public Keys HotkeyCredits { get; set; } = Keys.None;

    [SettingIgnore]
    public Keys HotkeyExit { get; set; } = Keys.None;

    [SettingIgnore]
    public bool EnableMainMenuSupersampling { get; set; } = false;

    [SettingIgnore]
    public bool StopMainMenuCameraRotation { get; set; } = false;

    [SettingIgnore]
    public int MainMenuSupersamplingScaleIndex { get; set; } = 1;

    [SettingIgnore]
    public MenuTweaksFilterMode FilterMode { get; set; } = MenuTweaksFilterMode.Linear;

    [SettingIgnore]
    public int AnisotropicLevelIndex { get; set; } = 0;
}
