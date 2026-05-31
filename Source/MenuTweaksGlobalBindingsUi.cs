using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.MenuTweaks;

[Tracked]
public class MenuTweaksGlobalBindingsUi : TextMenu {
    private const float RowLabelWidth = 600f;
    private const float RowValueWidth = 780f;
    private const float RowLabelScale = 0.72f;
    private const float RowValueScale = 0.62f;
    private const float BindingTextureScale = 0.58f;
    private const float MinTextScale = 0.42f;
    private const float ValueSpacing = 10f;

    private bool closing;

    public MenuTweaksGlobalBindingsUi() {
        MinWidth = RowLabelWidth + RowValueWidth;
        ReloadBindings();
        Position.Y = ScrollTargetY;
        Alpha = 0f;
    }

    private void ReloadBindings() {
        Clear();
        InnerContent = InnerContentMode.OneColumn;

        List<MenuTweaksGlobalBindingEntry> entries = MenuTweaksBindingIndex.Collect();
        Add(new Header(Dialog.Clean("MenuTweaks_GlobalBindings_Title")));
        Add(new SubHeader(
            Dialog.Clean("MenuTweaks_GlobalBindings_Count")
                .Replace("((count))", entries.Count.ToString()),
            topPadding: false
        ));

        if (entries.Count == 0) {
            Add(new SubHeader(Dialog.Clean("MenuTweaks_GlobalBindings_Empty")));
            OnESC = OnCancel = CloseMenu;
            RecalculateSize();
            return;
        }

        foreach (IGrouping<string, MenuTweaksGlobalBindingEntry> group in entries.GroupBy(entry => entry.ModuleName)) {
            Add(new SubHeader(FormatModuleHeader(group.Key, group.First().ModuleVersion), topPadding: true));
            foreach (MenuTweaksGlobalBindingEntry entry in group) {
                Add(new BindingRow(entry));
            }
        }

        OnESC = OnCancel = CloseMenu;
        FirstSelection();
        RecalculateSize();
    }

    private static string FormatModuleHeader(string moduleName, string version) {
        return string.IsNullOrWhiteSpace(version)
            ? moduleName
            : $"{moduleName} | v.{version}";
    }

    public override void Update() {
        base.Update();

        Alpha = Calc.Approach(Alpha, closing ? 0f : 1f, Engine.DeltaTime * 8f);
        if (closing && Alpha <= 0f) {
            RemoveSelf();
            OnClose?.Invoke();
        }
    }

    public override void Render() {
        Draw.Rect(-10f, -10f, 1940f, 1100f, Color.Black * Ease.CubeOut(Alpha));
        base.Render();
    }

    private void CloseMenu() {
        Focused = false;
        closing = true;
    }

    private class BindingRow : Item {
        private readonly string label;
        private readonly List<object> values;

        public BindingRow(MenuTweaksGlobalBindingEntry entry) {
            label = entry.DisplayName;
            values = BuildValues(entry);
            Selectable = true;
        }

        public override void Added() {
            Container.InnerContent = InnerContentMode.TwoColumn;
        }

        public override float LeftWidth() => RowLabelWidth;

        public override float RightWidth() => RowValueWidth;

        public override float Height() => ActiveFont.LineHeight * 0.72f;

        public override void Render(Vector2 position, bool highlighted) {
            float alpha = Container.Alpha;
            Color strokeColor = Color.Black * (alpha * alpha * alpha);
            Color labelColor = Disabled ? Color.DarkSlateGray : ((highlighted ? Container.HighlightColor : Color.White) * alpha);
            Color valueColor = Disabled ? Color.DarkSlateGray : (Color.LightGray * alpha);

            DrawFittedText(label, position, RowLabelWidth - 24f, RowLabelScale, labelColor, strokeColor);
            DrawValues(position + new Vector2(Container.Width - RowValueWidth, 0f), valueColor, strokeColor, alpha);
        }

        public override string SearchLabel() => label;

        private void DrawValues(Vector2 position, Color color, Color strokeColor, float alpha) {
            float offset = 0f;
            foreach (object value in values) {
                if (value is MTexture texture) {
                    texture.DrawJustified(position + new Vector2(offset, 0f), new Vector2(0f, 0.5f), Color.White * alpha, BindingTextureScale);
                    offset += texture.Width * BindingTextureScale + ValueSpacing;
                } else if (value is string text) {
                    float width = ActiveFont.Measure(text).X * RowValueScale + 16f;
                    DrawFittedText(text, position + new Vector2(offset, 0f), RowValueWidth - offset, RowValueScale, color, strokeColor);
                    offset += width + ValueSpacing;
                }
            }
        }

        private static List<object> BuildValues(MenuTweaksGlobalBindingEntry entry) {
            List<object> values = new();

            AddKeys(values, entry.Keys);
            AddMouseButtons(values, entry.MouseButtons);

            return values;
        }

        private static void AddKeys(List<object> values, List<Keys> keys) {
            foreach (Keys key in keys) {
                MTexture texture = Input.GuiKey(key, null);
                if (texture != null) {
                    values.Add(texture);
                } else {
                    values.Add(FormatInputName(key));
                }
            }
        }

        private static void AddMouseButtons(List<object> values, List<MInput.MouseData.MouseButtons> buttons) {
            foreach (MInput.MouseData.MouseButtons button in buttons) {
                MTexture texture = Input.GuiMouseButton(button, Input.PrefixMode.Latest, null);
                if (texture != null) {
                    values.Add(texture);
                } else {
                    values.Add(FormatInputName(button));
                }
            }
        }

        private static string FormatInputName<T>(T input) {
            return input?.ToString().SpacedPascalCase() ?? string.Empty;
        }

        private static void DrawFittedText(string text, Vector2 position, float maxWidth, float preferredScale, Color color, Color strokeColor) {
            if (maxWidth <= 0f) {
                return;
            }

            float scale = GetFittedScale(text, maxWidth, preferredScale);
            string fitted = TrimToFit(text, maxWidth, scale);
            ActiveFont.DrawOutline(fitted, position, new Vector2(0f, 0.5f), Vector2.One * scale, color, 2f, strokeColor);
        }

        private static float GetFittedScale(string text, float maxWidth, float preferredScale) {
            float width = ActiveFont.Measure(text).X;
            if (width <= 0f || width * preferredScale <= maxWidth) {
                return preferredScale;
            }

            return Math.Max(MinTextScale, maxWidth / width);
        }

        private static string TrimToFit(string text, float maxWidth, float scale) {
            if (ActiveFont.Measure(text).X * scale <= maxWidth) {
                return text;
            }

            const string suffix = "...";
            string trimmed = text;
            while (trimmed.Length > suffix.Length && ActiveFont.Measure(trimmed + suffix).X * scale > maxWidth) {
                trimmed = trimmed[..^1];
            }

            return trimmed.Length > suffix.Length ? trimmed + suffix : suffix;
        }
    }
}
