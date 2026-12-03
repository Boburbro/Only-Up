using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace OnlyUp.UI
{
    /// <summary>Bosh menyudagi reyting oynasi.</summary>
    public class LeaderboardPanel
    {
        readonly Text names, results, status;
        int request;

        public GameObject Root { get; }
        public string Status => status.text;
        public string Names => names.text;
        public string Results => results.text;

        public LeaderboardPanel(Transform canvas)
        {
            var shade = UiKit.Stretch(canvas, "Leaderboard", new Color(0f, 0f, 0f, 0.65f));
            Root = shade.gameObject;
            var panel = UiKit.Box(shade, "Window", new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(860f, 980f), new Color(0.07f, 0.08f, 0.11f, 0.98f));
            var title = UiKit.Label(panel, "LEADERBOARD", new Vector2(0f, 420f), new Vector2(800f, 80f), 60,
                UiKit.Accent);
            title.fontStyle = FontStyle.Bold;
            UiKit.Label(panel, "Highest climbers. Same height: the faster one is first.",
                new Vector2(0f, 360f), new Vector2(800f, 40f), 26, UiKit.Muted);

            names = UiKit.Label(panel, "", new Vector2(-150f, 10f), new Vector2(460f, 640f), 32, null,
                TextAnchor.UpperLeft);
            results = UiKit.Label(panel, "", new Vector2(190f, 10f), new Vector2(380f, 640f), 32, null,
                TextAnchor.UpperRight);
            status = UiKit.Label(panel, "", new Vector2(0f, 60f), new Vector2(740f, 120f), 32, UiKit.Muted);

            UiKit.Label(panel, "Climb at least 10 m to get your nickname on this list.",
                new Vector2(0f, -340f), new Vector2(800f, 40f), 24, UiKit.Muted);
            UiKit.Button(panel, "CloseLeaderboard", "Back", new Vector2(0f, -420f), new Vector2(360f, 76f),
                Hide);
            Root.SetActive(false);
        }

        public void Show()
        {
            Root.SetActive(true);
            names.text = results.text = "";
            status.text = "Loading...";
            int mine = ++request;
            Leaderboard.Fetch(entries =>
            {
                // Oyna yopilib qayta ochilgan yoki sahna almashgan bo'lsa, eski javob tashlab yuboriladi.
                if (mine == request && Root != null) Fill(entries);
            });
        }

        void Hide()
        {
            request++;
            Root.SetActive(false);
        }

        void Fill(List<Leaderboard.Entry> entries)
        {
            if (entries == null)
            {
                status.text = "Couldn't load the leaderboard. Check your connection and try again.";
                return;
            }
            status.text = entries.Count == 0 ? "No results yet. Be the first!" : "";
            names.text = string.Join("\n",
                entries.Select((e, i) => $"{i + 1}. {e.Name}" + (e.Mine ? " (you)" : "")));
            results.text = string.Join("\n", entries.Select(Result));
        }

        static string Result(Leaderboard.Entry entry) =>
            $"{SaveSystem.FormatHeight(entry.HeightDm / 10f)}   " +
            $"{SaveSystem.FormatTime(entry.TimeMs / 1000)}.{entry.TimeMs % 1000 / 100}";
    }
}
