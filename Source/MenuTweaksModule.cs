using System;
using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using FMOD.Studio;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Monocle;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.Utils;

namespace Celeste.Mod.MenuTweaks;

public class MenuTweaksModule : EverestModule {
    public static MenuTweaksModule Instance { get; private set; }
    public override Type SettingsType => typeof(MenuTweaksModuleSettings);
    public static MenuTweaksModuleSettings Settings => (MenuTweaksModuleSettings) Instance._Settings;

    private const string ModOptionsButtonTypeName = "Celeste.Mod.UI.MainMenuModOptionsButton";
    private const string ClimbButtonTypeName = "Celeste.MainMenuClimb";

    private static bool loggedMenuButtons;
    private static Action onClimbAction;
    private static Action onPico8Action;
    private static Action onOptionsAction;
    private static Action onModOptionsAction;
    private static Action onCreditsAction;
    private static Action onExitAction;
    private static bool forceSelectFirstButton;
    private static string lastLanguageToken;
    public static bool DebugLoggingEnabled = false;

    private static readonly float[] SupersamplingScales = { 1.25f, 1.5f, 2f, 4f, 8f };
    private static readonly int[] AnisotropicLevels = { 4, 8, 16 };
    private static readonly SamplerState[] AnisotropicSamplers = {
        CreateAnisotropicSampler(4),
        CreateAnisotropicSampler(8),
        CreateAnisotropicSampler(16)
    };

