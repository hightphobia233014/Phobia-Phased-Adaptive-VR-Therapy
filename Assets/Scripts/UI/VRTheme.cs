using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FearExposure.UI
{
    public enum ButtonKind { Primary, Secondary, Quiet, Danger, Warning, Success }
    public enum TextRole { Display, Title, Heading, Body, Label, Caption }

    /// <summary>
    /// One design system for every panel in the game (start menu, Level 1, Skyline Part 2, Level 2).
    ///
    /// Principles: a calm, dark, opaque card; one accent colour (teal) used only for the primary action and
    /// progress; semantic colours (success / warning / danger) used only for meaning, never decoration;
    /// one typeface (Inter) in two weights; a fixed type scale sized for 1.5–2 m reading distance on Quest
    /// (1 canvas unit = 1 mm at scale 0.001); one corner radius family; no glows, gradients or neon trims.
    /// </summary>
    public static class VRTheme
    {
        // ---------------------------------------------------------------- palette
        public static readonly Color Backdrop = Hex(0x11151B, 0.97f);    // panel / card
        public static readonly Color Surface = Hex(0x232A33);            // rows, secondary buttons, tracks
        public static readonly Color SurfaceRaised = Hex(0x2C3540);      // selected options, dropdown fields
        public static readonly Color Border = Hex(0x2F3843);             // dividers, outlines
        public static readonly Color TextHigh = Hex(0xECEFF2);
        public static readonly Color TextMid = Hex(0xB3BCC6);
        public static readonly Color TextLow = Hex(0x808B97);
        public static readonly Color Accent = Hex(0x4FC3B4);             // teal: primary action, progress, focus
        public static readonly Color OnAccent = Hex(0x0B1E1C);
        public static readonly Color Success = Hex(0x74C98E);
        public static readonly Color Warning = Hex(0xE6B45E);
        public static readonly Color Danger = Hex(0xE0796E);

        // ---------------------------------------------------------------- type scale (pt at 0.001 canvas scale)
        public static float Size(TextRole r)
        {
            switch (r)
            {
                case TextRole.Display: return 72f;
                case TextRole.Title: return 56f;
                case TextRole.Heading: return 44f;
                case TextRole.Body: return 38f;
                case TextRole.Label: return 34f;
                default: return 30f;
            }
        }
        public const float MinReadableSize = 28f;

        // ---------------------------------------------------------------- radii (mm)
        public const float RadiusPanel = 28f;
        public const float RadiusControl = 16f;
        public const float RadiusPill = 999f;
        private const float SpriteCornerPx = 48f;

        // ---------------------------------------------------------------- assets
        private static VRThemeAssets _assets;
        public static VRThemeAssets Assets
        {
            get
            {
                if (_assets == null) _assets = Resources.Load<VRThemeAssets>("VRThemeAssets");
                return _assets;
            }
        }
        public static TMP_FontAsset FontRegular => Assets != null ? Assets.regular : null;
        public static TMP_FontAsset FontStrong => Assets != null ? Assets.strong : null;
        public static Sprite RoundedSprite => Assets != null ? Assets.rounded : null;

        // ---------------------------------------------------------------- primitives

        /// <summary>Rounded, opaque surface. Keeps the image's material (some panels render on top of the world).</summary>
        public static void Fill(Image img, Color color, float radiusMm = RadiusControl)
        {
            if (img == null) return;
            Sprite s = RoundedSprite;
            if (s != null)
            {
                img.sprite = s;
                img.type = Image.Type.Sliced;
                img.fillCenter = true;
                float refPpu = img.canvas != null ? img.canvas.referencePixelsPerUnit : 100f;
                float r = Mathf.Max(2f, radiusMm);
                // sliced corner size in canvas units = cornerPx * refPpu / (spritePpu * multiplier)
                img.pixelsPerUnitMultiplier = Mathf.Max(0.05f, SpriteCornerPx * refPpu / (s.pixelsPerUnit * r));
            }
            img.color = color;
        }

        public static void Panel(Image img) { Fill(img, Backdrop, RadiusPanel); if (img != null) img.raycastTarget = false; }

        public static void StyleText(TMP_Text t, TextRole role, Color? color = null)
        {
            if (t == null) return;
            bool strong = role == TextRole.Display || role == TextRole.Title || role == TextRole.Heading;
            SetFont(t, strong);
            t.enableAutoSizing = false;
            t.fontSize = Size(role);
            t.color = color ?? (role == TextRole.Caption ? TextLow : role == TextRole.Body || role == TextRole.Label ? TextMid : TextHigh);
            t.raycastTarget = false;
            if (role == TextRole.Display || role == TextRole.Title) t.lineSpacing = -4f;
        }

        /// <summary>Swaps to the theme font, keeping size. Bold becomes the SemiBold face instead of a fake bold.</summary>
        public static void SetFont(TMP_Text t, bool strong)
        {
            TMP_FontAsset f = strong ? FontStrong : FontRegular;
            if (t == null || f == null) return;
            bool customMaterial = t.fontSharedMaterial != null && t.font != null && t.fontSharedMaterial != t.font.material;
            if (customMaterial) return; // e.g. "draw on top" materials: keep them working
            t.font = f;
            t.fontStyle &= ~FontStyles.Bold;
        }

        public static Color ButtonFill(ButtonKind k)
        {
            switch (k)
            {
                case ButtonKind.Primary: return Accent;
                case ButtonKind.Danger: return Hex(0x3A2224);
                case ButtonKind.Warning: return Warning;
                case ButtonKind.Success: return Success;
                case ButtonKind.Quiet: return Hex(0x161B21);
                default: return Surface;
            }
        }

        public static Color ButtonText(ButtonKind k)
        {
            switch (k)
            {
                case ButtonKind.Primary: return OnAccent;
                case ButtonKind.Warning: return Hex(0x2A1E08);
                case ButtonKind.Success: return Hex(0x0E2416);
                case ButtonKind.Danger: return Danger;
                case ButtonKind.Quiet: return TextMid;
                default: return TextHigh;
            }
        }

        /// <summary>
        /// Fill colour lives on the Image (scripts that recolour buttons keep working); the ColorBlock only
        /// brightens on hover and darkens on press, via the multiplier, so every button reacts the same way.
        /// </summary>
        public static void StyleButton(Selectable b, ButtonKind kind, bool styleLabel = true)
        {
            if (b == null) return;
            Image img = b.targetGraphic as Image;
            if (img == null) img = b.GetComponent<Image>();
            if (img != null) { Fill(img, ButtonFill(kind), RadiusControl); img.raycastTarget = true; }
            ColorBlock cb = b.colors;
            cb.colorMultiplier = 1.2f;
            cb.normalColor = new Color(0.834f, 0.834f, 0.834f, 1f);      // x1.2 = 1.0: the fill as designed
            cb.highlightedColor = Color.white;                           // x1.2: 20 % brighter on hover
            cb.pressedColor = new Color(0.62f, 0.62f, 0.62f, 1f);
            cb.selectedColor = cb.normalColor;
            cb.disabledColor = new Color(0.834f, 0.834f, 0.834f, 0.35f);
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            b.transition = Selectable.Transition.ColorTint;
            Navigation nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav; // no sticky "selected" tint
            Outline o = b.GetComponent<Outline>();
            if (o != null) o.enabled = false; // disabled, not removed: removing parts of prefab instances is not allowed
            if (!styleLabel) return;
            foreach (TMP_Text t in b.GetComponentsInChildren<TMP_Text>(true))
            {
                SetFont(t, true);
                t.color = ButtonText(kind);
                t.raycastTarget = false;
                t.enableAutoSizing = false;
                if (t.fontSize < 32f) t.fontSize = 32f;
            }
        }

        /// <summary>Guess what a button is for from the colour it had before theming.</summary>
        public static ButtonKind GuessKind(Color c, string label = null)
        {
            string l = label != null ? label.ToLowerInvariant() : "";
            if (l.Contains("quit") || l.Contains("exit game")) return ButtonKind.Danger;
            Color.RGBToHSV(c, out float h, out float s, out float v);
            h *= 360f;
            if (s < 0.3f || v < 0.25f) return ButtonKind.Secondary;
            if (h < 18f || h > 335f) return ButtonKind.Danger;
            if (h < 65f) return ButtonKind.Warning;
            return ButtonKind.Primary; // greens, teals, cyans, blues: the forward action
        }

        /// <summary>Map any text colour onto the palette, keeping its meaning (neutral / positive / caution / negative / accent).</summary>
        public static Color MapTextColor(Color c)
        {
            if (IsPalette(c)) return c; // already a theme colour (TextLow, OnAccent...): keep it
            Color.RGBToHSV(c, out float h, out float s, out float v);
            h *= 360f;
            Color r;
            if (s < 0.22f) r = v > 0.78f ? TextHigh : v > 0.5f ? TextMid : TextMid; // dark text is unreadable on dark cards
            else if (h < 18f || h > 335f) r = Danger;
            else if (h < 65f) r = Warning;
            else if (h < 160f) r = Success;
            else r = Accent;
            r.a = c.a;
            return r;
        }

        // ---------------------------------------------------------------- whole-canvas pass

        /// <summary>
        /// Restyles everything under a world-space canvas in place: layout, objects and listeners stay;
        /// surfaces, buttons, controls and text take the theme. Safe to run again.
        /// </summary>
        public static void ApplyToCanvas(Canvas canvas)
        {
            if (canvas == null) return;
            RectTransform root = (RectTransform)canvas.transform;
            float canvasArea = Mathf.Max(1f, root.rect.width * root.rect.height);
            bool readable = canvas.transform.lossyScale.x >= 0.0008f; // wrist HUDs etc. are deliberately small
            HashSet<Graphic> done = new HashSet<Graphic>();

            foreach (Selectable sel in canvas.GetComponentsInChildren<Selectable>(true))
            {
                if (sel is TMP_Dropdown dd) { StyleDropdown(dd, done); continue; }
                if (sel is Scrollbar sb) { StyleScrollbar(sb, done); continue; }
                if (sel is Slider sl) { StyleSlider(sl, done); continue; }
                if (sel is Toggle tg) { StyleToggle(tg, done); continue; }
                Image img = sel.targetGraphic as Image;
                TMP_Text lbl = sel.GetComponentInChildren<TMP_Text>(true);
                Color before = img != null ? img.color * sel.colors.normalColor : Color.gray;
                if (img != null && img.sprite == RoundedSprite && RoundedSprite != null) before = img.color; // already themed
                StyleButton(sel, GuessKind(before, lbl != null ? lbl.text : null));
                if (img != null) done.Add(img);
                foreach (TMP_Text t in sel.GetComponentsInChildren<TMP_Text>(true)) done.Add(t);
            }

            foreach (Image img in canvas.GetComponentsInChildren<Image>(true))
            {
                if (done.Contains(img) || !Themeable(img)) continue;
                RectTransform rt = img.rectTransform;
                float w = Mathf.Abs(rt.rect.width), h = Mathf.Abs(rt.rect.height);
                bool isRootBg = img.transform == canvas.transform || w * h >= canvasArea * 0.45f;
                if (img.type == Image.Type.Filled)
                {
                    Color.RGBToHSV(img.color, out _, out float s, out _);
                    // progress fills: the accent; a big fill sits behind text, so it is tinted rather than solid
                    if (s > 0.25f) img.color = new Color(Accent.r, Accent.g, Accent.b, w * h > 140f * 140f ? 0.4f : img.color.a);
                    continue;
                }
                if (isRootBg) { Panel(img); continue; }
                if (Mathf.Min(w, h) <= 16f && (w > h ? w >= 0.9f * root.rect.width : h >= 0.9f * root.rect.height))
                {
                    // edge-to-edge trims along the card: the rounded card needs no frame
                    img.enabled = false;
                    continue;
                }
                if (Mathf.Min(w, h) <= 16f)
                {
                    // dividers and trims: quiet lines, not neon bars
                    img.sprite = null; img.type = Image.Type.Simple;
                    img.color = new Color(Border.r, Border.g, Border.b, Mathf.Max(0.6f, img.color.a));
                    img.raycastTarget = false;
                    continue;
                }
                float a = img.color.a;
                Color.RGBToHSV(img.color, out float hh, out float ss, out float vv);
                // Colour is for small signals (dots, icons, chips). Big coloured blocks become neutral surfaces,
                // so the one accent stays meaningful.
                bool smallMark = w * h <= 140f * 140f;
                Color target = ss > 0.35f && vv > 0.35f && smallMark ? MapTextColor(img.color) : (vv > 0.6f ? SurfaceRaised : Surface);
                target.a = a < 0.35f ? a : Mathf.Max(a, 0.92f);
                Fill(img, target, RadiusControl);
                img.raycastTarget = false;
            }

            foreach (TMP_Text t in canvas.GetComponentsInChildren<TMP_Text>(true))
            {
                if (done.Contains(t)) continue;
                bool strong = (t.fontStyle & FontStyles.Bold) != 0 || t.fontSize >= 44f;
                SetFont(t, strong);
                Color mapped = MapTextColor(t.color);
                // Titles stay neutral (colour carries meaning, not decoration); only a warning/danger title keeps its colour.
                if (t.fontSize >= 48f && mapped != Danger && !IsPalette(t.color)) mapped = new Color(TextHigh.r, TextHigh.g, TextHigh.b, t.color.a);
                t.color = mapped;
                t.raycastTarget = false;
                if (readable)
                {
                    if (t.enableAutoSizing) t.fontSizeMin = Mathf.Max(t.fontSizeMin, MinReadableSize);
                    else if (t.fontSize < MinReadableSize) t.fontSize = MinReadableSize;
                }
                FitHeight(t);
            }
        }

        /// <summary>
        /// The theme face is a little wider than the old one: if fixed-size text no longer fits its box, step it down
        /// (never below the readable minimum) instead of letting it spill out of the card.
        /// </summary>
        public static void FitHeight(TMP_Text t)
        {
            if (t == null || t.enableAutoSizing || string.IsNullOrEmpty(t.text) || t.textWrappingMode == TextWrappingModes.NoWrap) return;
            Rect r = t.rectTransform.rect;
            if (r.width < 1f || r.height < 1f) return;
            float floor = Mathf.Min(t.fontSize, MinReadableSize);
            for (int i = 0; i < 12 && t.fontSize > floor; i++)
            {
                Vector2 need = t.GetPreferredValues(t.text, r.width - t.margin.x - t.margin.z, 0f);
                if (need.y <= r.height - t.margin.y - t.margin.w + 1f) break;
                t.fontSize = Mathf.Max(floor, t.fontSize - 2f);
            }
        }

        private static bool IsPalette(Color c)
        {
            Color[] p = { TextHigh, TextMid, TextLow, Accent, OnAccent, Success, Warning, Danger };
            foreach (Color q in p)
                if (Mathf.Abs(q.r - c.r) < 0.004f && Mathf.Abs(q.g - c.g) < 0.004f && Mathf.Abs(q.b - c.b) < 0.004f) return true;
            return false;
        }

        private static bool Themeable(Image img)
        {
            if (img.sprite == null) return true;
            if (img.sprite == RoundedSprite) return true;
            string n = img.sprite.name;
            return n == "UISprite" || n == "Background" || n == "InputFieldBackground" || n == "Knob";
        }

        private static void StyleDropdown(TMP_Dropdown dd, HashSet<Graphic> done)
        {
            Image img = dd.targetGraphic as Image;
            if (img != null) { Fill(img, SurfaceRaised, RadiusControl); done.Add(img); }
            StyleButton(dd, ButtonKind.Secondary, false);
            if (img != null) img.color = SurfaceRaised;
            if (dd.captionText != null) { SetFont(dd.captionText, true); dd.captionText.color = TextHigh; done.Add(dd.captionText); }
            if (dd.template != null)
            {
                Image tpl = dd.template.GetComponent<Image>();
                if (tpl != null) { Fill(tpl, Backdrop, RadiusControl); done.Add(tpl); }
                foreach (Image i in dd.template.GetComponentsInChildren<Image>(true)) done.Add(i);
                foreach (Toggle item in dd.template.GetComponentsInChildren<Toggle>(true))
                {
                    if (item.graphic != null) item.graphic.color = Accent;
                    Image ib = item.targetGraphic as Image;
                    if (ib != null) { ib.sprite = null; ib.color = Backdrop; }
                }
            }
            if (dd.itemText != null) { SetFont(dd.itemText, false); dd.itemText.color = TextHigh; done.Add(dd.itemText); }
            foreach (TMP_Text t in dd.GetComponentsInChildren<TMP_Text>(true)) done.Add(t);
        }

        private static void StyleScrollbar(Scrollbar sb, HashSet<Graphic> done)
        {
            Image track = sb.GetComponent<Image>();
            if (track != null) { Fill(track, Surface, RadiusPill); track.raycastTarget = true; done.Add(track); }
            Image handle = sb.handleRect != null ? sb.handleRect.GetComponent<Image>() : null;
            if (handle != null) { Fill(handle, Accent, RadiusPill); done.Add(handle); }
            StyleButton(sb, ButtonKind.Secondary, false);
            if (handle != null) handle.color = Accent;
            if (track != null) track.color = Surface;
        }

        private static void StyleSlider(Slider sl, HashSet<Graphic> done)
        {
            foreach (Image i in sl.GetComponentsInChildren<Image>(true))
            {
                done.Add(i);
                if (sl.fillRect != null && i.transform == sl.fillRect) Fill(i, Accent, RadiusPill);
                else if (sl.handleRect != null && i.transform == sl.handleRect) Fill(i, TextHigh, RadiusPill);
                else Fill(i, Surface, RadiusPill);
            }
        }

        private static void StyleToggle(Toggle tg, HashSet<Graphic> done)
        {
            Image bg = tg.targetGraphic as Image;
            if (bg != null) { Fill(bg, SurfaceRaised, 10f); done.Add(bg); }
            if (tg.graphic != null) { tg.graphic.color = Accent; done.Add(tg.graphic); }
        }

        private static Color Hex(int rgb, float a = 1f)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, a);
        }
    }

}
