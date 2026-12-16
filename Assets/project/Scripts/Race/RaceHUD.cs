using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace ObstacleRace
{
    /// <summary>
    /// Bright cartoon game-show UI, built at runtime (uGUI, 1920x1080 reference, no extra assets):
    /// rounded panels (9-slice sprites generated in code), chunky outlined type, animated countdown,
    /// round / qualification pills, dynamic standings sized to the roster with place badges and OUT marks, pop-up banners
    /// (eliminated / qualified / winner), coloured name tags, results screen with sunburst and cards.
    /// Keys: H = hide/show HUD (clean recording), N = name tags, R = restart episode, Enter = next round.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        public string raceTitle = "OBSTACLE RACE";
        public bool showNameTags = true;
        public Camera worldCamera;

        static readonly Color Ink = new Color(0.12f, 0.05f, 0.25f);
        static readonly Color Pink = new Color(1f, 0.25f, 0.6f);
        static readonly Color Purple = new Color(0.42f, 0.2f, 0.85f);
        static readonly Color Yellow = new Color(1f, 0.85f, 0.15f);
        static readonly Color Green = new Color(0.25f, 0.85f, 0.35f);
        static readonly Color Red = new Color(1f, 0.25f, 0.25f);
        static readonly Color Orange = new Color(1f, 0.55f, 0.1f);
        static readonly Color Cyan = new Color(0.2f, 0.8f, 1f);
        static readonly Color Gold = new Color(1f, 0.8f, 0.2f), Silver = new Color(0.82f, 0.85f, 0.9f), Bronze = new Color(0.85f, 0.52f, 0.25f);

        RaceManager manager;
        Font font;
        Sprite rounded, circle, rays;
        RectTransform canvasRect;
        CanvasGroup hudGroup;
        bool hudVisible = true;

        // intro
        GameObject introRoot;
        RectTransform introTitle;
        // top bar
        Text roundText, timerText, qualifyText, episodeText;
        GameObject topBar;
        // countdown
        RectTransform countdownRoot;
        Image countdownBurst;
        Text countdownText;
        float countdownShownAt = -10f;
        // standings
        GameObject standingsPanel;
        readonly List<Row> rows = new List<Row>();
        readonly List<Racer> standings = new List<Racer>();
        // banner
        RectTransform bannerRoot;
        Image bannerBg;
        Text bannerText;
        float bannerShownAt = -10f;
        readonly Queue<KeyValuePair<string, Color>> bannerQueue = new Queue<KeyValuePair<string, Color>>();
        // feed
        readonly List<Image> feedChips = new List<Image>();
        readonly List<float> feedTimes = new List<float>();
        RectTransform feedRoot;
        // tags
        readonly Dictionary<Racer, RectTransform> nameTags = new Dictionary<Racer, RectTransform>();
        // hint
        Text hintText;
        float hintHideAt = float.MaxValue;
        // results
        GameObject resultsRoot;
        RectTransform raysRect;
        Text resultsTitle, resultsWinner, autoText;
        RectTransform resultsCards;
        Text continueLabel;
        GameObject continueButton;
        float resultsShownAt;

        class Row
        {
            public Image bg, badge, swatch, chip;
            public Text place, name, status;
        }

        void Start()
        {
            manager = RaceManager.Instance;
            if (worldCamera == null) worldCamera = Camera.main;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 32);
            CreateSprites();
            BuildUI();
            if (manager != null)
            {
                manager.CountdownTick += OnCountdown;
                manager.RaceStarted += OnRaceStarted;
                manager.RacerFinished += OnRacerFinished;
                manager.RacerKnocked += OnRacerKnocked;
                manager.RacerEliminated += OnRacerEliminated;
                manager.ResultsShown += OnResultsShown;
            }
        }

        void OnDestroy()
        {
            if (manager == null) return;
            manager.CountdownTick -= OnCountdown;
            manager.RaceStarted -= OnRaceStarted;
            manager.RacerFinished -= OnRacerFinished;
            manager.RacerKnocked -= OnRacerKnocked;
            manager.RacerEliminated -= OnRacerEliminated;
            manager.ResultsShown -= OnResultsShown;
        }

        // ------------------------------------------------------------------ sprites

        void CreateSprites()
        {
            rounded = MakeRounded(64, 26);
            circle = MakeRounded(64, 32);
            const int n = 256;
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HUD_Rays" };
            Color[] px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x - n * 0.5f + 0.5f, dy = y - n * 0.5f + 0.5f;
                float a = Mathf.Atan2(dy, dx) * 8f / Mathf.PI; // 16 rays
                float ray = Mathf.Clamp01((Mathf.Abs(a - Mathf.Round(a)) - 0.22f) * 8f);
                float fade = 1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / (n * 0.5f));
                px[y * n + x] = new Color(1f, 1f, 1f, ray * fade);
            }
            t.SetPixels(px);
            t.Apply();
            rays = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }

        static Sprite MakeRounded(int size, int radius)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HUD_Rounded" };
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d + 0.5f));
            }
            t.SetPixels(px);
            t.Apply();
            float b = Mathf.Min(radius, size / 2 - 1);
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        // ------------------------------------------------------------------ helpers

        static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform r = go.GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = anchor;
            r.anchorMax = anchor;
            r.pivot = pivot;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        static RectTransform Stretch(string name, Transform parent, float inset = 0f)
        {
            RectTransform r = Rect(name, parent, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(inset, inset);
            r.offsetMax = new Vector2(-inset, -inset);
            return r;
        }

        Image Panel(string name, Transform parent, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Sprite sprite = null)
        {
            RectTransform r = Rect(name, parent, anchor, pivot, pos, size);
            Image img = r.gameObject.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : rounded;
            img.type = sprite == rays ? Image.Type.Simple : Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        Text Label(string name, Transform parent, string text, int size, Color color, TextAnchor align, float outline = 3f)
        {
            RectTransform r = Stretch(name, parent);
            Text t = r.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.color = color;
            t.alignment = align;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            if (outline > 0f)
            {
                Outline o = r.gameObject.AddComponent<Outline>();
                o.effectColor = Ink;
                o.effectDistance = new Vector2(outline, -outline);
                Shadow s = r.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(0f, 0f, 0f, 0.45f);
                s.effectDistance = new Vector2(0f, -outline * 2f);
            }
            return t;
        }

        Text Pill(string name, Transform parent, Color bg, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, int fontSize, Color textColor)
        {
            Image img = Panel(name, parent, bg, anchor, pivot, pos, size);
            return Label("Text", img.rectTransform, "", fontSize, textColor, TextAnchor.MiddleCenter);
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
        static string FormatTime(float t) => $"{(int)(t / 60f):00}:{t % 60f:00.00}";
        static float EaseOutBack(float x)
        {
            x = Mathf.Clamp01(x);
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }

        // ------------------------------------------------------------------ construction

        void BuildUI()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                GameObject es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
                es.AddComponent<InputSystemUIInputModule>();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }

            GameObject canvasGo = new GameObject("RaceUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasRect = canvasGo.GetComponent<RectTransform>();

            RectTransform hud = Stretch("HUD", canvasRect);
            hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            hudGroup.blocksRaycasts = false;
            hudGroup.interactable = false;

            // name tags (under everything else)
            RectTransform tags = Stretch("NameTags", hud);
            if (manager != null)
            {
                foreach (Racer racer in manager.racers)
                {
                    if (racer == null) continue;
                    Text t = Pill("Tag_" + racer.displayName, tags, racer.color, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(30f + racer.displayName.Length * 17f, 40f), 24, Color.white);
                    t.text = racer.displayName;
                    nameTags[racer] = (RectTransform)t.transform.parent;
                }
            }

            // top bar: round, timer, qualification counter, episode clock
            topBar = Stretch("TopBar", hud).gameObject;
            roundText = Pill("Round", topBar.transform, Pink, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(560f, 62f), 34, Color.white);
            timerText = Pill("Timer", topBar.transform, Ink, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -88f), new Vector2(260f, 70f), 46, Yellow);
            qualifyText = Pill("Qualify", topBar.transform, Green, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -18f), new Vector2(330f, 62f), 30, Color.white);
            episodeText = Pill("Episode", topBar.transform, new Color(0f, 0f, 0f, 0.45f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -90f), new Vector2(330f, 46f), 22, Color.white);

            BuildStandings(hud);

            // banner
            Image banner = Panel("Banner", hud, Red, new Vector2(0.5f, 0.72f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 120f));
            bannerRoot = banner.rectTransform;
            bannerBg = banner;
            bannerText = Label("Text", bannerRoot, "", 62, Color.white, TextAnchor.MiddleCenter, 4f);
            bannerRoot.gameObject.SetActive(false);

            // feed (bottom right)
            feedRoot = Rect("Feed", hud, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 70f), new Vector2(520f, 260f));

            // countdown
            countdownRoot = Rect("Countdown", hud, new Vector2(0.5f, 0.55f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 520f));
            countdownBurst = Panel("Burst", countdownRoot, Red, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(380f, 380f), circle);
            Panel("Rays", countdownRoot, new Color(1f, 1f, 1f, 0.35f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620f, 620f), rays).transform.SetAsFirstSibling();
            countdownText = Label("Number", countdownRoot, "", 260, Color.white, TextAnchor.MiddleCenter, 8f);
            countdownRoot.gameObject.SetActive(false);

            // intro
            introRoot = Stretch("Intro", hud).gameObject;
            Image introPanel = Panel("TitlePanel", introRoot.transform, Purple, new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1300f, 190f));
            introTitle = introPanel.rectTransform;
            Label("Title", introTitle, raceTitle, 128, Yellow, TextAnchor.MiddleCenter, 7f);
            Text sub = Pill("Sub", introRoot.transform, Pink, new Vector2(0.5f, 0.78f), new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(980f, 70f), 36, Color.white);
            sub.text = manager != null ? RoundLine() : "";
            if (manager != null)
            {
                int i = 0;
                int perRow = 4;
                foreach (Racer r in manager.racers)
                {
                    if (r == null) continue;
                    int row = i / perRow, col = i % perRow;
                    int inRow = Mathf.Min(perRow, manager.racers.Count - row * perRow);
                    float x = (col - (inRow - 1) * 0.5f) * 300f;
                    Text chip = Pill("Racer_" + r.displayName, introRoot.transform, r.color, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 20f - row * 90f), new Vector2(270f, 72f), 36, Color.white);
                    chip.text = r.displayName;
                    i++;
                }
            }
            Text skip = Label("Skip", Rect("SkipRoot", introRoot.transform, new Vector2(0.5f, 0.12f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800f, 50f)), "SPACE — skip intro", 28, Color.white, TextAnchor.MiddleCenter, 2f);
            skip.color = new Color(1f, 1f, 1f, 0.85f);

            // hint
            hintText = Label("Hint", Rect("HintRoot", hud, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(1400f, 40f)),
                "C camera auto/manual · 1-3 follow · 4-8 shots · H hide HUD · N name tags · R restart episode", 22, Color.white, TextAnchor.MiddleCenter, 2f);

            BuildResults();
        }

        void BuildStandings(RectTransform hud)
        {
            int count = manager != null ? Mathf.Max(3, manager.racers.Count) : 3;
            const float rowH = 54f;
            Image panel = Panel("Standings", hud, new Color(0.16f, 0.1f, 0.38f, 0.82f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -20f), new Vector2(440f, 76f + rowH * count));
            standingsPanel = panel.gameObject;
            Text header = Pill("Header", panel.rectTransform, Yellow, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -4f), new Vector2(260f, 50f), 30, Ink);
            header.text = "STANDINGS";
            header.GetComponent<Outline>().effectColor = new Color(1f, 1f, 1f, 0.6f);
            for (int i = 0; i < count; i++)
            {
                Row row = new Row();
                float y = -44f - rowH * i;
                row.bg = Panel("Row" + i, panel.rectTransform, new Color(1f, 1f, 1f, 0.12f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, y), new Vector2(416f, rowH - 6f));
                RectTransform rr = row.bg.rectTransform;
                row.badge = Panel("Badge", rr, Color.white, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(42f, 42f), circle);
                row.place = Label("Place", row.badge.rectTransform, (i + 1).ToString(), 26, Ink, TextAnchor.MiddleCenter, 0f);
                row.swatch = Panel("Swatch", rr, Color.white, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(54f, 0f), new Vector2(18f, 34f));
                RectTransform nameRoot = Rect("NameRoot", rr, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(82f, 0f), new Vector2(200f, 44f));
                row.name = Label("Name", nameRoot, "", 30, Color.white, TextAnchor.MiddleLeft, 2f);
                row.chip = Panel("Chip", rr, Green, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(128f, 38f));
                row.status = Label("Status", row.chip.rectTransform, "", 22, Color.white, TextAnchor.MiddleCenter, 2f);
                rows.Add(row);
            }
        }

        void BuildResults()
        {
            resultsRoot = Stretch("Results", canvasRect).gameObject;
            Image dim = resultsRoot.AddComponent<Image>();
            dim.color = new Color(0.1f, 0.04f, 0.25f, 0.6f);
            Image r = Panel("Rays", resultsRoot.transform, new Color(1f, 0.9f, 0.4f, 0.45f), new Vector2(0.5f, 0.8f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 1500f), rays);
            raysRect = r.rectTransform;
            Image titlePanel = Panel("TitlePanel", resultsRoot.transform, Pink, new Vector2(0.5f, 0.86f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 130f));
            resultsTitle = Label("Title", titlePanel.rectTransform, "", 84, Yellow, TextAnchor.MiddleCenter, 6f);
            resultsWinner = Label("Winner", Rect("WinnerRoot", resultsRoot.transform, new Vector2(0.5f, 0.74f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400f, 110f)), "", 76, Color.white, TextAnchor.MiddleCenter, 6f);
            resultsCards = Rect("Cards", resultsRoot.transform, new Vector2(0.5f, 0.66f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1000f, 560f));
            autoText = Label("Auto", Rect("AutoRoot", resultsRoot.transform, new Vector2(0.5f, 0.05f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 40f)), "", 26, Color.white, TextAnchor.MiddleCenter, 2f);

            continueButton = MakeButton("Continue", "NEXT ROUND", Green, new Vector2(-190f, 0f), out continueLabel, () => { if (manager != null) manager.Continue(); });
            MakeButton("Restart", "RESTART", Orange, new Vector2(190f, 0f), out _, () => { if (manager != null) manager.Restart(); });
            resultsRoot.SetActive(false);
        }

        GameObject MakeButton(string name, string text, Color color, Vector2 offset, out Text label, UnityEngine.Events.UnityAction action)
        {
            Image img = Panel(name, resultsRoot.transform, color, new Vector2(0.5f, 0.12f), new Vector2(0.5f, 0.5f), offset, new Vector2(340f, 92f));
            img.raycastTarget = true;
            Button b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(action);
            label = Label("Text", img.rectTransform, text, 40, Color.white, TextAnchor.MiddleCenter, 4f);
            return img.gameObject;
        }

        string RoundLine()
        {
            if (manager == null) return "";
            string round = manager.RoundCount > 1 ? $"ROUND {manager.RoundNumber}/{manager.RoundCount} · {manager.RoundName}" : manager.RoundName;
            string rule = manager.IsFinalRound ? "FIRST ACROSS THE LINE WINS!" : $"TOP {manager.QualifyTarget} GO THROUGH";
            return round + "  ·  " + rule;
        }

        // ------------------------------------------------------------------ events

        void OnCountdown(int value)
        {
            countdownShownAt = Time.time;
            countdownRoot.gameObject.SetActive(true);
            countdownText.text = value > 0 ? value.ToString() : "GO!";
            countdownBurst.color = value == 3 ? Red : value == 2 ? Orange : value == 1 ? Yellow : Green;
        }

        void OnRaceStarted()
        {
            hintHideAt = Time.time + 8f;
        }

        void OnRacerFinished(Racer racer, int place)
        {
            if (manager == null) return;
            if (place == 1 && manager.IsFinalRound) ShowBanner(racer.displayName + " WINS!", Gold);
            else if (manager.IsQualified(racer)) ShowBanner(racer.displayName + " QUALIFIED!", Green);
            else ShowBanner(racer.displayName + " FINISHED", Cyan);
            PushFeed($"#{place} {racer.displayName}  {FormatTime(racer.FinishTime)}", racer.color);
        }

        void OnRacerKnocked(Racer racer)
        {
            string[] words = { "BONKED!", "WIPEOUT!", "OOF!", "SPLAT!", "BOOM!" };
            PushFeed(racer.displayName + " " + words[Random.Range(0, words.Length)], racer.color);
        }

        void OnRacerEliminated(Racer racer)
        {
            ShowBanner(racer.displayName + " ELIMINATED!", Red);
            PushFeed(racer.displayName + " SPLASHED OUT", Red);
        }

        void ShowBanner(string text, Color color)
        {
            bannerQueue.Enqueue(new KeyValuePair<string, Color>(text, color));
        }

        void PushFeed(string line, Color color)
        {
            Text t = Pill("Feed", feedRoot, new Color(color.r * 0.8f, color.g * 0.8f, color.b * 0.8f, 0.92f), new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(30f + line.Length * 15f, 46f), 24, Color.white);
            t.text = line;
            feedChips.Add((Image)t.transform.parent.GetComponent<Image>());
            feedTimes.Add(Time.unscaledTime);
            while (feedChips.Count > 4)
            {
                Destroy(feedChips[0].gameObject);
                feedChips.RemoveAt(0);
                feedTimes.RemoveAt(0);
            }
        }

        void OnResultsShown()
        {
            resultsShownAt = Time.unscaledTime;
            resultsRoot.SetActive(true);
            foreach (Transform c in resultsCards) Destroy(c.gameObject);

            Racer champion = manager.Champion;
            bool next = manager.HasNextRound;
            if (next)
            {
                resultsTitle.text = $"ROUND {manager.RoundNumber} RESULTS";
                Racer first = manager.Winner;
                resultsWinner.text = first != null ? $"<color=#{Hex(first.color)}>{first.displayName}</color> TOPS THE ROUND!" : "";
            }
            else if (champion != null)
            {
                resultsTitle.text = manager.RoundCount > 1 ? "CHAMPION!" : "WINNER!";
                resultsWinner.text = $"<size=110><color=#{Hex(champion.color)}>{champion.displayName}</color></size>";
            }
            else if (manager.IsFinalRound)
            {
                resultsTitle.text = "NOBODY MADE IT!";
                resultsWinner.text = "EVERYONE TOOK A SWIM";
            }
            else
            {
                // non-final round that ended before enough racers qualified: no champion is crowned
                resultsTitle.text = "ROUND ENDED EARLY";
                resultsWinner.text = manager.QualifiedCount > 0 ? "NOT ENOUGH QUALIFIED TO CONTINUE" : "NOBODY QUALIFIED";
            }
            continueLabel.text = next ? "NEXT ROUND" : "NEW EPISODE";

            manager.GetStandings(standings);
            int total = standings.Count;
            int columns = total <= 8 ? 1 : total <= 16 ? 2 : 3;
            int rows = Mathf.Max(1, Mathf.CeilToInt(total / (float)columns));
            const float maxHeight = 540f;
            const float gapY = 6f;
            float cardHeight = Mathf.Min(62f, (maxHeight - gapY * (rows - 1)) / rows);
            float cardWidth = columns == 1 ? 940f : columns == 2 ? 920f : 600f;
            float gapX = columns == 2 ? 20f : 18f;
            float totalWidth = columns * cardWidth + (columns - 1) * gapX;
            resultsCards.sizeDelta = new Vector2(Mathf.Max(1000f, totalWidth), maxHeight);
            float layoutScale = Mathf.Clamp(Mathf.Min(cardWidth / 940f, cardHeight / 62f), 0.35f, 1f);

            for (int i = 0; i < total; i++)
            {
                Racer r = standings[i];
                bool qualified = manager.IsQualified(r);
                bool isChamp = r == champion;
                int column = i / rows;
                int row = i % rows;
                float x = -totalWidth * 0.5f + cardWidth * 0.5f + column * (cardWidth + gapX);
                float y = -row * (cardHeight + gapY);
                Image card = Panel("Card" + i, resultsCards, isChamp ? Gold : new Color(1f, 1f, 1f, 0.92f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(cardWidth, cardHeight));
                Color badgeColor = r.HasFinished ? (r.Place == 1 ? Gold : r.Place == 2 ? Silver : r.Place == 3 ? Bronze : Cyan) : new Color(0.6f, 0.6f, 0.65f);
                Image badge = Panel("Badge", card.rectTransform, badgeColor, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f * layoutScale, 0f), new Vector2(50f * layoutScale, 50f * layoutScale), circle);
                Label("Place", badge.rectTransform, r.HasFinished ? r.Place.ToString() : "–", Mathf.Max(8, Mathf.RoundToInt(30f * layoutScale)), Ink, TextAnchor.MiddleCenter, 0f);
                Panel("Swatch", card.rectTransform, r.color, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(70f * layoutScale, 0f), new Vector2(22f * layoutScale, 46f * layoutScale));
                Label("Name", Rect("NameRoot", card.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(104f * layoutScale, 0f), new Vector2(300f * layoutScale, 50f * layoutScale)), r.displayName, Mathf.Max(8, Mathf.RoundToInt(36f * layoutScale)), Ink, TextAnchor.MiddleLeft, 0f);
                string time = r.HasFinished ? FormatTime(r.FinishTime) : r.IsEliminated ? "SPLASH" : "DNF";
                Label("Time", Rect("TimeRoot", card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(60f * layoutScale, 0f), new Vector2(220f * layoutScale, 50f * layoutScale)), time, Mathf.Max(8, Mathf.RoundToInt(30f * layoutScale)), Ink, TextAnchor.MiddleCenter, 0f);
                string tag;
                Color tagColor;
                if (isChamp) { tag = "CHAMPION"; tagColor = Pink; }
                else if (next && qualified) { tag = "QUALIFIED"; tagColor = Green; }
                else if (r.IsEliminated) { tag = "ELIMINATED"; tagColor = Red; }
                else if (r.HasFinished) { tag = "FINISHED"; tagColor = Cyan; }
                else { tag = "DNF"; tagColor = Orange; }
                Text chip = Pill("Tag", card.rectTransform, tagColor, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f * layoutScale, 0f), new Vector2(230f * layoutScale, 48f * layoutScale), Mathf.Max(8, Mathf.RoundToInt(28f * layoutScale)), Color.white);
                chip.text = tag;
            }
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (manager == null) manager = RaceManager.Instance;
            if (manager == null) return;
            if (RaceInput.GetKeyDown(KeyCode.H)) hudVisible = !hudVisible;
            if (RaceInput.GetKeyDown(KeyCode.N)) showNameTags = !showNameTags;
            hudGroup.alpha = hudVisible ? 1f : 0f;

            RaceManager.RaceState state = manager.State;
            bool intro = state == RaceManager.RaceState.Intro;
            bool results = state == RaceManager.RaceState.Results;

            introRoot.SetActive(intro);
            if (intro) introTitle.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 3f) * 0.03f);

            topBar.SetActive(!intro && !results);
            roundText.text = manager.RoundCount > 1 ? $"ROUND {manager.RoundNumber}/{manager.RoundCount} · {manager.RoundName}" : manager.RoundName;
            timerText.text = FormatTime(manager.RaceTime);
            int fin = manager.FinishOrder.Count;
            qualifyText.text = manager.IsFinalRound ? $"OUT: {manager.EliminatedOrder.Count}   LEFT: {manager.ActiveCount()}" : $"QUALIFIED {Mathf.Min(fin, manager.QualifyTarget)}/{manager.QualifyTarget}";
            episodeText.text = "EPISODE " + FormatTime(Tournament.EpisodeTime(Time.realtimeSinceStartup)).Substring(0, 5);

            UpdateCountdown();
            UpdateBanner();
            UpdateStandings(!intro && !results);
            UpdateFeed();
            UpdateNameTags(!results);

            hintText.gameObject.SetActive(Time.time < hintHideAt || intro);
            if (results) UpdateResults();
        }

        void UpdateCountdown()
        {
            float age = Time.time - countdownShownAt;
            bool show = age < 1f;
            if (countdownRoot.gameObject.activeSelf != show) countdownRoot.gameObject.SetActive(show);
            if (!show) return;
            float pop = EaseOutBack(age * 3f);
            countdownRoot.localScale = Vector3.one * Mathf.Lerp(1.9f, 1f, pop) * (age > 0.75f ? Mathf.Lerp(1f, 1.4f, (age - 0.75f) * 4f) : 1f);
            countdownRoot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(age * 18f) * 10f * (1f - Mathf.Clamp01(age * 2f)));
            float a = age > 0.75f ? 1f - (age - 0.75f) * 4f : 1f;
            Color c = countdownText.color;
            countdownText.color = new Color(c.r, c.g, c.b, a);
            Color b = countdownBurst.color;
            countdownBurst.color = new Color(b.r, b.g, b.b, a);
        }

        void UpdateBanner()
        {
            float age = Time.unscaledTime - bannerShownAt;
            if (age > 2.2f && bannerQueue.Count > 0)
            {
                KeyValuePair<string, Color> next = bannerQueue.Dequeue();
                bannerText.text = next.Key;
                bannerBg.color = next.Value;
                bannerRoot.sizeDelta = new Vector2(Mathf.Max(600f, next.Key.Length * 40f + 120f), 120f);
                bannerShownAt = Time.unscaledTime;
                age = 0f;
            }
            bool show = age < 2.2f && manager.State != RaceManager.RaceState.Results;
            if (bannerRoot.gameObject.activeSelf != show) bannerRoot.gameObject.SetActive(show);
            if (!show) return;
            float s = age < 1.9f ? EaseOutBack(age * 4f) : Mathf.Lerp(1f, 0f, (age - 1.9f) / 0.3f);
            bannerRoot.localScale = new Vector3(s, s, 1f);
            bannerRoot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(age * 4f) * 2f);
        }

        void UpdateStandings(bool show)
        {
            if (standingsPanel.activeSelf != show) standingsPanel.SetActive(show);
            if (!show) return;
            manager.GetStandings(standings);
            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                bool has = i < standings.Count;
                if (row.bg.gameObject.activeSelf != has) row.bg.gameObject.SetActive(has);
                if (!has) continue;
                Racer r = standings[i];
                bool outR = r.IsEliminated;
                row.badge.color = outR ? new Color(0.5f, 0.5f, 0.55f) : i == 0 ? Gold : i == 1 ? Silver : i == 2 ? Bronze : Color.white;
                row.place.text = outR ? "X" : (i + 1).ToString();
                row.swatch.color = r.color;
                row.name.text = r.displayName;
                row.name.color = outR ? new Color(1f, 1f, 1f, 0.45f) : Color.white;
                row.bg.color = r.IsCelebrating ? new Color(1f, 0.85f, 0.2f, 0.35f) : outR ? new Color(0f, 0f, 0f, 0.25f) : new Color(1f, 1f, 1f, 0.12f);

                string status;
                Color chip;
                if (outR) { status = "OUT"; chip = Red; }
                else if (r.HasFinished) { status = manager.IsQualified(r) && !manager.IsFinalRound ? "Q " + FormatTime(r.FinishTime).Substring(0, 5) : FormatTime(r.FinishTime); chip = Green; }
                else if (r.IsDown) { status = "DOWN!"; chip = Orange; }
                else if (r.IsWaiting) { status = "WAIT"; chip = Cyan; }
                else { status = Mathf.RoundToInt(r.Progress * 100f) + "%"; chip = Purple; }
                row.status.text = status;
                row.chip.color = chip;
            }
        }

        void UpdateFeed()
        {
            float y = 0f;
            for (int i = feedChips.Count - 1; i >= 0; i--)
            {
                float age = Time.unscaledTime - feedTimes[i];
                if (age > 5f)
                {
                    Destroy(feedChips[i].gameObject);
                    feedChips.RemoveAt(i);
                    feedTimes.RemoveAt(i);
                    continue;
                }
                RectTransform rt = feedChips[i].rectTransform;
                float slide = 1f - EaseOutBack(age * 3f);
                rt.anchoredPosition = new Vector2(slide * 400f, y);
                y += 54f;
            }
        }

        void UpdateNameTags(bool allowed)
        {
            foreach (KeyValuePair<Racer, RectTransform> pair in nameTags)
            {
                Racer racer = pair.Key;
                RectTransform tag = pair.Value;
                bool visible = allowed && showNameTags && racer != null && worldCamera != null && !racer.IsEliminated && racer.gameObject.activeInHierarchy;
                Vector3 screen = Vector3.zero;
                if (visible)
                {
                    screen = worldCamera.WorldToScreenPoint(racer.transform.position + Vector3.up * 2.55f);
                    visible = screen.z > 0f && screen.z < 70f;
                }
                if (tag.gameObject.activeSelf != visible) tag.gameObject.SetActive(visible);
                if (!visible) continue;
                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out local);
                tag.anchoredPosition = local;
                float scale = Mathf.Clamp(14f / Mathf.Max(1f, screen.z), 0.55f, 1.1f);
                tag.localScale = Vector3.one * scale;
            }
        }

        void UpdateResults()
        {
            float age = Time.unscaledTime - resultsShownAt;
            raysRect.localRotation = Quaternion.Euler(0f, 0f, Time.unscaledTime * 12f);
            float pop = EaseOutBack(age * 2f);
            resultsWinner.transform.localScale = Vector3.one * (pop * (1f + Mathf.Sin(Time.unscaledTime * 4f) * 0.04f));
            for (int i = 0; i < resultsCards.childCount; i++)
            {
                float k = EaseOutBack((age - 0.3f - i * 0.08f) * 3f);
                resultsCards.GetChild(i).localScale = new Vector3(k, k, 1f);
            }
            if (manager.HasNextRound && manager.autoNextRoundDelay > 0f)
            {
                float left = manager.autoNextRoundDelay - (Time.realtimeSinceStartup - manager.ResultsRealtime);
                autoText.text = $"NEXT ROUND IN {Mathf.CeilToInt(Mathf.Max(0f, left))} · ENTER = NOW · R = RESTART";
            }
            else autoText.text = "ENTER = NEW EPISODE · R = RESTART";
        }
    }
}
