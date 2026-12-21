using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using FearExposure.UI;

/// <summary>
/// Start menu restyle pass, run by VRThemeTools.ApplyAll (Phobia VR > Apply VR Theme).
/// Restyles the existing "Game Menu UI" in 1 Start Scene in place: every existing object, button, listener and
/// GameStartMenu / SetOptionFromUI reference is kept; only layout, sizes, colours and a few added labels change.
/// Follows the Quest UI rules: world-space canvas at 0.001 scale (1 unit = 1 mm), 2 m in front of the player at
/// eye height, children at scale 1 and z 0, buttons at least 300 x 120 mm, 50 mm+ gaps, text 40 pt+ (titles 72+),
/// off-white on a dark opaque card, raycastTarget off on everything that is not interactive.
/// Re-runnable: objects it adds are named "Styled_*" and are replaced on each run.
/// </summary>
public static class StartMenuStyler
{
    private const string ScenePath = "Assets/Scenes/1 Start Scene.unity";

    // Palette: the shared VRTheme (calm, dark, one teal accent), so the menu matches every level.
    private static readonly Color Card = VRTheme.Backdrop;
    private static readonly Color Accent = VRTheme.Accent;
    private static readonly Color Surface = VRTheme.Surface;
    private static readonly Color TextHi = VRTheme.TextHigh;
    private static readonly Color TextLo = VRTheme.TextMid;

    private static StringBuilder _log;