    private static readonly FieldInfo LastCameraRotationField = typeof(MountainModel).GetField("lastCameraRotation", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BufferField = typeof(MountainModel).GetField("buffer", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BlurAField = typeof(MountainModel).GetField("blurA", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BlurBField = typeof(MountainModel).GetField("blurB", BindingFlags.Instance | BindingFlags.NonPublic);
    private static MountainModel frozenCameraModel;
    private static bool hasFrozenCameraState;
    private static Vector3 frozenCameraPosition;
    private static Vector3 frozenCameraTarget;
    private static Quaternion frozenCameraRotation;
    private static bool renderingSupersampledMountainPass;
    private static int supersampledPassBaseWidth;
    private static int supersampledPassBaseHeight;

    public MenuTweaksModule() {
        Instance = this;
#if DEBUG
        Logger.SetLogLevel(nameof(MenuTweaksModule), LogLevel.Verbose);
#else
        Logger.SetLogLevel(nameof(MenuTweaksModule), LogLevel.Info);
#endif
    }

    public override void Load() {
        Everest.Events.MainMenu.OnCreateButtons += OnMainMenuCreateButtons;
        IL.Celeste.Overworld.InputEntity.Render += OnOverworldInputEntityRenderIL;
        On.Celeste.OuiMainMenu.Update += OnOuiMainMenuUpdate;
        On.Celeste.Settings.Reload += OnSettingsReload;
        IL.Celeste.MountainModel.ResetRenderTargets += ILPatchMountainResetRenderTargets;
        IL.Celeste.MountainModel.BeforeRender += ILPatchMountainBeforeRenderFadeRect;
        On.Celeste.MountainModel.BeforeRender += OnMountainModelBeforeRender;
        On.Celeste.MountainModel.Render += OnMountainModelRender;
        On.Celeste.MountainModel.Update += OnMountainModelUpdate;
        On.Celeste.ScreenWipe.DrawPrimitives += OnScreenWipeDrawPrimitives;
    }

    public override void Unload() {
        Everest.Events.MainMenu.OnCreateButtons -= OnMainMenuCreateButtons;
        IL.Celeste.Overworld.InputEntity.Render -= OnOverworldInputEntityRenderIL;
        On.Celeste.OuiMainMenu.Update -= OnOuiMainMenuUpdate;
        On.Celeste.Settings.Reload -= OnSettingsReload;
        On.Celeste.MountainModel.Update -= OnMountainModelUpdate;
        On.Celeste.MountainModel.Render -= OnMountainModelRender;
        On.Celeste.MountainModel.BeforeRender -= OnMountainModelBeforeRender;
        IL.Celeste.MountainModel.BeforeRender -= ILPatchMountainBeforeRenderFadeRect;
        IL.Celeste.MountainModel.ResetRenderTargets -= ILPatchMountainResetRenderTargets;
        On.Celeste.ScreenWipe.DrawPrimitives -= OnScreenWipeDrawPrimitives;
        ClearFrozenCameraState();
        ClearSupersampledMountainPassState();
    }

    public override void CreateModMenuSection(TextMenu menu, bool inGame, EventInstance snapshot) {
        menu.Add(new TextMenu.SubHeader(Dialog.Clean("MenuTweaks") + " | v." + Instance.Metadata.VersionString));

        EaseInSubMenu menuItemsSubMenu = new EaseInSubMenu(Dialog.Clean("MenuTweaks_Setting_MenuItems"), false);
        menuItemsSubMenu.Add(new TextMenu.OnOff(Dialog.Clean("MenuTweaks_Setting_HidePico8"), Settings.HidePico8).Change(value => {
                Settings.HidePico8 = value;
                if (value) {
                    RequestSelectFirstButton();
                }
                RequestMainMenuRebuild();
            }));
        menuItemsSubMenu.Add(new TextMenu.OnOff(Dialog.Clean("MenuTweaks_Setting_HideOptions"), Settings.HideOptions).Change(value => {
                Settings.HideOptions = value;
                if (value) {
                    RequestSelectFirstButton();
                }
                RequestMainMenuRebuild();
            }));
        menuItemsSubMenu.Add(new TextMenu.OnOff(Dialog.Clean("MenuTweaks_Setting_HideModOptions"), Settings.HideModOptions).Change(value => {
                Settings.HideModOptions = value;
                if (value) {
                    RequestSelectFirstButton();
                }
                RequestMainMenuRebuild();
            }));
        menuItemsSubMenu.Add(new TextMenu.OnOff(Dialog.Clean("MenuTweaks_Setting_HideCredits"), Settings.HideCredits).Change(value => {
                Settings.HideCredits = value;
                if (value) {
                    RequestSelectFirstButton();
                }
                RequestMainMenuRebuild();
            }));
        menuItemsSubMenu.Add(new TextMenu.OnOff(Dialog.Clean("MenuTweaks_Setting_HideExit"), Settings.HideExit).Change(value => {
                Settings.HideExit = value;
                if (value) {
                    RequestSelectFirstButton();
                }
                RequestMainMenuRebuild();
            }));
        menuItemsSubMenu.Add(new TextMenu.OnOff(Dialog.Clean("MenuTweaks_Setting_HideButtonTips"), Settings.HideButtonTips).Change(value => {
                Settings.HideButtonTips = value;
            }));
        TextMenu.Item hotkeyConfigButton = new TextMenu.Button(Dialog.Clean("MenuTweaks_Setting_HotkeyConfig")).Pressed(() => {
            menu.Focused = false;
            MenuTweaksHotkeyConfigUi hotkeyConfigUi = new() {
                OnClose = () => menu.Focused = true
            };
            Engine.Scene.Add(hotkeyConfigUi);
            Engine.Scene.OnEndOfFrame += () => Engine.Scene.Entities.UpdateLists();
        });
        TextMenu.Item globalBindingsButton = new TextMenu.Button(Dialog.Clean("MenuTweaks_Setting_GlobalBindings")).Pressed(() => {
            menu.Focused = false;
            MenuTweaksGlobalBindingsUi globalBindingsUi = new() {
                OnClose = () => menu.Focused = true
            };
            Engine.Scene.Add(globalBindingsUi);
            Engine.Scene.OnEndOfFrame += () => Engine.Scene.Entities.UpdateLists();
        });

        TextMenu.Item enabledToggle = new TextMenu.OnOff(Dialog.Clean("MenuTweaks_Setting_Enabled"), Settings.Enabled).Change(value => {
            Settings.Enabled = value;
            menuItemsSubMenu.FadeVisible = value;
            hotkeyConfigButton.Visible = value;
            if (!value) {
                menuItemsSubMenu.Focused = false;
            }
        });
        menu.Add(enabledToggle);
        menuItemsSubMenu.FadeVisible = Settings.Enabled;
        menu.Add(menuItemsSubMenu);
        hotkeyConfigButton.Visible = Settings.Enabled;
        menu.Add(hotkeyConfigButton);
        menu.Add(globalBindingsButton);

        EaseInSubMenu mountainSubMenu = new EaseInSubMenu(Dialog.Clean("MenuTweaks_Setting_MountainRendering"), false);
        mountainSubMenu.FadeVisible = true;
        mountainSubMenu.Add(new TextMenu.OnOff(Dialog.Clean("MenuTweaks_Setting_EnableMainMenuSupersampling"), Settings.EnableMainMenuSupersampling)
            .Change(value => {
                Settings.EnableMainMenuSupersampling = value;
            }));
        mountainSubMenu.Add(new TextMenu.Slider(
            Dialog.Clean("MenuTweaks_Setting_MainMenuSupersamplingScale"),
            index => Dialog.Clean($"MenuTweaks_Scale_{index + 1}"),
            0,
            SupersamplingScales.Length - 1,
            ClampScaleIndex(Settings.MainMenuSupersamplingScaleIndex))
            .Change(index => {
                Settings.MainMenuSupersamplingScaleIndex = index;
            }));
        mountainSubMenu.Add(new TextMenu.Slider(
            Dialog.Clean("MenuTweaks_Setting_FilterMode"),
            index => Dialog.Clean($"MenuTweaks_Filter_{index + 1}"),
            0,
            1,
            GetFilterSliderIndex(Settings.FilterMode))
            .Change(index => {
                Settings.FilterMode = GetFilterModeFromSliderIndex(index);
            }));
        mountainSubMenu.Add(new TextMenu.Slider(
            Dialog.Clean("MenuTweaks_Setting_AnisotropicLevel"),
            index => Dialog.Clean($"MenuTweaks_Anisotropic_{index + 1}"),
            0,
            AnisotropicLevels.Length - 1,
            ClampAnisotropicIndex(Settings.AnisotropicLevelIndex))
            .Change(index => {
                Settings.AnisotropicLevelIndex = ClampAnisotropicIndex(index);
            }));
        menu.Add(mountainSubMenu);
    }

    private static void OnOverworldInputEntityRenderIL(ILContext il) {
        MethodInfo target = typeof(ButtonUI).GetMethod(
            "Render",
            BindingFlags.Static | BindingFlags.Public,
            null,
            new[] { typeof(Vector2), typeof(string), typeof(VirtualButton), typeof(float), typeof(float), typeof(float), typeof(float) },
            null
        );
        MethodInfo replacement = typeof(MenuTweaksModule).GetMethod(
            nameof(RenderButtonPromptFiltered),
            BindingFlags.Static | BindingFlags.NonPublic
        );
        if (target == null || replacement == null) {
            return;
        }

        ILCursor cursor = new ILCursor(il);
        while (cursor.TryGotoNext(MoveType.After, instr => instr.MatchCall(target))) {
            cursor.Prev.Operand = replacement;
        }
    }

    private static void RenderButtonPromptFiltered(
        Vector2 position,
        string text,
        VirtualButton button,
        float scale,
        float alpha,
        float textScale,
        float wiggle
    ) {
        if (Settings.Enabled && Settings.HideButtonTips && (button == Input.MenuCancel || button == Input.MenuConfirm)) {
            return;
        }
        ButtonUI.Render(position, text, button, scale, alpha, textScale, wiggle);
    }

    private static void OnMainMenuCreateButtons(OuiMainMenu menu, List<MenuButton> buttons) {
        if (buttons == null || buttons.Count == 0) {
            return;
        }
        LogMenuButtonsOnce(buttons);
        if (!Settings.Enabled) {
            return;
        }
        CaptureMenuActions(menu, buttons);
        RemoveTargetButtons(menu, buttons);
        if (forceSelectFirstButton) {
            if (TrySelectFirstButton(menu, buttons)) {
                forceSelectFirstButton = false;
            }
        }
    }

    private static void OnOuiMainMenuUpdate(On.Celeste.OuiMainMenu.orig_Update orig, OuiMainMenu self) {
        NormalizeMainMenuSelection(self, preferFirst: forceSelectFirstButton);
        orig(self);
        NormalizeMainMenuSelection(self, preferFirst: forceSelectFirstButton);

        string languageToken = GetLanguageToken();
        if (lastLanguageToken == null) {
            lastLanguageToken = languageToken;
        } else if (!string.Equals(lastLanguageToken, languageToken, StringComparison.Ordinal)) {
            lastLanguageToken = languageToken;
            if (Settings.Enabled) {
                forceSelectFirstButton = true;
            }
            self.NeedsRebuild();
            return;
        }

        if (!self.Focused) {
            return;
        }
        if (!Settings.Enabled) {
            return;
        }

        LogCPressDebug(self);

        if (forceSelectFirstButton) {
            List<MenuButton> buttons = GetButtons(self);
            if (TrySelectFirstButton(self, buttons)) {
                forceSelectFirstButton = false;
            }
        }

        if (TryInvokeHotkey(Settings.HotkeyClimb, onClimbAction, "Climb")) return;
        if (TryInvokeHotkey(Settings.HotkeyPico8, onPico8Action, "PICO-8")) return;
        if (TryInvokeHotkey(Settings.HotkeyOptions, onOptionsAction, "Options")) return;
        if (TryInvokeHotkey(Settings.HotkeyModOptions, onModOptionsAction, "Mod Options")) return;
        if (TryInvokeHotkey(Settings.HotkeyCredits, onCreditsAction, "Credits")) return;
        TryInvokeHotkey(Settings.HotkeyExit, onExitAction, "Exit");
    }

    private static void CaptureMenuActions(OuiMainMenu menu, List<MenuButton> buttons) {
        onClimbAction = null;
        onPico8Action = null;
        onOptionsAction = null;
        onModOptionsAction = null;
        onCreditsAction = null;
        onExitAction = null;

        foreach (MenuButton button in buttons) {
            if (button == null || button.OnConfirm == null) {
                continue;
            }

            string typeName = button.GetType().FullName ?? "";
            if (onClimbAction == null &&
                (string.Equals(typeName, ClimbButtonTypeName, StringComparison.Ordinal) || IsMainMenuHandler(button, menu, "OnBegin"))) {
                onClimbAction = button.OnConfirm;
            }
            if (onPico8Action == null && IsMainMenuHandler(button, menu, "OnPico8")) {
                onPico8Action = button.OnConfirm;
            }
            if (onModOptionsAction == null &&
                string.Equals(typeName, ModOptionsButtonTypeName, StringComparison.Ordinal)) {
                onModOptionsAction = button.OnConfirm;
            }

            if (onOptionsAction == null && IsMainMenuHandler(button, menu, "OnOptions")) {
                onOptionsAction = button.OnConfirm;
            }
            if (onCreditsAction == null && IsMainMenuHandler(button, menu, "OnCredits")) {
                onCreditsAction = button.OnConfirm;
            }
            if (onExitAction == null && IsMainMenuHandler(button, menu, "OnExit")) {
                onExitAction = button.OnConfirm;
            }

            if (onClimbAction != null &&
                onPico8Action != null &&
                onOptionsAction != null &&
                onModOptionsAction != null &&
                onCreditsAction != null &&
                onExitAction != null) {
                break;
            }
        }
    }

    private static void OnSettingsReload(On.Celeste.Settings.orig_Reload orig) {
        orig();
        if (Settings.Enabled) {
            RequestSelectFirstButton();
        }
        RequestMainMenuRebuild();
    }

    private static bool IsMainMenuHandler(MenuButton button, OuiMainMenu menu, string methodName) {
        return button.OnConfirm != null &&
               button.OnConfirm.Target == menu &&
               string.Equals(button.OnConfirm.Method.Name, methodName, StringComparison.Ordinal);
    }

    private static bool TryInvokeHotkey(Keys key, Action action, string actionName) {
        if (action == null || key == Keys.None) {
            return false;
        }
        if (!MInput.Keyboard.Pressed(key)) {
            return false;
        }

        DebugLog($"Hotkey pressed: key={key}, action={actionName}, targetMethod={action.Method.Name}");
        action.Invoke();
        return true;
    }

    private static void LogCPressDebug(OuiMainMenu menu) {
        if (!DebugLoggingEnabled) {
            return;
        }
        if (!MInput.Keyboard.Pressed(Keys.C)) {
            return;
        }

        List<MenuButton> buttons = GetButtons(menu);
        int selectedIndex = GetSelectedIndex(menu);

        DebugLog(
            $"Key C pressed. selectedIndex={selectedIndex}, buttonsCount={(buttons?.Count ?? 0)}, focused={menu.Focused}, visible={menu.Visible}");
        DebugLog(
            $"Hotkey bindings: Climb={Settings.HotkeyClimb}, PICO-8={Settings.HotkeyPico8}, Options={Settings.HotkeyOptions}, ModOptions={Settings.HotkeyModOptions}, Credits={Settings.HotkeyCredits}, Exit={Settings.HotkeyExit}");

        if (buttons == null || buttons.Count == 0) {
            return;
        }

        for (int i = 0; i < buttons.Count; i++) {
            MenuButton button = buttons[i];
            if (button == null || !button.Selected) {
                continue;
            }

            string typeName = button.GetType().FullName ?? "<unknown>";
            string label = GetStringField(button, "label") ?? "<none>";
            string onConfirm = button.OnConfirm?.Method?.Name ?? "<none>";
            DebugLog(
                $"Selected button on C: index={i}, type={typeName}, label={label}, onConfirm={onConfirm}");
        }
    }

    private static void NormalizeMainMenuSelection(OuiMainMenu menu, bool preferFirst) {
        List<MenuButton> buttons = GetButtons(menu);
        if (buttons == null || buttons.Count == 0) {
            return;
        }

        int selectedIndex = GetSelectedIndex(menu);
        int selectedCount = 0;
        int firstSelectedIndex = -1;
        int firstValidIndex = -1;
        int climbIndex = -1;

        for (int i = 0; i < buttons.Count; i++) {
            MenuButton b = buttons[i];
            if (b == null) {
                continue;
            }

            if (firstValidIndex == -1) {
                firstValidIndex = i;
            }
            if (climbIndex == -1 && string.Equals(b.GetType().FullName, ClimbButtonTypeName, StringComparison.Ordinal)) {
                climbIndex = i;
            }
            if (b.Selected) {
                selectedCount++;
                if (firstSelectedIndex == -1) {
                    firstSelectedIndex = i;
                }
            }
        }

        int targetIndex;
        if (firstValidIndex == -1) {
            return;
        } else if (preferFirst || forceSelectFirstButton) {
            targetIndex = firstValidIndex;
        } else if (selectedCount == 1 && firstSelectedIndex >= 0) {
            targetIndex = firstSelectedIndex;
        } else if (selectedIndex >= 0 && selectedIndex < buttons.Count && buttons[selectedIndex] != null) {
            targetIndex = selectedIndex;
        } else if (climbIndex >= 0) {
            targetIndex = climbIndex;
        } else {
            targetIndex = firstValidIndex;
        }

        MenuButton target = buttons[targetIndex];
        if (menu.Scene == null || target.Scene == null) {
            SetSelectedIndex(menu, targetIndex);
            forceSelectFirstButton = true;
            return;
        }

        bool alreadySingleTarget = selectedCount == 1 && firstSelectedIndex == targetIndex;
        if (!alreadySingleTarget) {
            MenuButton.ClearSelection(menu.Scene);
            target.Selected = true;
        }
        SetSelectedIndex(menu, targetIndex);
        if (preferFirst && targetIndex == firstValidIndex) {
            forceSelectFirstButton = false;
        }
    }

    private static void RemoveTargetButtons(OuiMainMenu menu, List<MenuButton> buttons) {
        if (buttons == null || buttons.Count == 0) {
            return;
        }

        int selectedIndex = GetSelectedIndex(menu);
        bool selectionRemoved = false;
        bool removed = false;
        List<MenuButton> removedButtons = null;
        for (int i = buttons.Count - 1; i >= 0; i--) {
            MenuButton button = buttons[i];
            if (IsTargetButton(menu, button)) {
                if (i == selectedIndex) {
                    selectionRemoved = true;
                }
                if (i < selectedIndex) {
                    selectedIndex--;
                }
                removedButtons ??= new List<MenuButton>();
                removedButtons.Add(button);
                buttons.RemoveAt(i);
                removed = true;
            }
        }

        if (removed && removedButtons != null) {
            foreach (MenuButton removedButton in removedButtons) {
                RelinkNeighbors(buttons, removedButton);
                removedButton.RemoveSelf();
            }
        }

        if (removed && (selectionRemoved || selectedIndex < 0 || selectedIndex >= buttons.Count)) {
            EnsureSelection(menu, buttons);
            forceSelectFirstButton = true;
        }
    }

    private static int GetSelectedIndex(OuiMainMenu menu) {
        try {
            return new DynamicData(menu).Get<int>("selectedIndex");
        }
        catch {
            return -1;
        }
    }

    private static List<MenuButton> GetButtons(OuiMainMenu menu) {
        try {
            return new DynamicData(menu).Get<List<MenuButton>>("buttons");
        }
        catch {
            return null;
        }
    }

    private static void LogMenuButtonsOnce(List<MenuButton> buttons) {
        if (!DebugLoggingEnabled) {
            return;
        }
        if (loggedMenuButtons) {
            return;
        }
        if (buttons == null || buttons.Count == 0) {
            return;
        }

        loggedMenuButtons = true;

        DebugLog("Main menu buttons:");
        for (int i = 0; i < buttons.Count; i++) {
            MenuButton button = buttons[i];
            if (button == null) {
                DebugLog($"  [{i}] <null>");
                continue;
            }

            string typeName = button.GetType().FullName ?? "<unknown>";
            string labelName = GetStringProperty(button, "LabelName") ?? "<none>";
            string label = GetStringField(button, "label") ?? "<none>";
            string onConfirm = button.OnConfirm?.Method?.Name ?? "<none>";

            DebugLog(
                $"  [{i}] type={typeName} labelName={labelName} label={label} onConfirm={onConfirm}");
        }
    }

    private static void DebugLog(string message) {
        if (!DebugLoggingEnabled) {
            return;
        }
        Logger.Info(nameof(MenuTweaksModule), message);
    }

    private static void LogTransitionDebug(string point, object source = null, string extra = null) {
        if (!DebugLoggingEnabled) {
            return;
        }

        string sceneName = Engine.Scene?.GetType().Name ?? "<null>";
        string currentOui = "<none>";
        if (Engine.Scene is Overworld overworld) {
            currentOui = overworld.Current?.GetType().Name ?? "<null>";
        }

        GraphicsDevice graphics = Engine.Graphics?.GraphicsDevice;
        string viewport = graphics == null ? "<null>" : $"{graphics.Viewport.Width}x{graphics.Viewport.Height}";
        string engineView = $"{Engine.ViewWidth}x{Engine.ViewHeight}";
        string sourceName = source?.GetType().Name ?? "<null>";

        DebugLog(
            $"TransitionDebug {point}: source={sourceName}, scene={sceneName}, currentOui={currentOui}, viewport={viewport}, engineView={engineView}, supersampledPass={renderingSupersampledMountainPass}, passBase={supersampledPassBaseWidth}x{supersampledPassBaseHeight}{(string.IsNullOrEmpty(extra) ? string.Empty : ", " + extra)}");
    }

    private static bool IsTargetButton(OuiMainMenu menu, MenuButton button) {
        if (button == null) {
            return false;
        }

        if (Settings.HideModOptions && MatchesButtonType(button, ModOptionsButtonTypeName)) {
            return true;
        }
        if (Settings.HideCredits && MatchesMenuButton(menu, button, "OnCredits", "MENU_CREDITS")) {
            return true;
        }
        if (Settings.HidePico8 && MatchesMenuButton(menu, button, "OnPico8", "MENU_PICO8")) {
            return true;
        }
        if (Settings.HideOptions && MatchesMenuButton(menu, button, "OnOptions", "MENU_OPTIONS")) {
            return true;
        }
        if (Settings.HideExit && MatchesMenuButton(menu, button, "OnExit", "MENU_EXIT")) {
            return true;
        }

        return false;
    }

    private static bool MatchesButtonType(MenuButton button, string targetTypeName) {
        string typeName = button.GetType().FullName ?? "";
        return string.Equals(typeName, targetTypeName, StringComparison.Ordinal);
    }

    private static bool MatchesMenuButton(OuiMainMenu menu, MenuButton button, string methodName, string labelKey) {
        if (button.OnConfirm != null &&
            button.OnConfirm.Target == menu &&
            string.Equals(button.OnConfirm.Method.Name, methodName, StringComparison.Ordinal)) {
            return true;
        }

        string labelName = GetStringProperty(button, "LabelName");
        if (!string.IsNullOrEmpty(labelName) &&
            labelName.Equals(labelKey, StringComparison.OrdinalIgnoreCase)) {
            return true;
        }

        string label = GetStringField(button, "label");
        if (!string.IsNullOrEmpty(label) &&
            string.Equals(label, Dialog.Clean(labelKey), StringComparison.Ordinal)) {
            return true;
        }

        return false;
    }

    private static void RelinkNeighbors(List<MenuButton> buttons, MenuButton removed) {
        if (removed == null || buttons == null) {
            return;
        }

        MenuButton up = removed.UpButton;
        MenuButton down = removed.DownButton;
        MenuButton left = removed.LeftButton;
        MenuButton right = removed.RightButton;

        foreach (MenuButton b in buttons) {
            if (b.UpButton == removed) b.UpButton = up;
            if (b.DownButton == removed) b.DownButton = down;
            if (b.LeftButton == removed) b.LeftButton = left;
            if (b.RightButton == removed) b.RightButton = right;
        }
    }

    private static void EnsureSelection(OuiMainMenu menu, List<MenuButton> buttons) {
        if (buttons == null || buttons.Count == 0) {
            return;
        }

        bool anySelected = false;
        foreach (MenuButton b in buttons) {
            if (b != null && b.Selected) {
                anySelected = true;
                break;
            }
        }
        if (anySelected) {
            return;
        }

        int targetIndex = -1;
        for (int i = 0; i < buttons.Count; i++) {
            MenuButton b = buttons[i];
            if (b != null && string.Equals(b.GetType().FullName, ClimbButtonTypeName, StringComparison.Ordinal)) {
                targetIndex = i;
                break;
            }
        }
        if (targetIndex == -1) {
            for (int i = 0; i < buttons.Count; i++) {
                if (buttons[i] != null) {
                    targetIndex = i;
                    break;
                }
            }
        }
        if (targetIndex != -1) {
            MenuButton target = buttons[targetIndex];
            if (menu.Scene == null || target.Scene == null) {
                SetSelectedIndex(menu, targetIndex);
                forceSelectFirstButton = true;
                return;
            }
            MenuButton.ClearSelection(menu.Scene);
            target.Selected = true;
            SetSelectedIndex(menu, targetIndex);
        }
    }

    private static bool TrySelectFirstButton(OuiMainMenu menu, List<MenuButton> buttons) {
        if (buttons == null || buttons.Count == 0) {
            return false;
        }

        int targetIndex = -1;
        for (int i = 0; i < buttons.Count; i++) {
            if (buttons[i] != null) {
                targetIndex = i;
                break;
            }
        }
        if (targetIndex == -1) {
            return false;
        }

        MenuButton target = buttons[targetIndex];
        if (target.Scene == null) {
            return false;
        }
        MenuButton.ClearSelection(menu.Scene);
        target.Selected = true;
        SetSelectedIndex(menu, targetIndex);
        return true;
    }

    private static void SetSelectedIndex(OuiMainMenu menu, int index) {
        try {
            new DynamicData(menu).Set("selectedIndex", index);
        }
        catch {
            // ignore reflection failures
        }
    }

    private static string GetStringProperty(object obj, string name) {
        try {
            PropertyInfo prop = obj.GetType().GetProperty(
                name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
            );
            if (prop != null && prop.PropertyType == typeof(string)) {
                return (string)prop.GetValue(obj);
            }
        }
        catch {
            // ignore reflection failures
        }
        return null;
    }

    private static string GetStringField(object obj, string name) {
        try {
            FieldInfo field = obj.GetType().GetField(
                name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
            );
            if (field != null && field.FieldType == typeof(string)) {
                return (string)field.GetValue(obj);
            }
        }
        catch {
            // ignore reflection failures
        }
        return null;
    }

    internal static void RequestMainMenuRebuild() {
        if (Engine.Scene is not Overworld overworld) {
            return;
        }

        OuiMainMenu menu = overworld.GetUI<OuiMainMenu>();
        menu?.NeedsRebuild();
    }

    internal static void RequestSelectFirstButton() {
        forceSelectFirstButton = true;
    }

    private static void ILPatchMountainResetRenderTargets(ILContext il) {
        ILCursor cursor = new(il);

        bool patchedWidth = false;
        bool patchedHeight = false;

        if (cursor.TryGotoNext(i => i.MatchLdcI4(1920))) {
            cursor.Next.OpCode = OpCodes.Call;
            cursor.Next.Operand = il.Import(typeof(MenuTweaksModule).GetMethod(nameof(GetMountainWidthCap), BindingFlags.NonPublic | BindingFlags.Static));
            patchedWidth = true;
        }

        if (cursor.TryGotoNext(i => i.MatchLdcI4(1080))) {
            cursor.Next.OpCode = OpCodes.Call;
            cursor.Next.Operand = il.Import(typeof(MenuTweaksModule).GetMethod(nameof(GetMountainHeightCap), BindingFlags.NonPublic | BindingFlags.Static));
            patchedHeight = true;
        }

        if (!patchedWidth || !patchedHeight) {
            Logger.Warn(nameof(MenuTweaksModule), "Failed to patch MountainModel.ResetRenderTargets clamp constants.");
        }
    }

    private static void ILPatchMountainBeforeRenderFadeRect(ILContext il) {
        ILCursor cursor = new(il);
        bool patchedAny = false;

        while (cursor.TryGotoNext(MoveType.Before, i => i.MatchLdcR4(1940f))) {
            cursor.Next.OpCode = OpCodes.Call;
            cursor.Next.Operand = il.Import(typeof(MenuTweaksModule).GetMethod(nameof(GetMountainFadeRectWidth), BindingFlags.NonPublic | BindingFlags.Static));
            patchedAny = true;
            cursor.Index++;
        }

        cursor.Index = 0;
        while (cursor.TryGotoNext(MoveType.Before, i => i.MatchLdcR4(1100f))) {
            cursor.Next.OpCode = OpCodes.Call;
            cursor.Next.Operand = il.Import(typeof(MenuTweaksModule).GetMethod(nameof(GetMountainFadeRectHeight), BindingFlags.NonPublic | BindingFlags.Static));
            patchedAny = true;
            cursor.Index++;
        }

        if (!patchedAny) {
            Logger.Warn(nameof(MenuTweaksModule), "Failed to patch MountainModel.BeforeRender fade rect constants.");
        }
    }

    private static int GetMountainWidthCap() {
        return ShouldSupersampleMountain(Engine.Scene) ? int.MaxValue : 1920;
    }

    private static int GetMountainHeightCap() {
        return ShouldSupersampleMountain(Engine.Scene) ? int.MaxValue : 1080;
    }

    private static float GetMountainFadeRectWidth() {
        GraphicsDevice graphics = Engine.Graphics?.GraphicsDevice;
        int width = graphics?.Viewport.Width > 0 ? graphics.Viewport.Width : Engine.ViewWidth;
        return Math.Max(width, 1920) + 20f;
    }

    private static float GetMountainFadeRectHeight() {
        GraphicsDevice graphics = Engine.Graphics?.GraphicsDevice;
        int height = graphics?.Viewport.Height > 0 ? graphics.Viewport.Height : Engine.ViewHeight;
        return Math.Max(height, 1080) + 20f;
    }

    private static void OnMountainModelRender(On.Celeste.MountainModel.orig_Render orig, MountainModel self) {
        VirtualRenderTarget debugBuffer = BufferField?.GetValue(self) as VirtualRenderTarget;
        LogTransitionDebug("MountainModel.Render.begin", self, $"buffer={(debugBuffer == null ? "<null>" : $"{debugBuffer.Width}x{debugBuffer.Height}")}");
        if (!ShouldSupersampleMountain(Engine.Scene)) {
            orig(self);
            return;
        }

        if (BufferField?.GetValue(self) is not VirtualRenderTarget bufferVrt ||
            BlurAField?.GetValue(self) is not VirtualRenderTarget blurAVrt ||
            BlurBField?.GetValue(self) is not VirtualRenderTarget blurBVrt) {
            orig(self);
            return;
        }

        RenderTarget2D buffer = bufferVrt;
        RenderTarget2D blurA = blurAVrt;
        RenderTarget2D blurB = blurBVrt;

        GraphicsDevice graphics = Engine.Graphics.GraphicsDevice;
        int outputWidth = graphics.Viewport.Width > 0 ? graphics.Viewport.Width : Engine.ViewWidth;
        int outputHeight = graphics.Viewport.Height > 0 ? graphics.Viewport.Height : Engine.ViewHeight;

        Texture2D currentTexture = buffer;
        int currentWidth = buffer.Width;
        int currentHeight = buffer.Height;
        bool renderToBlurA = true;

        RenderTargetBinding[] previousTargets = graphics.GetRenderTargets();
        Viewport previousViewport = graphics.Viewport;

        try {
            while (currentWidth > outputWidth * 2 || currentHeight > outputHeight * 2) {
                int nextWidth = Math.Max(outputWidth, currentWidth / 2);
                int nextHeight = Math.Max(outputHeight, currentHeight / 2);

                RenderTarget2D target = renderToBlurA ? blurA : buffer;
                if (target.Width < nextWidth || target.Height < nextHeight) {
                    break;
                }

                graphics.SetRenderTarget(target);
                graphics.Viewport = new Viewport(0, 0, nextWidth, nextHeight);
                graphics.Clear(Color.Transparent);

                Draw.SpriteBatch.Begin(
                    SpriteSortMode.Deferred,
                    BlendState.Opaque,
                    SamplerState.LinearClamp,
                    DepthStencilState.None,
                    RasterizerState.CullNone
                );
                Draw.SpriteBatch.Draw(
                    currentTexture,
                    new Rectangle(0, 0, nextWidth, nextHeight),
                    new Rectangle(0, 0, currentWidth, currentHeight),
                    Color.White
                );
                Draw.SpriteBatch.End();

                currentTexture = target;
                currentWidth = nextWidth;
                currentHeight = nextHeight;
                renderToBlurA = !renderToBlurA;
            }
        } finally {
            if (previousTargets.Length == 0) {
                graphics.SetRenderTarget(null);
            } else {
                graphics.SetRenderTargets(previousTargets);
            }

            graphics.Viewport = previousViewport;
        }

        float finalScale = (float) outputWidth / currentWidth;
        float blurScale = (float) outputWidth / blurB.Width;

        Draw.SpriteBatch.Begin(
            SpriteSortMode.Deferred,
            BlendState.AlphaBlend,
            GetMountainSamplerState(),
            DepthStencilState.None,
            RasterizerState.CullNone
        );
        Draw.SpriteBatch.Draw(
            currentTexture,
            Vector2.Zero,
            new Rectangle(0, 0, currentWidth, currentHeight),
            Color.White,
            0f,
            Vector2.Zero,
            finalScale,
            SpriteEffects.None,
            0f
        );
        Draw.SpriteBatch.Draw(
            blurB,
            Vector2.Zero,
            blurB.Bounds,
            Color.White,
            0f,
            Vector2.Zero,
            blurScale,
            SpriteEffects.None,
            0f
        );
        Draw.SpriteBatch.End();
    }

    private static SamplerState GetMountainSamplerState() {
        if (!ShouldSupersampleMountain(Engine.Scene)) {
            return SamplerState.LinearClamp;
        }

        return Settings.FilterMode switch {
            MenuTweaksFilterMode.Anisotropic => GetAnisotropicSampler(),
            _ => SamplerState.LinearClamp
        };
    }

    private static SamplerState GetAnisotropicSampler() {
        return AnisotropicSamplers[ClampAnisotropicIndex(Settings.AnisotropicLevelIndex)];
    }

    private static void OnMountainModelUpdate(On.Celeste.MountainModel.orig_Update orig, MountainModel self) {
        if (!ShouldFreezeCamera(Engine.Scene)) {
            ClearFrozenCameraState();
            orig(self);
            return;
        }

        if (!hasFrozenCameraState || frozenCameraModel != self) {
            frozenCameraModel = self;
            frozenCameraPosition = self.Camera.Position;
            frozenCameraTarget = self.Camera.Target;
            frozenCameraRotation = self.Camera.Rotation;
            hasFrozenCameraState = true;
        }

        orig(self);

        self.Camera.Position = frozenCameraPosition;
        self.Camera.Target = frozenCameraTarget;
        self.Camera.Rotation = frozenCameraRotation;
        LastCameraRotationField?.SetValue(self, frozenCameraRotation);
    }

    private static void OnMountainModelBeforeRender(On.Celeste.MountainModel.orig_BeforeRender orig, MountainModel self, Scene scene) {
        LogTransitionDebug("MountainModel.BeforeRender.begin", self);
        if (!ShouldSupersampleMountain(scene)) {
            orig(self, scene);
            return;
        }

        int previousViewWidth = Engine.ViewWidth;
        int previousViewHeight = Engine.ViewHeight;
        Viewport previousViewport = Engine.Viewport;
        Matrix previousScreenMatrix = Engine.ScreenMatrix;
        int baseWidth = previousViewport.Width > 0 ? previousViewport.Width : previousViewWidth;
        int baseHeight = previousViewport.Height > 0 ? previousViewport.Height : previousViewHeight;

        float scale = GetSelectedScale();
        int targetWidth = Math.Max(baseWidth, (int) Math.Round(baseWidth * scale));
        int targetHeight = Math.Max(baseHeight, (int) Math.Round(baseHeight * scale));

        renderingSupersampledMountainPass = true;
        supersampledPassBaseWidth = baseWidth;
        supersampledPassBaseHeight = baseHeight;
        Engine.SetViewWidth(targetWidth);
        Engine.SetViewHeight(targetHeight);
        Engine.SetViewport(new Viewport(0, 0, targetWidth, targetHeight));
        Engine.ScreenMatrix = Matrix.CreateScale((float) targetWidth / baseWidth, (float) targetHeight / baseHeight, 1f);

        try {
            orig(self, scene);
        } finally {
            LogTransitionDebug("MountainModel.BeforeRender.end", self, $"restoringViewport={previousViewport.Width}x{previousViewport.Height}");
            ClearSupersampledMountainPassState();
            Engine.SetViewWidth(previousViewWidth);
            Engine.SetViewHeight(previousViewHeight);
            Engine.SetViewport(previousViewport);
            Engine.ScreenMatrix = previousScreenMatrix;
        }
    }

    private static void OnScreenWipeDrawPrimitives(On.Celeste.ScreenWipe.orig_DrawPrimitives orig, VertexPositionColor[] vertices) {
        LogTransitionDebug("ScreenWipe.DrawPrimitives", null, $"vertices={(vertices == null ? 0 : vertices.Length)}");
        if (!renderingSupersampledMountainPass ||
            vertices == null ||
            vertices.Length == 0 ||
            supersampledPassBaseWidth <= 0 ||
            supersampledPassBaseHeight <= 0) {
            orig(vertices);
            return;
        }

        float scaleX = (float) Engine.ViewWidth / supersampledPassBaseWidth;
        float scaleY = (float) Engine.ViewHeight / supersampledPassBaseHeight;

        if (Math.Abs(scaleX - 1f) < 0.0001f && Math.Abs(scaleY - 1f) < 0.0001f) {
            orig(vertices);
            return;
        }

        VertexPositionColor[] scaledVertices = new VertexPositionColor[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) {
            VertexPositionColor vertex = vertices[i];
            Vector3 position = vertex.Position;
            position.X *= scaleX;
            position.Y *= scaleY;
            scaledVertices[i] = new VertexPositionColor(position, vertex.Color);
        }

        orig(scaledVertices);
    }

    private static bool ShouldSupersampleMountain(Scene scene) {
        return Settings.EnableMainMenuSupersampling && scene is Overworld;
    }

    private static bool ShouldFreezeCamera(Scene scene) {
        return false;
    }

    private static float GetSelectedScale() {
        return SupersamplingScales[ClampScaleIndex(Settings.MainMenuSupersamplingScaleIndex)];
    }

    private static int ClampScaleIndex(int value) {
        return Math.Clamp(value, 0, SupersamplingScales.Length - 1);
    }

    private static int GetFilterSliderIndex(MenuTweaksFilterMode value) {
        return value == MenuTweaksFilterMode.Anisotropic ? 1 : 0;
    }

    private static MenuTweaksFilterMode GetFilterModeFromSliderIndex(int value) {
        return value == 1 ? MenuTweaksFilterMode.Anisotropic : MenuTweaksFilterMode.Linear;
    }

    private static int ClampAnisotropicIndex(int value) {
        return Math.Clamp(value, 0, AnisotropicLevels.Length - 1);
    }

    private static SamplerState CreateAnisotropicSampler(int maxAnisotropy) {
        return new SamplerState {
            Filter = TextureFilter.Anisotropic,
            AddressU = TextureAddressMode.Clamp,
            AddressV = TextureAddressMode.Clamp,
            AddressW = TextureAddressMode.Clamp,
            MaxAnisotropy = maxAnisotropy
        };
    }

    private static void ClearFrozenCameraState() {
        frozenCameraModel = null;
        hasFrozenCameraState = false;
    }

    private static void ClearSupersampledMountainPassState() {
        renderingSupersampledMountainPass = false;
        supersampledPassBaseWidth = 0;
        supersampledPassBaseHeight = 0;
    }

    private static string GetLanguageToken() {
        try {
            PropertyInfo property = typeof(Dialog).GetProperty("Language", BindingFlags.Public | BindingFlags.Static);
            object value = property?.GetValue(null);
            if (value != null) {
                return value.ToString();
            }
        } catch {
            // fallback below
        }

        try {
            Type settingsType = typeof(Celeste).Assembly.GetType("Celeste.Settings");
            object settings = settingsType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            object lang = settings?.GetType().GetProperty("Language", BindingFlags.Public | BindingFlags.Instance)?.GetValue(settings);
            return lang?.ToString() ?? string.Empty;
        } catch {
            return string.Empty;
        }
    }

}

internal class EaseInSubMenu : TextMenuExt.SubMenu {
    public bool FadeVisible { get; set; }
    private float alpha;
    private float unEasedAlpha;
    private readonly MTexture icon;

    public EaseInSubMenu(string label, bool enterOnSelect) : base(label, enterOnSelect) {
        alpha = unEasedAlpha = MenuTweaksModule.Settings.Enabled ? 1f : 0f;
        FadeVisible = Visible = MenuTweaksModule.Settings.Enabled;
        icon = GFX.Gui["downarrow"];
    }

    public override float Height() => MathHelper.Lerp(-Container.ItemSpacing, base.Height(), alpha);

    public override void Update() {
        base.Update();

        float targetAlpha = FadeVisible ? 1f : 0f;
        if (Math.Abs(unEasedAlpha - targetAlpha) > 0.001f) {
            unEasedAlpha = Calc.Approach(unEasedAlpha, targetAlpha, Engine.RawDeltaTime * 3f);
            alpha = FadeVisible ? Ease.SineOut(unEasedAlpha) : Ease.SineIn(unEasedAlpha);
        }

        Visible = alpha != 0f;
    }

    public override void Render(Vector2 position, bool highlighted) {
        Vector2 top = new(position.X, position.Y - (Height() / 2f));

        float currentAlpha = Container.Alpha * alpha;
        Color color = Disabled ? Color.DarkSlateGray : ((highlighted ? Container.HighlightColor : Color.White) * currentAlpha);
        Color strokeColor = Color.Black * (currentAlpha * currentAlpha * currentAlpha);

        bool unCentered = Container.InnerContent == TextMenu.InnerContentMode.TwoColumn && !AlwaysCenter;

        Vector2 titlePosition = top + (Vector2.UnitY * TitleHeight / 2f) + (unCentered ? Vector2.Zero : new Vector2(Container.Width * 0.5f, 0f));
        Vector2 justify = unCentered ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0.5f);
        Vector2 iconJustify = unCentered
            ? new Vector2(ActiveFont.Measure(Label).X + icon.Width, 5f)
            : new Vector2(ActiveFont.Measure(Label).X / 2f + icon.Width, 5f);
        DrawIcon(titlePosition, iconJustify, true, Items.Count < 1 ? Color.DarkSlateGray : color, alpha);
        ActiveFont.DrawOutline(Label, titlePosition, justify, Vector2.One, color, 2f, strokeColor);

        if (Focused) {
            Vector2 menuPosition = new(top.X + ItemIndent, top.Y + TitleHeight + ItemSpacing);
            RecalculateSize();
            foreach (TextMenu.Item item in Items) {
                if (item.Visible) {
                    float height = item.Height();
                    Vector2 itemPosition = menuPosition + new Vector2(0f, height * 0.5f + item.SelectWiggler.Value * 8f);
                    if (itemPosition.Y + height * 0.5f > 0f && itemPosition.Y - height * 0.5f < Engine.Height) {
                        item.Render(itemPosition, Focused && Current == item);
                    }

                    menuPosition.Y += height + ItemSpacing;
                }
            }
        }
    }

    private void DrawIcon(Vector2 position, Vector2 justify, bool outline, Color color, float scale) {
        if (outline) {
            icon.DrawOutlineCentered(position + justify, color, scale);
        } else {
            icon.DrawCentered(position + justify, color, scale);
        }
    }
}

