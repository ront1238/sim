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
    /// Builds the whole race UI at runtime (uGUI, 1920x1080 reference, scales to any 16:9 output):
    /// intro title, countdown, timer, live standings, name tags, event feed, winner banner, results screen.
    /// Keys: H = hide/show HUD (clean recording), N = name tags, R = restart.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        public string raceTitle = "OBSTACLE RACE";
        public bool showNameTags = true;
        public Camera worldCamera;

        RaceManager manager;
        Font font;
        RectTransform canvasRect;
        CanvasGroup hudGroup;
        Text titleText;
        Text subtitleText;
        Text timerText;
        Text countdownText;
        Text bannerText;
        Text hintText;
        Text feedText;
        GameObject standingsPanel;
        readonly List<Text> standingRows = new List<Text>();
        readonly List<Image> standingSwatches = new List<Image>();
        readonly Dictionary<Racer, Text> nameTags = new Dictionary<Racer, Text>();
        readonly List<Racer> standings = new List<Racer>();
        readonly List<string> feed = new List<string>();
        readonly List<float> feedTimes = new List<float>();
        GameObject resultsRoot;
        RectTransform resultsRows;
        Text resultsWinner;
        float countdownShownAt = -10f;
        float bannerShownAt = -10f;
        float hintHideAt = float.MaxValue;
        bool hudVisible = true;

        void Start()
        {
            manager = RaceManager.Instance;
            if (worldCamera == null) worldCamera = Camera.main;
            font = LoadFont();
            BuildUI();
            if (manager != null)
            {
                manager.CountdownTick += OnCountdown;
                manager.RaceStarted += OnRaceStarted;
                manager.RacerFinished += OnRacerFinished;
                manager.RacerKnocked += OnRacerKnocked;
                manager.ResultsShown += OnResultsShown;
            }
        }

        void OnDestroy()
        {
            if (manager != null)
            {
                manager.CountdownTick -= OnCountdown;
                manager.RaceStarted -= OnRaceStarted;
                manager.RacerFinished -= OnRacerFinished;
                manager.RacerKnocked -= OnRacerKnocked;
                manager.ResultsShown -= OnResultsShown;
            }
        }

        static Font LoadFont()
        {
            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (f == null) f = Font.CreateDynamicFontFromOSFont("Arial", 32);
            return f;
        }

        // ------------------------------------------------------------------ events

        void OnCountdown(int value)
        {
            countdownText.text = value > 0 ? value.ToString() : "GO!";
            countdownText.color = value > 0 ? Color.white : new Color(0.45f, 1f, 0.45f);
            countdownShownAt = Time.time;
        }

        void OnRaceStarted()
        {
            hintHideAt = Time.time + 8f;
        }

        void OnRacerFinished(Racer racer, int place)
        {
            if (place == 1)
            {
                bannerText.text = racer.displayName + " WINS!";
                bannerText.color = racer.color;
                bannerShownAt = Time.unscaledTime;
            }
            PushFeed(Colored(racer) + " finished " + Ordinal(place) + "  " + FormatTime(racer.FinishTime));
        }

        void OnRacerKnocked(Racer racer)
        {
            string[] lines = { " got smashed!", " is down!", " takes a hit!", " goes flying!" };
            PushFeed(Colored(racer) + lines[Random.Range(0, lines.Length)]);
        }

        void OnResultsShown()
        {
            BuildResults();
            resultsRoot.SetActive(true);
        }

        // ------------------------------------------------------------------ frame update

        void Update()
        {
            if (RaceInput.GetKeyDown(KeyCode.H)) hudVisible = !hudVisible;
            if (RaceInput.GetKeyDown(KeyCode.N)) showNameTags = !showNameTags;
            hudGroup.alpha = hudVisible ? 1f : 0f;
            if (manager == null) return;

            RaceManager.RaceState state = manager.State;
            bool intro = state == RaceManager.RaceState.Intro;
            titleText.gameObject.SetActive(intro);
            subtitleText.gameObject.SetActive(intro);
            timerText.text = FormatTime(manager.RaceTime);

            float hintAlpha = Mathf.Clamp01((hintHideAt + 1f - Time.time));
            hintText.color = new Color(1f, 1f, 1f, 0.85f * hintAlpha);

            UpdateCountdown();
            UpdateBanner();
            UpdateStandings();
            UpdateFeed();
            UpdateNameTags();
        }

        void UpdateCountdown()
        {
            float age = Time.time - countdownShownAt;
            bool visible = age < 1f;
            countdownText.gameObject.SetActive(visible);
            if (!visible) return;
            float pop = 1f + 0.6f * Mathf.Exp(-8f * age);
            countdownText.rectTransform.localScale = Vector3.one * pop;
            Color c = countdownText.color;
            c.a = Mathf.Clamp01((1f - age) * 3f);
            countdownText.color = c;
        }

        void UpdateBanner()
        {
            float age = Time.unscaledTime - bannerShownAt;
            bool visible = age < 4f && manager.State != RaceManager.RaceState.Results;
            bannerText.gameObject.SetActive(visible);
            if (!visible) return;
            float pop = 1f + 0.4f * Mathf.Exp(-6f * age);
            bannerText.rectTransform.localScale = Vector3.one * pop;
        }

        void UpdateStandings()
        {
            manager.GetStandings(standings);
            bool show = manager.State != RaceManager.RaceState.Intro;
            standingsPanel.SetActive(show);
            if (!show) return;
            for (int i = 0; i < standingRows.Count; i++)
            {
                bool used = i < standings.Count;
                standingRows[i].gameObject.SetActive(used);
                standingSwatches[i].gameObject.SetActive(used);
                if (!used) continue;
                Racer r = standings[i];
                string status = "";
                if (r.HasFinished) status = "  " + FormatTime(r.FinishTime);
                else if (r.State == Racer.RacerState.Knocked) status = "  DOWN!";
                else if (r.State == Racer.RacerState.Respawning) status = "  RESPAWN";
                else if (r.IsWaiting) status = "  waiting";
                standingRows[i].text = (i + 1) + ".  " + r.displayName + status;
                standingSwatches[i].color = r.color;
            }
        }

        void UpdateFeed()
        {
            for (int i = feed.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime - feedTimes[i] > 4f)
                {
                    feed.RemoveAt(i);
                    feedTimes.RemoveAt(i);
                }
            }
            feedText.text = string.Join("\n", feed);
        }

        void UpdateNameTags()
        {
            foreach (KeyValuePair<Racer, Text> pair in nameTags)
            {
                Racer racer = pair.Key;
                Text tag = pair.Value;
                if (racer == null || worldCamera == null || !showNameTags || manager.State == RaceManager.RaceState.Results)
                {
                    tag.gameObject.SetActive(false);
                    continue;
                }
                Vector3 screen = worldCamera.WorldToScreenPoint(racer.transform.position + Vector3.up * 2.25f);
                bool onScreen = screen.z > 0.5f && screen.z < 60f;
                tag.gameObject.SetActive(onScreen);
                if (!onScreen) continue;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);
                tag.rectTransform.anchoredPosition = local;
                float scale = Mathf.Clamp(14f / screen.z, 0.55f, 1.2f);
                tag.rectTransform.localScale = Vector3.one * scale;
            }
        }

        void PushFeed(string line)
        {
            feed.Add(line);
            feedTimes.Add(Time.unscaledTime);
            while (feed.Count > 4)
            {
                feed.RemoveAt(0);
                feedTimes.RemoveAt(0);
            }
        }

        // ------------------------------------------------------------------ construction

        void BuildUI()
        {
            EnsureEventSystem();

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

            RectTransform hud = CreateRect("HUD", canvasRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            hudGroup.blocksRaycasts = false;
            hudGroup.interactable = false;

            // name tags first so they render under the rest
            RectTransform tags = CreateRect("NameTags", hud, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            if (manager != null)
            {
                foreach (Racer racer in manager.racers)
                {
                    if (racer == null) continue;
                    Text tag = CreateText("Tag_" + racer.displayName, tags, racer.displayName, 30, racer.color, TextAnchor.MiddleCenter,
                        new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(300f, 44f));
                    tag.fontStyle = FontStyle.Bold;
                    nameTags[racer] = tag;
                }
            }

            titleText = CreateText("Title", hud, raceTitle, 120, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(1600f, 160f));
            titleText.fontStyle = FontStyle.Bold;
            subtitleText = CreateText("Subtitle", hud, BuildVersusLine() + "\n<size=26>SPACE - skip intro</size>", 44, new Color(1f, 0.92f, 0.5f), TextAnchor.UpperCenter,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -280f), new Vector2(1600f, 140f));

            Image timerBg = CreateImage("TimerBg", hud, new Color(0f, 0f, 0f, 0.45f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(300f, 76f));
            timerText = CreateText("Timer", timerBg.rectTransform, "00:00.00", 50, Color.white, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            timerText.fontStyle = FontStyle.Bold;

            Image panel = CreateImage("Standings", hud, new Color(0f, 0f, 0f, 0.45f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(430f, 64f + 52f * 3f));
            standingsPanel = panel.gameObject;
            CreateText("Header", panel.rectTransform, "STANDINGS", 28, new Color(1f, 0.85f, 0.3f), TextAnchor.MiddleLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(20f, -8f), new Vector2(-40f, 44f));
            int rows = manager != null ? Mathf.Max(3, manager.racers.Count) : 3;
            panel.rectTransform.sizeDelta = new Vector2(430f, 64f + 52f * rows);
            for (int i = 0; i < rows; i++)
            {
                float y = -58f - 52f * i;
                Image swatch = CreateImage("Swatch" + i, panel.rectTransform, Color.white,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, y - 10f), new Vector2(14f, 30f));
                Text row = CreateText("Row" + i, panel.rectTransform, "", 32, Color.white, TextAnchor.MiddleLeft,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(46f, y), new Vector2(-60f, 50f));
                standingSwatches.Add(swatch);
                standingRows.Add(row);
            }

            feedText = CreateText("Feed", hud, "", 30, Color.white, TextAnchor.UpperRight,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -30f), new Vector2(760f, 220f));

            countdownText = CreateText("Countdown", hud, "", 260, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(900f, 360f));
            countdownText.fontStyle = FontStyle.Bold;
            countdownText.gameObject.SetActive(false);

            bannerText = CreateText("Banner", hud, "", 130, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 180f), new Vector2(1700f, 200f));
            bannerText.fontStyle = FontStyle.Bold;
            bannerText.gameObject.SetActive(false);

            hintText = CreateText("Hint", hud, "C auto camera   1-3 follow racer   4-8 camera shots   H hide HUD   N names   R restart", 26,
                Color.white, TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(1700f, 40f));

            BuildResultsShell(canvasRect);
        }

        void BuildResultsShell(RectTransform parent)
        {
            Image dim = CreateImage("Results", parent, new Color(0f, 0f, 0f, 0.55f), Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            resultsRoot = dim.gameObject;

            Image card = CreateImage("Card", dim.rectTransform, new Color(0.07f, 0.07f, 0.12f, 0.94f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 680f));
            Image stripe = CreateImage("Stripe", card.rectTransform, new Color(1f, 0.78f, 0.2f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 10f));
            stripe.raycastTarget = false;

            Text title = CreateText("Title", card.rectTransform, "RACE RESULTS", 64, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(0f, 80f));
            title.fontStyle = FontStyle.Bold;
            resultsWinner = CreateText("Winner", card.rectTransform, "", 56, Color.white, TextAnchor.MiddleCenter,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -115f), new Vector2(0f, 70f));
            resultsWinner.fontStyle = FontStyle.Bold;

            resultsRows = CreateRect("Rows", card.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(-120f, 300f));

            Image buttonImage = CreateImage("RestartButton", card.rectTransform, new Color(0.2f, 0.75f, 0.35f),
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(420f, 96f));
            Button button = buttonImage.gameObject.AddComponent<Button>();
            button.targetGraphic = buttonImage;
            button.onClick.AddListener(OnRestartClicked);
            Text label = CreateText("Label", buttonImage.rectTransform, "RESTART  (R)", 44, Color.white, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            label.fontStyle = FontStyle.Bold;
            label.raycastTarget = false;

            resultsRoot.SetActive(false);
        }

        void OnRestartClicked()
        {
            if (manager != null) manager.Restart();
        }

        void BuildResults()
        {
            for (int i = resultsRows.childCount - 1; i >= 0; i--) Destroy(resultsRows.GetChild(i).gameObject);
            manager.GetStandings(standings);

            Racer winner = manager.Winner;
            resultsWinner.text = winner != null ? "WINNER: " + winner.displayName : "NO WINNER";
            resultsWinner.color = winner != null ? winner.color : Color.white;

            AddResultRow(0, "#", "RACER", "TIME", "FALLS", new Color(1f, 0.85f, 0.3f), 30);
            for (int i = 0; i < standings.Count; i++)
            {
                Racer r = standings[i];
                string place = r.HasFinished ? r.Place.ToString() : "-";
                string time = r.HasFinished ? FormatTime(r.FinishTime) : "DNF";
                string falls = (r.Knockdowns + r.Respawns).ToString();
                AddResultRow(i + 1, place, r.displayName, time, falls, r.color, 40);
            }
        }

        void AddResultRow(int index, string place, string racerName, string time, string falls, Color color, int size)
        {
            float y = -index * 62f;
            RectTransform row = CreateRect("Row" + index, resultsRows, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(0f, 58f));
            if (index > 0)
            {
                Image bg = row.gameObject.AddComponent<Image>();
                bg.color = new Color(1f, 1f, 1f, index == 1 ? 0.12f : 0.05f);
                bg.raycastTarget = false;
            }
            CreateText("Place", row, place, size, Color.white, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0.12f, 1f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), Vector2.zero);
            CreateText("Name", row, racerName, size, color, TextAnchor.MiddleLeft, new Vector2(0.12f, 0f), new Vector2(0.55f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero).fontStyle = FontStyle.Bold;
            CreateText("Time", row, time, size, Color.white, TextAnchor.MiddleRight, new Vector2(0.55f, 0f), new Vector2(0.82f, 1f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText("Falls", row, falls, size, Color.white, TextAnchor.MiddleRight, new Vector2(0.82f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-20f, 0f), Vector2.zero);
        }

        static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            GameObject go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        string BuildVersusLine()
        {
            if (manager == null || manager.racers.Count == 0) return "";
            List<string> parts = new List<string>();
            foreach (Racer r in manager.racers)
            {
                if (r != null) parts.Add(Colored(r));
            }
            return string.Join("  vs  ", parts);
        }

        RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        Image CreateImage(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            RectTransform rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, position, size);
            Image image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        Text CreateText(string name, Transform parent, string value, int size, Color color, TextAnchor alignment,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 sizeDelta)
        {
            RectTransform rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, position, sizeDelta);
            Text text = rt.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            Outline outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        static string Colored(Racer racer)
        {
            return "<color=#" + ColorUtility.ToHtmlStringRGB(racer.color) + ">" + racer.displayName + "</color>";
        }

        static string Ordinal(int place)
        {
            switch (place)
            {
                case 1: return "1st";
                case 2: return "2nd";
                case 3: return "3rd";
                default: return place + "th";
            }
        }

        public static string FormatTime(float seconds)
        {
            if (seconds < 0f) seconds = 0f;
            int minutes = (int)(seconds / 60f);
            float rest = seconds - minutes * 60f;
            return minutes.ToString("00") + ":" + rest.ToString("00.00", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