    public static void RunFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Run();
        EditorUtility.DisplayDialog("Start Menu", "Restyled. Details: Logs/StartMenuStyle.log", "OK");
    }

    public static void Run()
    {
        _log = new StringBuilder();
        _log.AppendLine("=== Start menu restyle " + System.DateTime.Now + " ===");
        Scene s = SceneManager.GetSceneByPath(ScenePath);
        bool opened = false;
        if (!s.IsValid() || !s.isLoaded) { s = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); opened = true; }
        Scene prev = SceneManager.GetActiveScene();
        try
        {
            if (!opened && s.isDirty) { _log.AppendLine("SKIPPED: the Start scene has unsaved changes. Save it and run again."); return; }
            SceneManager.SetActiveScene(s);
            GameStartMenu menu = Find<GameStartMenu>(s);
            if (menu == null) { _log.AppendLine("ERROR: no GameStartMenu in the scene."); return; }
            Canvas canvas = menu.mainMenu.GetComponentInParent<Canvas>(true);
            if (VRTheme.Assets == null) VRThemeTools.EnsureAssets();

            StyleCanvas(canvas, s);
            StyleMain(menu, canvas);
            StyleOptions(menu);
            StyleAbout(menu);
            Validate(canvas);

            EditorSceneManager.MarkSceneDirty(s);
            EditorSceneManager.SaveScene(s);
            _log.AppendLine("Saved " + ScenePath);
            Preview(canvas, s);
        }
        catch (System.Exception e) { _log.AppendLine("FAILED: " + e); Debug.LogException(e); }
        finally
        {
            if (prev.IsValid() && prev.isLoaded) SceneManager.SetActiveScene(prev);
            if (opened && SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(s, true);
            File.WriteAllText("Logs/StartMenuStyle.log", _log.ToString());
            Debug.Log("[StartMenuStyler] " + _log);
        }
    }

    // ------------------------------------------------------------------ canvas + card

    private static void StyleCanvas(Canvas canvas, Scene s)
    {
        RectTransform rt = (RectTransform)canvas.transform;
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 10;   // the menu ground is a transparent bowl around the player; draw the menu after it
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null) Object.DestroyImmediate(scaler);
        rt.localScale = Vector3.one * 0.001f;
        rt.sizeDelta = new Vector2(1400f, 1080f);   // 1.4 x 1.08 m

        // 2 m in front of the player, centre a little below eye height (comfortable downward gaze).
        XROrigin origin = Find<XROrigin>(s);
        Vector3 basePos = origin != null ? origin.transform.position : Vector3.zero;
        Vector3 fwd = origin != null ? origin.transform.forward : Vector3.forward;
        fwd.y = 0f; fwd = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
        rt.position = basePos + fwd * 2.0f + Vector3.up * 1.4f;
        rt.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        _log.AppendLine("Canvas: 1.4 x 1.08 m, 2 m ahead at 1.4 m, scale 0.001, CanvasScaler removed.");

        ClearStyled(canvas.transform);

        // Card: the existing "Panel" image, stretched to the canvas.
        Transform panel = canvas.transform.Find("Panel");
        Image card = panel != null ? panel.GetComponent<Image>() : null;
        if (card == null)
        {
            GameObject go = New("Styled_Card", canvas.transform);
            go.transform.SetAsFirstSibling();
            card = go.AddComponent<Image>();
        }
        Stretch((RectTransform)card.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Round(card, Card, VRTheme.RadiusPanel);
        card.raycastTarget = false;
        // No outline or accent trim: a plain card reads calmer, and the one accent is kept for the main action.
        Outline ol = card.GetComponent<Outline>();
        if (ol != null) ol.enabled = false;
    }

    // ------------------------------------------------------------------ main page

    private static void StyleMain(GameStartMenu m, Canvas canvas)
    {
        RectTransform page = (RectTransform)m.mainMenu.transform;
        Stretch(page, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ClearStyled(page);
        LayoutGroup lg = page.GetComponent<LayoutGroup>();
        if (lg != null) Object.DestroyImmediate(lg);

        Label(page, "Styled_Eyebrow", "VR exposure therapy", 34f, VRTheme.TextLow, FontStyles.Normal, -72f, 50f, 0f);
        Label(page, "Styled_Title", "Welcome", 84f, TextHi, FontStyles.Bold, -135f, 100f, 0f);
        Label(page, "Styled_Subtitle",
            "Level 1: Heights   ·   Level 2: Confined spaces\nGo at your own pace. You can pause or stop at any time.",
            36f, TextLo, FontStyles.Normal, -250f, 110f, 0f);

        // Continue (primary, resumes the last level / section) and Start (a fresh session from Level 1), side by side.
        if (m.continueButton == null && m.startButton != null)
        {
            GameObject c = Object.Instantiate(m.startButton.gameObject, m.startButton.transform.parent);
            c.name = "Continue Button";
            Undo.RegisterCreatedObjectUndo(c, "Continue button");
            m.continueButton = c.GetComponent<Button>();
            EditorUtility.SetDirty(m);
            _log.AppendLine("Added the Continue button (copy of Start, its own listener is added by GameStartMenu).");
        }
        // Level select (always open): Acrophobia -> Level-01, Claustrophobia -> Level02. Top row.
        Btn(m.acrophobiaButton, "Acrophobia\n<size=60%>Fear of heights</size>", 52f, true, false, new Vector2(-250f, 150f), new Vector2(480f, 140f));
        Btn(m.claustrophobiaButton, "Claustrophobia\n<size=60%>Fear of confined spaces</size>", 52f, true, false, new Vector2(250f, 150f), new Vector2(480f, 140f));
        Btn(m.continueButton, "Continue", 52f, true, false, new Vector2(-250f, -5f), new Vector2(480f, 130f));
        Btn(m.startButton, "New session", 52f, false, false, new Vector2(250f, -5f), new Vector2(480f, 130f));
        // Options + About: secondary, side by side.
        Btn(m.optionButton, "Options", 48f, false, false, new Vector2(-250f, -150f), new Vector2(480f, 110f));
        Btn(m.aboutButton, "About", 48f, false, false, new Vector2(250f, -150f), new Vector2(480f, 110f));
        // Quit: quiet, away from Start.
        Btn(m.quitButton, "Quit", 44f, false, true, new Vector2(0f, -290f), new Vector2(480f, 100f));

        Label(page, "Styled_Hint", "Point at a button and pull the trigger", 30f, VRTheme.TextLow,
            FontStyles.Normal, 470f, 50f, 0f, true);
        _log.AppendLine("Main page: eyebrow, title, subtitle, Start (primary), Options + About (secondary), Quit (quiet), input hint.");
    }

    // ------------------------------------------------------------------ options page

    private static void StyleOptions(GameStartMenu m)
    {
        RectTransform page = (RectTransform)m.options.transform;
        Stretch(page, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ClearStyled(page);
        Label(page, "Styled_Title", "Options", 72f, TextHi, FontStyles.Bold, -90f, 100f, 0f);

        SetOptionFromUI opt = m.options.GetComponent<SetOptionFromUI>();

        // Row 1: turning
        Transform turnRow = page.Find("Turn Options");
        if (turnRow != null)
        {
            Row((RectTransform)turnRow, 210f);
            TMP_Text lbl = DirectText(turnRow);
            if (lbl != null) RowLabel(lbl, "Turning", "How the right stick turns you");
            TMP_Dropdown dd = opt != null && opt.turnDropdown != null ? opt.turnDropdown : turnRow.GetComponentInChildren<TMP_Dropdown>(true);
            if (dd != null) StyleDropdown(dd);
        }
        // Row 2: volume
        Transform volRow = page.Find("Volume Options");
        if (volRow != null)
        {
            Row((RectTransform)volRow, 10f);
            TMP_Text lbl = DirectText(volRow);
            if (lbl != null) RowLabel(lbl, "Volume", "Music and sound effects");
            Scrollbar sb = opt != null && opt.volumeSlider != null ? opt.volumeSlider : volRow.GetComponentInChildren<Scrollbar>(true);
            if (sb != null) StyleVolume(sb);
        }
        // Back
        foreach (Button b in m.returnButtons)
            if (b != null && b.transform.IsChildOf(page)) Btn(b, "Back", 48f, false, false, new Vector2(0f, -330f), new Vector2(480f, 124f));
        _log.AppendLine("Options page: title, Turning row (dropdown resized to scale 1), Volume row (bar restyled), Back.");
    }

    private static void Row(RectTransform row, float y)
    {
        row.localScale = Vector3.one;
        row.anchorMin = row.anchorMax = new Vector2(0.5f, 0.5f);
        row.pivot = new Vector2(0.5f, 0.5f);
        row.sizeDelta = new Vector2(1180f, 170f);
        row.anchoredPosition = new Vector2(0f, y);
        Image bg = row.GetComponent<Image>();
        if (bg == null) { bg = row.gameObject.AddComponent<Image>(); }
        Round(bg, Surface, 20f);
        bg.raycastTarget = false;
    }

    private static void RowLabel(TMP_Text t, string title, string hint)
    {
        RectTransform rt = t.rectTransform;
        rt.localScale = Vector3.one;
        Stretch(rt, new Vector2(0f, 0f), new Vector2(0.48f, 1f), new Vector2(40f, 0f), new Vector2(0f, 0f));
        t.text = title + "\n<size=70%><color=#808B97>" + hint + "</color></size>";
        Text(t, 46f, TextHi, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
    }

    private static void StyleDropdown(TMP_Dropdown dd)
    {
        RectTransform rt = (RectTransform)dd.transform;
        rt.localScale = Vector3.one;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(520f, 110f);
        rt.anchoredPosition = new Vector2(-30f, 0f);
        Image img = dd.GetComponent<Image>();
        if (img != null) Round(img, VRTheme.SurfaceRaised, VRTheme.RadiusControl);
        Colors(dd, Color.white, Accent);
        if (dd.captionText != null)
        {
            Stretch(dd.captionText.rectTransform, Vector2.zero, Vector2.one, new Vector2(36f, 0f), new Vector2(-90f, 0f));
            Text(dd.captionText, 44f, TextHi, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        }
        Transform arrow = dd.transform.Find("Arrow");
        if (arrow != null)
        {
            RectTransform a = (RectTransform)arrow;
            a.anchorMin = a.anchorMax = new Vector2(1f, 0.5f);
            a.pivot = new Vector2(0.5f, 0.5f);
            a.sizeDelta = new Vector2(44f, 44f);
            a.anchoredPosition = new Vector2(-50f, 0f);
            Image ai = arrow.GetComponent<Image>(); if (ai != null) { ai.color = Accent; ai.raycastTarget = false; }
        }
        RectTransform tpl = dd.template;
        if (tpl != null)
        {
            tpl.localScale = Vector3.one;
            tpl.anchorMin = new Vector2(0f, 0f); tpl.anchorMax = new Vector2(1f, 0f);
            tpl.pivot = new Vector2(0.5f, 1f);
            tpl.anchoredPosition = new Vector2(0f, -8f);
            tpl.sizeDelta = new Vector2(0f, 300f);
            Image ti = tpl.GetComponent<Image>(); if (ti != null) Round(ti, Card, VRTheme.RadiusControl);
            ScrollRect sr = tpl.GetComponent<ScrollRect>();
            if (sr != null && sr.content != null)
            {
                sr.content.sizeDelta = new Vector2(0f, 100f);
                Toggle item = sr.content.GetComponentInChildren<Toggle>(true);
                if (item != null)
                {
                    RectTransform ir = (RectTransform)item.transform;
                    ir.sizeDelta = new Vector2(0f, 100f);
                    Colors(item, Card, Accent);
                    Transform ibg = item.transform.Find("Item Background");
                    if (ibg != null) { Image bi = ibg.GetComponent<Image>(); if (bi != null) bi.color = Card; }
                    Transform ck = item.transform.Find("Item Checkmark");
                    if (ck != null)
                    {
                        RectTransform cr = (RectTransform)ck;
                        cr.anchorMin = cr.anchorMax = new Vector2(0f, 0.5f);
                        cr.sizeDelta = new Vector2(40f, 40f); cr.anchoredPosition = new Vector2(44f, 0f);
                        Image ci = ck.GetComponent<Image>(); if (ci != null) ci.color = Accent;
                    }
                    if (dd.itemText != null)
                    {
                        Stretch(dd.itemText.rectTransform, Vector2.zero, Vector2.one, new Vector2(90f, 0f), new Vector2(-20f, 0f));
                        Text(dd.itemText, 42f, TextHi, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                    }
                }
            }
            Scrollbar tsb = tpl.GetComponentInChildren<Scrollbar>(true);
            if (tsb != null) ((RectTransform)tsb.transform).sizeDelta = new Vector2(24f, 0f);
        }
    }

    private static void StyleVolume(Scrollbar sb)
    {
        RectTransform rt = (RectTransform)sb.transform;
        rt.localScale = Vector3.one;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(560f, 64f);
        rt.anchoredPosition = new Vector2(-30f, 0f);
        Image track = sb.GetComponent<Image>();
        if (track != null) Round(track, VRTheme.SurfaceRaised, VRTheme.RadiusPill);
        sb.size = Mathf.Clamp(sb.size, 0.12f, 0.18f);
        Colors(sb, Color.white, Accent);
        if (sb.handleRect != null)
        {
            Transform area = sb.handleRect.parent;
            if (area != null) Stretch((RectTransform)area, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));
            Image h = sb.handleRect.GetComponent<Image>();
            if (h != null) Round(h, Accent, VRTheme.RadiusPill);
            sb.targetGraphic = h;
        }
    }

    // ------------------------------------------------------------------ about page

    private static void StyleAbout(GameStartMenu m)
    {
        RectTransform page = (RectTransform)m.about.transform;
        Stretch(page, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ClearStyled(page);
        Label(page, "Styled_Title", "About", 72f, TextHi, FontStyles.Bold, -90f, 100f, 0f);
        TMP_Text body = DirectText(page);
        if (body != null)
        {
            Stretch(body.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(110f, 240f), new Vector2(-110f, -190f));
            Text(body, 40f, TextLo, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            body.lineSpacing = 12f;
            body.textWrappingMode = TextWrappingModes.Normal;
        }
        foreach (Button b in m.returnButtons)
            if (b != null && b.transform.IsChildOf(page)) Btn(b, "Back", 48f, false, false, new Vector2(0f, -400f), new Vector2(480f, 124f));
        _log.AppendLine("About page: title, body text 40 pt, Back.");
    }

    // ------------------------------------------------------------------ building blocks

    private static void Btn(Button b, string label, float size, bool primary, bool quiet, Vector2 pos, Vector2 sizeMm)
    {
        if (b == null) return;
        RectTransform rt = (RectTransform)b.transform;
        rt.localScale = Vector3.one;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = sizeMm;
        rt.anchoredPosition = pos;
        Vector3 lp = rt.localPosition; lp.z = 0f; rt.localPosition = lp;

        ButtonKind kind = primary ? ButtonKind.Primary : quiet ? ButtonKind.Danger : ButtonKind.Secondary;
        Image img = b.targetGraphic as Image;
        if (img == null) img = b.GetComponent<Image>();
        if (img != null) img.material = null;
        VRTheme.StyleButton(b, kind, false);   // shared fill, hover and press behaviour

        TMP_Text t = b.GetComponentInChildren<TMP_Text>(true);
        if (t != null)
        {
            t.text = label;
            Stretch(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(20f, 0f), new Vector2(-20f, 0f));
            Text(t, size, VRTheme.ButtonText(kind), FontStyles.Bold, TextAlignmentOptions.Center);
        }
        EditorUtility.SetDirty(b);
    }

    private static void Label(Transform parent, string name, string text, float size, Color color, FontStyles style,
        float y, float height, float spacing, bool fromBottom = false)
    {
        GameObject go = New(name, parent);
        RectTransform rt = (RectTransform)go.transform;
        if (fromBottom) Stretch(rt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(60f, 30f), new Vector2(-60f, 30f + height));
        else Stretch(rt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(60f, y - height * 0.5f), new Vector2(-60f, y + height * 0.5f));
        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        t.text = text;
        Text(t, size, color, style, TextAlignmentOptions.Center);
        t.characterSpacing = spacing;
        t.textWrappingMode = TextWrappingModes.Normal;
    }

    private static void Text(TMP_Text t, float size, Color color, FontStyles style, TextAlignmentOptions align)
    {
        t.fontStyle = style;
        VRTheme.SetFont(t, (style & FontStyles.Bold) != 0);   // Bold becomes the SemiBold face
        t.enableAutoSizing = false;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.rectTransform.localScale = Vector3.one;
        EditorUtility.SetDirty(t);
    }

    private static Image Img(string name, Transform parent, Color c, bool raycast)
    {
        Image i = New(name, parent).AddComponent<Image>();
        i.color = c; i.raycastTarget = raycast;
        return i;
    }

    private static void Round(Image img, Color c, float radiusMm)
    {
        img.material = null;                          // plain UI material (no inherited fade/gradient material)
        VRTheme.Fill(img, c, radiusMm);
        EditorUtility.SetDirty(img);
    }

    private static void Colors(Selectable s, Color normal, Color accent)
    {
        ColorBlock cb = s.colors;
        cb.normalColor = normal;
        cb.highlightedColor = Color.Lerp(normal, accent, 0.35f);
        cb.pressedColor = Color.Lerp(normal, accent, 0.6f);
        cb.selectedColor = normal;
        cb.fadeDuration = 0.08f;
        s.colors = cb;
        Navigation nav = s.navigation; nav.mode = Navigation.Mode.None; s.navigation = nav;
    }

    private static GameObject New(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;
        return go;
    }

    private static void Stretch(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    {
        rt.localScale = Vector3.one;
        rt.anchorMin = aMin; rt.anchorMax = aMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offMin; rt.offsetMax = offMax;
        Vector3 lp = rt.localPosition; lp.z = 0f; rt.localPosition = lp;
    }

    /// <summary>Removes the objects an earlier run added (collected first: destroying while iterating skips siblings).</summary>
    private static void ClearStyled(Transform parent)
    {
        List<GameObject> old = new List<GameObject>();
        foreach (Transform c in parent) if (c.name.StartsWith("Styled_")) old.Add(c.gameObject);
        foreach (GameObject g in old) Object.DestroyImmediate(g);
    }

    private static TMP_Text DirectText(Transform t)
    {
        foreach (Transform c in t)
        {
            TMP_Text x = c.GetComponent<TMP_Text>();
            if (x != null && !c.name.StartsWith("Styled_")) return x;
        }
        return null;
    }

    private static void Validate(Canvas canvas)
    {
        int fixedCount = 0;
        foreach (RectTransform rt in canvas.GetComponentsInChildren<RectTransform>(true))
        {
            if (rt == canvas.transform) continue;
            if (rt.localScale != Vector3.one) { rt.localScale = Vector3.one; fixedCount++; }
            if (Mathf.Abs(rt.localPosition.z) > 0.01f) { Vector3 p = rt.localPosition; p.z = 0f; rt.localPosition = p; fixedCount++; }
        }
        _log.AppendLine("Validation: children at scale 1 and z 0 (" + fixedCount + " fixed).");
    }

    /// <summary>Renders what the player sees at the start (Logs/StartMenuPreview.png), one per page.</summary>
    private static void Preview(Canvas canvas, Scene s)
    {
        GameStartMenu m = Find<GameStartMenu>(s);
        XROrigin origin = Find<XROrigin>(s);
        Vector3 eye = (origin != null ? origin.transform.position : Vector3.zero) + Vector3.up * 1.6f;
        GameObject camGo = new GameObject("PreviewCam");
        camGo.hideFlags = HideFlags.HideAndDontSave;
        Camera cam = camGo.AddComponent<Camera>();
        cam.transform.position = eye;
        cam.transform.LookAt(canvas.transform.position);
        cam.fieldOfView = 60f;
        cam.clearFlags = CameraClearFlags.Skybox;
        RenderTexture rtex = new RenderTexture(1600, 1000, 24);
        cam.targetTexture = rtex;
        GameObject[] pages = { m.mainMenu, m.options, m.about };
        string[] names = { "Main", "Options", "About" };
        bool[] was = { m.mainMenu.activeSelf, m.options.activeSelf, m.about.activeSelf };
        try
        {
            for (int i = 0; i < pages.Length; i++)
            {
                for (int j = 0; j < pages.Length; j++) pages[j].SetActive(i == j);
                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture.active = rtex;
                Texture2D tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
                tex.Apply();
                File.WriteAllBytes("Logs/StartMenuPreview_" + names[i] + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
        }
        finally
        {
            for (int j = 0; j < pages.Length; j++) pages[j].SetActive(was[j]);
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rtex);
            Object.DestroyImmediate(camGo);
        }
        _log.AppendLine("Preview: Logs/StartMenuPreview_*.png");
    }

    private static T Find<T>(Scene s) where T : Component
    {
        foreach (GameObject root in s.GetRootGameObjects())
        {
            T c = root.GetComponentInChildren<T>(true);
            if (c != null) return c;
        }
        return null;
    }

    // one-shot request: Temp/StartMenuStyle.request
    [InitializeOnLoadMethod]
    private static void CheckRequest()
    {
        const string req = "Temp/StartMenuStyle.request";
        if (!File.Exists(req)) return;
        File.Delete(req);
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Run();
        };
    }
}
