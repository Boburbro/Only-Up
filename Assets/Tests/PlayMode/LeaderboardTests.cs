using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace OnlyUp.Tests
{
    /// <summary>Reyting: tarmoq o'rniga soxta server. Haqiqiy Firebase bu testlarga kirmaydi.</summary>
    public class LeaderboardTests : InputTestFixture
    {
        const string SignUpReply =
            "{\"idToken\":\"T1\",\"refreshToken\":\"R1\",\"localId\":\"me123\",\"expiresIn\":\"3600\"}";
        const string RefreshReply =
            "{\"id_token\":\"T2\",\"refresh_token\":\"R2\",\"user_id\":\"me123\",\"expires_in\":\"3600\"}";

        PrefsGuard prefs;
        readonly List<Leaderboard.Request> sent = new List<Leaderboard.Request>();
        long writeStatus;
        long refreshStatus;
        string queryReply;

        public override void Setup()
        {
            base.Setup();
            prefs = PrefsGuard.Take();
            sent.Clear();
            writeStatus = refreshStatus = 200;
            queryReply = "[{\"readTime\":\"x\"}]";
            Leaderboard.Reset();
            Leaderboard.Transport = Fake;
            PlayerProfile.Nickname = "Sinovchi";
        }

        public override void TearDown()
        {
            Leaderboard.Reset();
            Leaderboard.Transport = null;
            prefs.Restore();
            base.TearDown();
        }

        IEnumerator Fake(Leaderboard.Request request, System.Action<long, string> done)
        {
            sent.Add(request);
            yield return null;
            if (request.Url.Contains("accounts:signUp")) done(200, SignUpReply);
            else if (request.Url.Contains("securetoken")) done(refreshStatus, RefreshReply);
            else if (request.Url.Contains(":runQuery")) done(200, queryReply);
            else done(writeStatus, "{}");
        }

        static IEnumerator Frames(int count = 10)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        static bool Dirty => PlayerPrefs.GetInt(Leaderboard.DirtyKey, 0) == 1;

        IEnumerable<Leaderboard.Request> Writes => sent.Where(r => r.Method == "PATCH");

        [UnityTest]
        public IEnumerator Natijada_anonim_kiradi_va_yozadi()
        {
            Leaderboard.Record(9f, 100f);
            Leaderboard.Record(300f, 12f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.IsEmpty(sent, "Past yoki imkonsiz tez natija yuborilmaydi va hisob ochilmaydi");

            Leaderboard.Record(200f, 120f);
            Leaderboard.Flush();
            Leaderboard.Flush();
            yield return Frames();
            Assert.AreEqual(2, sent.Count, "Bitta kirish va bitta yozish");
            StringAssert.Contains("accounts:signUp", sent[0].Url);
            var write = sent[1];
            StringAssert.Contains("/runs_world3/me123?", write.Url);
            Assert.AreEqual("T1", write.Token);
            StringAssert.Contains("\"stringValue\":\"Sinovchi\"", write.Body);
            StringAssert.Contains("\"heightDm\":{\"integerValue\":\"2000\"}", write.Body);
            StringAssert.Contains("\"timeMs\":{\"integerValue\":\"120000\"}", write.Body);
            StringAssert.Contains("\"score\":{\"integerValue\":\"200099879999\"}", write.Body);
            Assert.IsFalse(Dirty);

            // Pastroq natija tezroq bo'lsa ham, shu balandlikka sekinroq yetilsa ham hech narsa yubormaydi.
            Leaderboard.Record(150f, 40f);
            Leaderboard.Record(200f, 150f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.AreEqual(2, sent.Count);

            Leaderboard.Record(300f, 240f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.AreEqual(3, sent.Count, "Token hali yaroqli, qayta kirilmaydi");
            Leaderboard.Record(300f, 180f);
            Leaderboard.Flush();
            yield return Frames();
            StringAssert.Contains("\"timeMs\":{\"integerValue\":\"180000\"}", sent[3].Body);
        }

        [Test]
        public void Saralash_avval_balandlik_keyin_vaqt()
        {
            long first = Leaderboard.Score(3000, 180000), second = Leaderboard.Score(3000, 240000),
                third = Leaderboard.Score(2000, 120000);
            Assert.Greater(first, second);
            Assert.Greater(second, third);
            Assert.Greater(Leaderboard.Score(2001, 86400000), Leaderboard.Score(2000, 40000));
        }

        [UnityTest]
        public IEnumerator Tarmoq_xatosida_natija_saqlanib_qayta_yuboriladi()
        {
            LogAssert.ignoreFailingMessages = true;
            writeStatus = 0;
            Leaderboard.Record(100f, 900f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.IsTrue(Dirty);

            writeStatus = 200;
            Leaderboard.Flush();
            yield return Frames();
            Assert.IsFalse(Dirty);
            Assert.AreEqual(2, Writes.Count());

            // O'yin qayta ochilganda eski hisob yangilanadi, yangisi ochilmaydi.
            Leaderboard.Reset();
            sent.Clear();
            Leaderboard.Record(100f, 800f);
            Leaderboard.Flush();
            yield return Frames();
            StringAssert.Contains("securetoken", sent[0].Url);
            StringAssert.Contains("refresh_token=R1", sent[0].Body);
            Assert.AreEqual("T2", sent[1].Token);

            // Qoidalar rad etsa, cheksiz qayta urinilmaydi.
            writeStatus = 403;
            Leaderboard.Record(100f, 700f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.IsFalse(Dirty);
        }

        [Test]
        public void Javobni_oqish_va_begona_niklar()
        {
            string Row(string id, string name, int dm, int ms) =>
                "{\"document\":{\"name\":\"projects/p/databases/(default)/documents/runs_world3/" + id +
                "\",\"fields\":{\"name\":{\"stringValue\":\"" + name + "\"},\"heightDm\":{\"integerValue\":\"" +
                dm + "\"},\"timeMs\":{\"integerValue\":\"" + ms + "\"}}},\"readTime\":\"x\"}";
            var list = Leaderboard.Parse("[" + Row("a", "Ali", 3000, 90500) + "," +
                                         Row("me123", "<b>x</b>", 2000, 120000) + "]", "me123");
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual("Ali", list[0].Name);
            Assert.AreEqual(3000, list[0].HeightDm);
            Assert.AreEqual(90500, list[0].TimeMs);
            Assert.IsFalse(list[0].Mine);
            Assert.AreEqual("Guest", list[1].Name);
            Assert.IsTrue(list[1].Mine);
            Assert.IsEmpty(Leaderboard.Parse("[{\"readTime\":\"x\"}]", ""));
        }

        [UnityTest]
        public IEnumerator Menyuda_reyting_oynasi()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            var scene = SceneManager.GetSceneByName("MainMenu");
            SceneManager.SetActiveScene(scene);
            yield return null;
            var menu = Object.FindAnyObjectByType<UI.MainMenu>();

            GameObject.Find("OpenLeaderboard").GetComponent<Button>().onClick.Invoke();
            Assert.IsTrue(menu.Board.Root.activeSelf);
            Assert.AreEqual("Loading...", menu.Board.Status);
            yield return Frames();
            StringAssert.Contains("No results yet", menu.Board.Status);
            Assert.IsFalse(sent.Any(r => r.Url.Contains("signUp")), "Ko'rish uchun hisob ochilmaydi");

            queryReply = "[{\"document\":{\"name\":\"d/runs_world3/a\",\"fields\":{\"name\":{\"stringValue\":" +
                         "\"Ali\"},\"heightDm\":{\"integerValue\":\"3002\"},\"timeMs\":{\"integerValue\":" +
                         "\"754300\"}}}}]";
            GameObject.Find("CloseLeaderboard").GetComponent<Button>().onClick.Invoke();
            Assert.IsFalse(menu.Board.Root.activeSelf);
            GameObject.Find("OpenLeaderboard").GetComponent<Button>().onClick.Invoke();
            yield return Frames();
            Assert.AreEqual("1. Ali", menu.Board.Names);
            Assert.AreEqual("300.2 m   12:34.3", menu.Board.Results);

            SceneManager.SetActiveScene(SceneManager.CreateScene("BoardEmpty" + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        [UnityTest]
        public IEnumerator Faqat_halol_natija_yuboriladi()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            GameSession.ContinueRequested = false;
            var before = SceneManager.GetActiveScene();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/World.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            var scene = SceneManager.GetSceneByName("World");
            SceneManager.SetActiveScene(scene);
            yield return Frames(30);
            var session = Object.FindAnyObjectByType<GameSession>();
            var steps = Object.FindAnyObjectByType<CourseRoute>().steps;

            IEnumerator StandOnTop()
            {
                var box = steps[steps.Length - 1];
                var top = box.bounds.center;
                top.y = box.bounds.max.y + 0.05f;
                session.Motor.Teleport(top);
                for (float wait = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < wait;)
                    yield return null;
            }

            // Cheat bilan yaqinlashib marraga chiqilsa, vaqt hisobga o'tmaydi.
            session.JumpToHeight(290f);
            yield return Frames(30);
            Assert.IsTrue(session.Assisted);
            SetPlayTime(session, 500f);
            yield return StandOnTop();
            Assert.IsTrue(session.Finished);
            Assert.AreEqual(0, PlayerPrefs.GetInt(Leaderboard.HeightKey), "Cheat natijasi reytingga tushdi");
            Assert.AreEqual(0f, SaveSystem.BestTime);
            Assert.IsEmpty(sent);

            session.Restart();
            Assert.IsFalse(session.Assisted);
            yield return Frames(30);
            SetPlayTime(session, 500f);
            yield return StandOnTop();
            Assert.IsTrue(session.Finished);
            Assert.AreEqual(session.PlayTime * 1000f, PlayerPrefs.GetInt(Leaderboard.TimeKey), 1f);
            Assert.AreEqual(Mathf.RoundToInt(session.SummitHeight * 10f), PlayerPrefs.GetInt(Leaderboard.HeightKey));
            Assert.AreEqual(1, Writes.Count(), "Marrada natija darhol yuboriladi");

            // Marraga chiqmagan o'yinchining ham yerda yetgan balandligi yoziladi.
            session.Restart();
            PlayerPrefs.DeleteKey(Leaderboard.HeightKey);
            yield return Frames(30);
            SetPlayTime(session, 200f);
            var box = steps[20].bounds;
            session.Motor.Teleport(new Vector3(box.center.x, box.max.y + 0.05f, box.center.z));
            for (float wait = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < wait;) yield return null;
            Assert.IsFalse(session.Finished);
            Assert.AreEqual(session.Height * 10f, PlayerPrefs.GetInt(Leaderboard.HeightKey), 3f);
            session.SetPaused(true);
            yield return Frames();
            Assert.AreEqual(2, Writes.Count(), "Pauzada natija yuboriladi");
            session.SetPaused(false);

            SceneManager.SetActiveScene(before.IsValid() && before.isLoaded
                ? before
                : SceneManager.CreateScene("BoardWorld" + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(scene);
            Time.timeScale = 1f;
        }

        /// <summary>Testda butun yo'lni chiqib o'tirmaslik uchun soat oldinga suriladi.</summary>
        static void SetPlayTime(GameSession session, float seconds) =>
            typeof(GameSession).GetProperty(nameof(GameSession.PlayTime)).SetValue(session, seconds);
    }
}
