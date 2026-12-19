#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LocalizationSystemMini
{
    /// <summary>
    /// Shows a welcome popup once per package version and exposes the two
    /// editor entry points this mini package needs: the popup itself and the
    /// demo scene. All work lives here; no other editor script is required.
    /// </summary>
    [InitializeOnLoad]
    internal static class WelcomeLauncher
    {
        // Bump on release to re-show the popup for existing installs.
        const string PrefsVersion = "1.0.3";

        internal const string DocsUrl = "https://github.com/octantast/Localization-System-Mini/blob/main/README.md";
        internal const string TutorialUrl = "https://youtu.be/8RE4LOaLAI4?si=zGEDWbacba1f0PTA";
        internal const string DiscordUrl = "https://discord.gg/6SPxKpFZFC";
        internal const string YoutubeUrl = "https://www.youtube.com/channel/UCl5ZPQd1c08ZXIze7vo24Bg";
        internal const string AssetStoreUrl = "https://assetstore.unity.com/publishers/109611";
        internal const string ReviewUrl = "https://assetstore.unity.com/packages/tools/localization/tooltip-localization-system-mini-347544#reviews";

        // Demo scene: accept either a file at ".../DemoScene.unity" or a folder
        // ".../DemoScene" containing the scene. The package ships one of the two.
        const string DemoSceneFolder = "Assets/OctantaStudio/CSV Localization/DemoScene";

        const string WelcomeMenuPath = "Tools/Tooltip Localization System/Show Welcome Window";
        const string DemoMenuPath = "Tools/Tooltip Localization System/Open Demo Scene";

        // Once per Editor session, even after domain reloads.
        const string SessionKey = "OctantaStudio.LSM.WelcomeChecked";
        // Once per package version, persisted across Editor restarts.
        static readonly string PrefKey = "OctantaStudio.LSM.WelcomeShown." + PrefsVersion;

        static WelcomeLauncher()
        {
            if (SessionState.GetBool(SessionKey, false)) return;
            // Two chained delayCalls let the Editor finish startup and complete
            // at least one repaint before the popup is shown - no first-frame pop-in.
            EditorApplication.delayCall += () => EditorApplication.delayCall += TryShow;
        }

        static void TryShow()
        {
            if (Application.isBatchMode) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorPrefs.GetBool(PrefKey, false)) return;

            // Retry until the Editor finishes importing and compiling.
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryShow;
                return;
            }

            SessionState.SetBool(SessionKey, true);
            EditorPrefs.SetBool(PrefKey, true);
            WelcomeWindow.ShowWindow();
        }

        [MenuItem(WelcomeMenuPath, priority = 100)]
        static void ShowManual() => WelcomeWindow.ShowWindow();

        // ----------------------------------------------------------------------
        // Demo scene
        // ----------------------------------------------------------------------

        [MenuItem(DemoMenuPath, priority = 0)]
        static void OpenDemoSceneMenu() => OpenDemoScene();

        // Disabled during Play Mode: opening a scene would tear down runtime state.
        [MenuItem(DemoMenuPath, true)]
        static bool OpenDemoSceneValidate() => !EditorApplication.isPlaying;

        /// <summary>
        /// Opens the bundled demo scene. Shared by the menu item and the button
        /// inside the welcome popup, so the "save unsaved work / ping the
        /// opened scene" behaviour lives in exactly one place.
        ///
        /// Returns false when the scene is missing or the user cancelled the
        /// "save modified scenes?" prompt - callers use this to decide whether
        /// to close the popup.
        /// </summary>
        internal static bool OpenDemoScene()
        {
            string scenePath = FindDemoScenePath();
            if (string.IsNullOrEmpty(scenePath))
            {
                Debug.LogError(
                    "[Localization System Mini] Demo scene not found. Expected '" +
                    DemoSceneFolder + ".unity' or a .unity asset inside '" +
                    DemoSceneFolder + "'.");
                return false;
            }

            // Save / confirm unsaved work first - OpenScene(Single) discards it
            // without prompting.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return false;

            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // Ping (not Selection.activeObject): highlights the file in the
            // Project window without replacing the Inspector with the SceneAsset
            // inspector.
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath));
            return true;
        }

        static string FindDemoScenePath()
        {
            // Case 1: DemoScene is the scene file itself (".../DemoScene.unity").
            string direct = DemoSceneFolder + ".unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(direct) != null)
                return direct;

            // Case 2: DemoScene is a folder containing one or more scenes.
            if (AssetDatabase.IsValidFolder(DemoSceneFolder))
            {
                string[] guids = AssetDatabase.FindAssets("t:SceneAsset", new[] { DemoSceneFolder });
                if (guids.Length > 0)
                    return AssetDatabase.GUIDToAssetPath(guids[0]);
            }

            return null;
        }
    }

    /// <summary>
    /// Welcome popup styled as a war fan (tessen) in the blue of the demo scene,
    /// turned sideways: the rivet sits on the left edge and the seven blades
    /// open to the right, from top to bottom. Each blade carries one action as
    /// a tapered tile with the label running along the blade. The centre blade
    /// is the primary action (Open Demo Scene): a black blade ending in a ">"
    /// tip that slides out past the rim on hover and folds the fan shut on click.
    /// The bottom blade holds the review request as a folded paper note slipped
    /// between the blades, as notes once were passed through a fan: white paper,
    /// one turned-over corner, the end sticking out past the rim. The note's
    /// hover feedback is the slide out - its paper stays white.
    ///
    /// The empty wedges beside the rivet hold the advice line translated into
    /// Japanese, Traditional Chinese and Korean, written in vertical columns
    /// with the Noto fonts shipped in the package (top left), and the title
    /// (bottom left). Text outside the fan switches between white and black
    /// with the Editor skin; the window background is left untouched.
    ///
    /// Everything is immediate-mode and stateless apart from four values: the
    /// open/shut timestamps, the tile that is slid out and the "fully open"
    /// flag. Only two timings exist (open and shut); hover is an instant state
    /// change, never an animation. Typography is limited to two sizes
    /// (14 heading, 11 body), Bold for the heading and the primary blade.
    /// </summary>
    internal class WelcomeWindow : EditorWindow
    {
        const float WinW = 390f;
        const float WinH = 470f;

        // ---------------- fan geometry ----------------

        const float PivotX = 110f;
        const float Radius = 250f;
        const float HalfSpan = 62f;   // degrees to each side of the horizontal axis

        // Angle (degrees from vertical, clockwise) of the fan axis: pointing right.
        const float Axis = 90f;

        // Tile band along each blade (distance from the rivet). Tiles fill the
        // blade up to the rim; the side gap stays below the spoke half-width so
        // the spokes hide every seam and no paper shows around a tile.
        const float TileR0 = 80f;
        const float TileR1 = Radius;
        const float TileGap = 1.2f;

        // Demo blade: straight body up to DemoShoulder, then the ">" tip at
        // DemoTip. On hover the whole outer part moves out by DemoSlide.
        const float DemoShoulder = 208f;
        const float DemoTip = 246f;
        const float DemoSlide = 16f;

        // Review note: the same trapezoid body, ending NoteOut past the rim.
        // On hover it is pulled out by NoteSlide more. One outer corner is turned
        // over, NoteFold pixels along each of its two edges. The bottom blade has
        // little room below the rim, so NoteOut + NoteSlide must stay small.
        const float NoteOut = 6f;
        const float NoteSlide = 8f;
        const float NoteFold = 16f;

        // Spokes: grey needles from the rivet; the tip pokes SpokeOverhang past the rim.
        const float SpokeHalfWidth = 2.5f;      // at the rivet
        const float SpokeRimHalfWidth = 1.2f;   // at the rim; must stay >= TileGap
        const float SpokeOverhang = 10f;

        // The two outer spokes are the guard sticks: the same grey needle, only wider.
        const float GuardHalfWidth = 4.5f;
        const float GuardRimHalfWidth = 3f;

        // ---------------- timings ----------------

        // Only two timings: open and shut. Open is linear; each blade eases on its
        // own inside BladeAngle. Blade i starts Stagger * i / (N - 1) / (1 + Stagger)
        // of the timeline later than blade 0, which gives the ripple of a real fan.
        // Shut is an accelerating fall (fast snap into the handle).
        const float OpenTime = 0.7f;
        const float ShutTime = 0.25f;
        const float Stagger = 0.5f;

        // Tiles and labels fade in over the last part of the opening.
        const float FadeStart = 0.8f;

        // ---------------- typography ----------------

        // Typography scale. Only these two sizes are used in the file.
        const int FontHeading = 14;
        const int FontBody = 11;

        const string FontsFolder = "Assets/OctantaStudio/CSV Localization/Fonts";

        // Prolonged sound mark of Japanese: drawn rotated in vertical columns.
        const char ProlongedMark = '\u30FC';

        // ---------------- palette ----------------

        // Taken from the demo scene: its blue, white bubbles, black text.
        // Tiles rest in light blue and turn white on hover.
        static readonly Color Blue = new Color32(102, 145, 214, 255);
        static readonly Color Spoke = new Color32(150, 153, 162, 255);
        static readonly Color Ink = new Color32(16, 16, 20, 255);
        static readonly Color InkHover = new Color32(58, 58, 70, 255);
        static readonly Color White = Color.white;
        static readonly Color TileRest = new Color32(226, 236, 251, 255);
        static readonly Color TileHover = Color.white;

        // The review note is white paper, so it stands apart from the blue
        // tiles. The flap is the turned-over corner, a shade darker, so the
        // fold reads on white. Hover feedback for the note is the slide out:
        // the paper colour does not change.
        static readonly Color NoteRest = Color.white;
        static readonly Color NoteHover = Color.white;
        static readonly Color NoteFlap = new Color32(220, 220, 220, 255);

        // Text that sits on the window background and not on the fan.
        static Color Outside => EditorGUIUtility.isProSkin ? White : Ink;

        // ---------------- content ----------------

        // Link: a plain tile that opens a URL. Demo: the primary blade, opens the
        // demo scene. Note: a link drawn as a folded paper note.
        enum TileKind { Link, Demo, Note }

        // One entry per blade, from the top blade to the bottom one. The Url of
        // the Demo entry is unused.
        static readonly (string Label, string Url, TileKind Kind)[] Tiles =
        {
            ("Discord", WelcomeLauncher.DiscordUrl, TileKind.Link),
            ("YouTube", WelcomeLauncher.YoutubeUrl, TileKind.Link),
            ("Asset Store", WelcomeLauncher.AssetStoreUrl, TileKind.Link),
            ("Open Demo Scene", null, TileKind.Demo),
            ("Documentation", WelcomeLauncher.DocsUrl, TileKind.Link),
            ("Full System Demo", WelcomeLauncher.TutorialUrl, TileKind.Link),
            ("Leave a Review", WelcomeLauncher.ReviewUrl, TileKind.Note),
        };

        // Angular width of one blade. Declared after Tiles: static fields are
        // initialised in textual order.
        static readonly float Step = HalfSpan * 2f / Tiles.Length;

        // The advice line "Keep tooltips clear, so they read naturally in every
        // language." per language, one string per column in reading order. Columns
        // are drawn right to left, like vertical CJK text. A space leaves an empty
        // cell. No punctuation: the fonts have no vertical forms for it.
        // Unicode escapes keep the file safe from source-encoding issues.
        static readonly string[][] LangColumns =
        {
            new[] // Japanese
            {
                "\u30C4\u30FC\u30EB\u30C1\u30C3\u30D7\u306F\u660E\u78BA\u306B", // tooltips are clear
                "\u3069\u306E\u8A00\u8A9E\u3067\u3082\u81EA\u7136\u306B\u8AAD\u3081\u308B\u3088\u3046\u306B", // read naturally in every language
            },
            new[] // Traditional Chinese
            {
                "\u5DE5\u5177\u63D0\u793A\u52D9\u6C42\u6E05\u6670", // tooltips must be clear
                "\u8B93\u6BCF\u7A2E\u8A9E\u8A00\u90FD\u80FD\u81EA\u7136\u95B1\u8B80", // every language reads naturally
            },
            new[] // Korean
            {
                "\uD234\uD54D\uC740 \uBA85\uD655\uD558\uAC8C", // tooltips clear
                "\uBAA8\uB4E0 \uC5B8\uC5B4\uC5D0\uC11C", // in every language
                "\uC790\uC5F0\uC2A4\uB7FD\uAC8C \uC77D\uD788\uB3C4\uB85D", // so they read naturally
            },
        };

        // Shown instead of the glyphs while a language font is missing.
        static readonly string[] LangCodes = { "JA", "ZH", "KO" };
        static readonly string[] LangFontNames =
        {
            "NotoSansJP-VariableFont_wght",
            "NotoSansTC-VariableFont_wght",
            "NotoSansKR-VariableFont_wght",
        };

        // ---------------- state ----------------

        Font[] _langFonts;
        bool _fontsTried;

        // Cached label style, created lazily on the first OnGUI call. Do NOT
        // create it in OnEnable: EditorStyles.label can be null that early
        // (before the editor finishes loading its skin). OnGUI is always safe.
        GUIStyle _label;
        Font _defaultFont;

        bool _ready;          // true while the fan is fully open and accepts clicks
        int _slidTile = -1;   // tile pushed out by hover (also its hit-test shape), -1 when none
        double _openedAt;
        double _shutAt = -1;  // negative while the fan stays open

        public static void ShowWindow()
        {
            var w = GetWindow<WelcomeWindow>(true, "Tooltip Localization System mini", true);
            var size = new Vector2(WinW, WinH);
            w.minSize = size;
            w.maxSize = size;
            w.Restart();
            w.Show();
        }

        void OnEnable()
        {
            wantsMouseMove = true;
            Restart();
        }

        void Restart()
        {
            _openedAt = EditorApplication.timeSinceStartup;
            _shutAt = -1;
            _slidTile = -1;
        }

        void Shut()
        {
            if (_shutAt < 0) _shutAt = EditorApplication.timeSinceStartup;
        }

        void Update()
        {
            double now = EditorApplication.timeSinceStartup;

            if (_shutAt >= 0)
            {
                // Close when the fall finishes; repaint while it runs.
                if (now - _shutAt > ShutTime) { Close(); return; }
                Repaint();
                return;
            }

            // Repaint while the open animation runs or the fonts are still
            // waiting to load. The +0.1s tail guarantees a final repaint after
            // OpenTime so the window settles on open = 1 and _ready flips true.
            if (!_fontsTried || now - _openedAt < OpenTime + 0.1) Repaint();
        }

        void OnGUI()
        {
            Event e = Event.current;
            bool repaint = e.type == EventType.Repaint;

            // Hover colours and the sliding tiles follow the mouse: redraw on every move.
            if (e.type == EventType.MouseMove) Repaint();

            EnsureFonts();
            EnsureStyles();

            float open = OpenAmount();
            _ready = _shutAt < 0 && open >= 1f;

            var pivot = new Vector2(PivotX, position.height * 0.5f);
            if (repaint) DrawFan(pivot, open);

            // Tiles and labels fade in during the last part of the opening.
            float alpha = Mathf.Clamp01((open - FadeStart) / (1f - FadeStart));
            if (alpha > 0f)
            {
                Color prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, alpha);
                if (repaint) DrawLabels();
                DrawTiles(pivot, repaint);
                GUI.color = prev;
            }

            // Spokes go last, on top of the tiles: they cover the seams.
            if (repaint) DrawSpokes(pivot, open);
        }

        // 0 = folded, 1 = fully open. Open is linear (blades ease individually),
        // shut is a quick accelerating fall.
        float OpenAmount()
        {
            double now = EditorApplication.timeSinceStartup;
            if (_shutAt >= 0)
            {
                float t = Mathf.Clamp01((float)(now - _shutAt) / ShutTime);
                return 1f - t * t;
            }
            return Mathf.Clamp01((float)(now - _openedAt) / OpenTime);
        }

        // ---------------- fan ----------------

        // Angle of blade i's centre line when the fan is fully open, in degrees
        // from the fan axis.
        static float BladeOffset(int i) => -HalfSpan + Step * (i + 0.5f);

        // Angle of blade i's centre line at the given open amount, in degrees
        // from vertical. Every blade opens over the same slice of the timeline;
        // blade i starts Stagger * i / (N - 1) / (1 + Stagger) of the way through,
        // which gives the ripple of a real fan. All blades start stacked on
        // blade 0 and spread out one after another.
        static float BladeAngle(int i, float open)
        {
            float span = 1f / (1f + Stagger);   // per-blade opening duration
            float start = Stagger * i / (Tiles.Length - 1) * span;
            float t = Mathf.Clamp01((open - start) / span);
            return Axis + Mathf.Lerp(BladeOffset(0), BladeOffset(i), Mathf.SmoothStep(0f, 1f, t));
        }

        void DrawFan(Vector2 c, float open)
        {
            // Plain grey handle to the left of the rivet.
            Fill(new Rect(c.x - 56f, c.y - 5f, 62f, 10f), Spoke);

            for (int i = 0; i < Tiles.Length; i++)
            {
                float a = BladeAngle(i, open);
                // 0.3 degrees of overlap keeps hairline gaps out of neighbouring blades.
                DrawBlade(c, a - Step * 0.5f - 0.3f, a + Step * 0.5f + 0.3f);
            }

            // Round rivet, same grey as the handle.
            DrawDisc(c, 11f, Spoke);
        }

        // One spoke on every blade edge. The two outer ones are wider and act as
        // the guard sticks.
        void DrawSpokes(Vector2 c, float open)
        {
            int last = Tiles.Length - 1;
            DrawSpoke(c, BladeAngle(0, open) - Step * 0.5f, GuardHalfWidth, GuardRimHalfWidth);
            for (int i = 1; i <= last; i++)
                DrawSpoke(c, BladeAngle(i, open) - Step * 0.5f, SpokeHalfWidth, SpokeRimHalfWidth);
            DrawSpoke(c, BladeAngle(last, open) + Step * 0.5f, GuardHalfWidth, GuardRimHalfWidth);
        }

        // A circular sector from the rivet to the rim, approximated by a short fan of points.
        static void DrawBlade(Vector2 c, float a0, float a1)
        {
            const int Seg = 4;

            var poly = new Vector3[Seg + 2];
            poly[0] = c;
            for (int k = 0; k <= Seg; k++)
                poly[1 + k] = PtRad(c, Mathf.Lerp(a0, a1, k / (float)Seg) * Mathf.Deg2Rad, Radius);

            DrawPoly(Blue, poly);
        }

        // A needle: wide at the rivet, narrowing along the blade and ending in a
        // point past the rim.
        static void DrawSpoke(Vector2 c, float deg, float hubHalf, float rimHalf)
        {
            float a = deg * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
            Vector2 nrm = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 baseC = c + dir * 16f;
            Vector2 rimC = c + dir * Radius;

            DrawPoly(Spoke,
                baseC - nrm * hubHalf,
                baseC + nrm * hubHalf,
                rimC + nrm * rimHalf,
                c + dir * (Radius + SpokeOverhang),
                rimC - nrm * rimHalf);
        }

        // Angle in radians from vertical, clockwise; GUI space has y pointing down.
        static Vector3 PtRad(Vector2 c, float rad, float r)
            => new Vector3(c.x + Mathf.Sin(rad) * r, c.y - Mathf.Cos(rad) * r, 0f);

        // ---------------- tiles ----------------

        // One tile per blade. Hit testing runs against the tile polygon, so
        // clicks follow the tilted shape and not its bounding box. Drawing is
        // skipped on every event except Repaint; input is handled on the rest.
        void DrawTiles(Vector2 c, bool repaint)
        {
            Event e = Event.current;
            bool anyHover = false;

            // Only these events carry a usable pointer position; a Layout pass must
            // not change which tile is slid out.
            bool pointer = repaint || e.type == EventType.MouseMove;

            for (int t = 0; t < Tiles.Length; t++)
            {
                float offset = BladeOffset(t);   // degrees from the fan axis
                float deg = Axis + offset;

                TileKind kind = Tiles[t].Kind;
                bool moves = kind != TileKind.Link;   // the demo blade and the note slide out
                bool enabled = !(kind == TileKind.Demo && EditorApplication.isPlaying);

                // Requested for every tile on every event, so ids stay stable.
                int id = GUIUtility.GetControlID(FocusType.Passive);

                // A sliding tile is hit-tested in its current pose, so the slid-out
                // end stays hovered and the tile cannot flicker at its own edge.
                bool slid = moves && _slidTile == t;
                Vector3[] poly = TilePoly(kind, c, deg, slid, out Vector3 flapTip);
                bool hover = _ready && enabled && PointInConvex(poly, e.mousePosition);
                anyHover |= hover;

                if (moves)
                {
                    if (pointer)
                    {
                        if (hover) _slidTile = t;
                        else if (slid) _slidTile = -1;
                    }

                    // The drawn pose follows the current hover.
                    if (hover != slid) poly = TilePoly(kind, c, deg, hover, out flapTip);
                }

                if (repaint)
                {
                    Color fill = TileFill(kind, hover);
                    fill.a *= enabled ? 1f : 0.5f;
                    DrawPoly(fill, poly);

                    // The turned-over corner of the note: poly[2] and poly[3] are the
                    // ends of the fold line, flapTip is where the corner landed.
                    if (kind == TileKind.Note) DrawPoly(NoteFlap, poly[2], poly[3], flapTip);

                    // Label along the blade, reading away from the rivet. Every blade
                    // points into the right half-plane, so the text is never upside down.
                    float rEnd = TileEnd(kind, hover);
                    Vector2 mid = PtRad(c, deg * Mathf.Deg2Rad, (TileR0 + rEnd) * 0.5f);
                    float len = rEnd - TileR0 - 10f;
                    bool primary = kind == TileKind.Demo;
                    Matrix4x4 saved = GUI.matrix;
                    GUIUtility.RotateAroundPivot(offset, mid);
                    Text(new Rect(mid.x - len * 0.5f, mid.y - 10f, len, 20f), Tiles[t].Label, FontBody,
                        primary ? White : Ink, primary ? FontStyle.Bold : FontStyle.Normal);
                    GUI.matrix = saved;
                }

                // Click = press and release on the same tile. The control id owns the
                // mouse in between, so a press that starts elsewhere never fires it.
                switch (e.GetTypeForControl(id))
                {
                    case EventType.MouseDown:
                        if (hover && e.button == 0)
                        {
                            GUIUtility.hotControl = id;
                            e.Use();
                        }
                        break;

                    case EventType.MouseUp:
                        if (GUIUtility.hotControl == id)
                        {
                            GUIUtility.hotControl = 0;
                            e.Use();
                            if (hover) Activate(t);
                        }
                        break;
                }
            }

            // One link cursor over the whole window while any tile is hovered:
            // cursor rects are rectangular, the tiles are not.
            if (anyHover && repaint)
                EditorGUIUtility.AddCursorRect(new Rect(0f, 0f, position.width, position.height), MouseCursor.Link);
        }

        void Activate(int tile)
        {
            if (Tiles[tile].Kind == TileKind.Demo)
            {
                if (WelcomeLauncher.OpenDemoScene()) Shut();
                return;
            }

            Application.OpenURL(Tiles[tile].Url);
        }

        static Color TileFill(TileKind kind, bool hover)
        {
            switch (kind)
            {
                case TileKind.Demo: return hover ? InkHover : Ink;
                case TileKind.Note: return hover ? NoteHover : NoteRest;
                default: return hover ? TileHover : TileRest;
            }
        }

        // Distance from the rivet to the outer end of a tile in the given pose.
        static float TileEnd(TileKind kind, bool slid)
        {
            switch (kind)
            {
                case TileKind.Demo: return DemoShoulder + (slid ? DemoSlide : 0f);
                case TileKind.Note: return TileR1 + NoteOut + (slid ? NoteSlide : 0f);
                default: return TileR1;
            }
        }

        // Outline of a tile in the given pose. flapTip is only set for the note.
        static Vector3[] TilePoly(TileKind kind, Vector2 c, float deg, bool slid, out Vector3 flapTip)
        {
            flapTip = Vector3.zero;
            switch (kind)
            {
                case TileKind.Demo: return DemoPoly(c, deg, slid);
                case TileKind.Note: return NotePoly(c, deg, slid, out flapTip);
                default: return LinkPoly(c, deg);
            }
        }

        // Trapezoid inside a blade: inner-left, inner-right, outer-right,
        // outer-left. The side gap is constant in pixels, so the tile keeps an
        // even margin to the spokes along its whole length.
        static Vector3[] LinkPoly(Vector2 c, float deg)
        {
            float half = Step * 0.5f * Mathf.Deg2Rad;
            float a0 = half - TileGap / TileR0;
            float a1 = half - TileGap / TileR1;
            float d = deg * Mathf.Deg2Rad;
            return new[]
            {
                PtRad(c, d - a0, TileR0), PtRad(c, d + a0, TileR0),
                PtRad(c, d + a1, TileR1), PtRad(c, d - a1, TileR1),
            };
        }

        // Demo blade: the same trapezoid body, ending in a pointed ">" tip.
        // slid pushes the shoulders and the tip outward by DemoSlide.
        static Vector3[] DemoPoly(Vector2 c, float deg, bool slid)
        {
            float shift = slid ? DemoSlide : 0f;
            float rs = DemoShoulder + shift;
            float rt = DemoTip + shift;
            float half = Step * 0.5f * Mathf.Deg2Rad;
            float a0 = half - TileGap / TileR0;
            float aS = half - TileGap / rs;
            float d = deg * Mathf.Deg2Rad;
            return new[]
            {
                PtRad(c, d - a0, TileR0), PtRad(c, d + a0, TileR0),
                PtRad(c, d + aS, rs),
                PtRad(c, d, rt),
                PtRad(c, d - aS, rs),
            };
        }

        // Review note: the blade trapezoid with its outer-right corner cut off.
        // The cut is the fold line; flapTip is the cut-off corner mirrored across
        // it, which is where the turned-over corner lies on the paper. The outline
        // is returned as inner-left, inner-right, fold on the side edge, fold on
        // the end edge, outer-left.
        static Vector3[] NotePoly(Vector2 c, float deg, bool slid, out Vector3 flapTip)
        {
            float rEnd = TileEnd(TileKind.Note, slid);
            float half = Step * 0.5f * Mathf.Deg2Rad;
            float a0 = half - TileGap / TileR0;
            float aEnd = half - TileGap / rEnd;
            float aFold = half - TileGap / (rEnd - NoteFold);
            float d = deg * Mathf.Deg2Rad;

            Vector3 corner = PtRad(c, d + aEnd, rEnd);
            Vector3 outerLeft = PtRad(c, d - aEnd, rEnd);
            Vector3 foldOnSide = PtRad(c, d + aFold, rEnd - NoteFold);
            Vector3 foldOnEnd = corner + (outerLeft - corner).normalized * NoteFold;
            flapTip = Mirror(corner, foldOnSide, foldOnEnd);

            return new[]
            {
                PtRad(c, d - a0, TileR0), PtRad(c, d + a0, TileR0),
                foldOnSide, foldOnEnd, outerLeft,
            };
        }

        // Mirror image of point p across the line through a and b.
        static Vector3 Mirror(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 along = (b - a).normalized;
            Vector3 foot = a + along * Vector3.Dot(p - a, along);
            return foot * 2f - p;
        }

        // Same-side test: the point is inside a convex polygon when it never
        // lies on both sides of its edges.
        static bool PointInConvex(Vector3[] p, Vector2 m)
        {
            bool pos = false, neg = false;
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 a = p[i];
                Vector3 b = p[(i + 1) % p.Length];
                float cross = (b.x - a.x) * (m.y - a.y) - (b.y - a.y) * (m.x - a.x);
                if (cross > 0f) pos = true;
                else if (cross < 0f) neg = true;
                if (pos && neg) return false;
            }
            return true;
        }

        // ---------------- labels ----------------

        void DrawLabels()
        {
            // Languages in the top-left wedge, aligned to the top edge.
            DrawVerticalLanguages(16f, 16f);

            // Title block in the bottom-left wedge, anchored to the bottom edge.
            const float blockH = 112f;
            const float blockMargin = 22f;
            float y = position.height - blockMargin - blockH;

            Text(new Rect(16f, y, 190f, 18f), "Thanks for installing", FontBody, Outside,
                FontStyle.Normal, TextAnchor.MiddleLeft);
            Text(new Rect(16f, y + 20f, 190f, 20f), "Tooltip Localization", FontHeading, Outside,
                FontStyle.Bold, TextAnchor.MiddleLeft);
            Text(new Rect(16f, y + 38f, 190f, 20f), "System mini", FontHeading, Outside,
                FontStyle.Bold, TextAnchor.MiddleLeft);

            // One-line advice under the greeting, slightly muted.
            Color muted = Outside;
            muted.a = 0.7f;
            Text(new Rect(16f, y + 68f, 160f, 44f),
                "Keep tooltips clear, so they\nread naturally in every\nlanguage.",
                FontBody, muted, FontStyle.Normal, TextAnchor.UpperLeft);
        }

        // The advice line in Japanese, Traditional Chinese and Korean: columns of
        // single glyphs, no frames. All columns share the given top edge.
        void DrawVerticalLanguages(float x, float top)
        {
            const float colW = 13f;
            const float lineH = 13f;
            const float blockGap = 3f;

            for (int i = 0; i < LangColumns.Length; i++)
            {
                Font f = _langFonts != null ? _langFonts[i] : null;

                // Without the font the glyphs would render as boxes, so the
                // language code is shown instead.
                string[] shown = f != null ? LangColumns[i] : new[] { LangCodes[i] };

                for (int j = 0; j < shown.Length; j++)
                {
                    // Reading order runs right to left.
                    float colX = x + (shown.Length - 1 - j) * colW;

                    for (int k = 0; k < shown[j].Length; k++)
                    {
                        char glyph = shown[j][k];
                        if (glyph == ' ') continue;

                        Rect cell = new Rect(colX, top + k * lineH, colW, lineH);

                        // The prolonged sound mark is a horizontal dash in
                        // horizontal text, so it is turned upright here.
                        Matrix4x4 saved = GUI.matrix;
                        if (glyph == ProlongedMark) GUIUtility.RotateAroundPivot(90f, cell.center);
                        Text(cell, glyph.ToString(), FontBody, Outside,
                            FontStyle.Normal, TextAnchor.MiddleCenter, f);
                        GUI.matrix = saved;
                    }
                }

                x += shown.Length * colW + blockGap;
            }
        }

        // ---------------- drawing helpers ----------------

        // Handles ignore GUI.color, so the content fade is applied here.
        static void DrawPoly(Color col, params Vector3[] pts)
        {
            col.a *= GUI.color.a;

            Color prev = Handles.color;
            Handles.color = col;
            Handles.DrawAAConvexPolygon(pts);
            Handles.color = prev;
        }

        // Filled disc approximated by a regular polygon; 24 sides is smooth at
        // this radius and it goes through DrawPoly, so the fade applies too.
        static void DrawDisc(Vector2 center, float radius, Color color)
        {
            const int Sides = 24;
            var pts = new Vector3[Sides];
            for (int i = 0; i < Sides; i++)
            {
                float a = i * Mathf.PI * 2f / Sides;
                pts[i] = new Vector3(center.x + Mathf.Cos(a) * radius,
                                     center.y + Mathf.Sin(a) * radius, 0f);
            }
            DrawPoly(color, pts);
        }

        static void Fill(Rect r, Color color)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
        }

        void Text(Rect r, string text, int size, Color color, FontStyle weight = FontStyle.Normal,
            TextAnchor align = TextAnchor.MiddleCenter, Font face = null)
        {
            _label.alignment = align;
            _label.fontSize = size;
            _label.fontStyle = weight;
            _label.font = face != null ? face : _defaultFont;
            _label.normal.textColor = color;
            // GUI.Label still reads the hover state of its GUIStyle. EditorStyles.label
            // ships with a different hover colour, so pin hover to normal to keep
            // static labels static.
            _label.hover.textColor = color;
            GUI.Label(r, text, _label);
        }

        // ---------------- lazy setup ----------------

        void EnsureStyles()
        {
            if (_label != null) return;

            _label = new GUIStyle(EditorStyles.label) { wordWrap = false };
            _defaultFont = _label.font;
        }

        void EnsureFonts()
        {
            // AssetDatabase returns nothing during a compile / import pass; retry
            // on a later repaint instead of latching an empty result.
            if (_fontsTried || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            _fontsTried = true;

            _langFonts = new Font[LangFontNames.Length];
            if (!AssetDatabase.IsValidFolder(FontsFolder)) return;

            // One folder scan: match each font by its name in the filename.
            string[] guids = AssetDatabase.FindAssets("t:Font", new[] { FontsFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                for (int j = 0; j < LangFontNames.Length; j++)
                {
                    if (_langFonts[j] != null) continue;
                    if (name.IndexOf(LangFontNames[j], System.StringComparison.OrdinalIgnoreCase) >= 0)
                        _langFonts[j] = AssetDatabase.LoadAssetAtPath<Font>(path);
                }
            }
        }
    }
}
#endif