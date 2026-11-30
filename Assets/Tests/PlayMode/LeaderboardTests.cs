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
        public IEnumerator Marra_vaqtida_anonim_kiradi_va_yozadi()
        {
            Leaderboard.Record(0f);
            Leaderboard.Record(12f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.IsEmpty(sent, "Imkonsiz tez vaqt yuborilmaydi va hisob ochilmaydi");

            Leaderboard.Record(600.25f);
            Leaderboard.Flush();
            Leaderboard.Flush();
            yield return Frames();
            Assert.AreEqual(2, sent.Count, "Bitta kirish va bitta yozish");
            StringAssert.Contains("accounts:signUp", sent[0].Url);
            var write = sent[1];
            StringAssert.Contains("/times_world3/me123?", write.Url);
            Assert.AreEqual("T1", write.Token);
            StringAssert.Contains("\"stringValue\":\"Sinovchi\"", write.Body);
            StringAssert.Contains("\"timeMs\":{\"integerValue\":\"600250\"}", write.Body);
            Assert.IsFalse(Dirty);

            // Sekinroq vaqt hech narsa yubormaydi.
            Leaderboard.Record(700f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.AreEqual(2, sent.Count);

            Leaderboard.Record(512.5f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.AreEqual(3, sent.Count, "Token hali yaroqli, qayta kirilmaydi");
            StringAssert.Contains("\"timeMs\":{\"integerValue\":\"512500\"}", sent[2].Body);
        }

        [UnityTest]
        public IEnumerator Tarmoq_xatosida_natija_saqlanib_qayta_yuboriladi()
        {
            LogAssert.ignoreFailingMessages = true;
            writeStatus = 0;
            Leaderboard.Record(900f);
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
            Leaderboard.Record(800f);
            Leaderboard.Flush();
            yield return Frames();
            StringAssert.Contains("securetoken", sent[0].Url);
            StringAssert.Contains("refresh_token=R1", sent[0].Body);
            Assert.AreEqual("T2", sent[1].Token);

            // Qoidalar rad etsa, cheksiz qayta urinilmaydi.
            writeStatus = 403;
            Leaderboard.Record(700f);
            Leaderboard.Flush();
            yield return Frames();
            Assert.IsFalse(Dirty);
        }

        [Test]
        public void Javobni_oqish_va_begona_niklar()
        {
            string Row(string id, string name, int ms) =>
                "{\"document\":{\"name\":\"projects/p/databases/(default)/documents/times_world3/" + id +
                "\",\"fields\":{\"name\":{\"stringValue\":\"" + name + "\"},\"timeMs\":{\"integerValue\":\"" +
                ms + "\"}}},\"readTime\":\"x\"}";
            var list = Leaderboard.Parse("[" + Row("a", "Ali", 90500) + "," + Row("me123", "<b>x</b>", 120000) +
                                         "]", "me123");
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual("Ali", list[0].Name);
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
            StringAssert.Contains("Nobody has reached the top", menu.Board.Status);
            Assert.IsFalse(sent.Any(r => r.Url.Contains("signUp")), "Ko'rish uchun hisob ochilmaydi");

            queryReply = "[{\"document\":{\"name\":\"d/times_world3/a\",\"fields\":{\"name\":{\"stringValue\":" +
                         "\"Ali\"},\"timeMs\":{\"integerValue\":" +
                         "\"754300\"}}}}]";
            GameObject.Find("CloseLeaderboard").GetComponent<Button>().onClick.Invoke();
            Assert.IsFalse(menu.Board.Root.activeSelf);
            GameObject.Find("OpenLeaderboard").GetComponent<Button>().onClick.Invoke();
            yield return Frames();
            Assert.AreEqual("1. Ali", menu.Board.Names);
            Assert.AreEqual("12:34.3", menu.Board.Results);

            SceneManager.SetActiveScene(SceneManager.CreateScene("BoardEmpty" + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        [UnityTest]
        public IEnumerator Faqat_halol_marra_vaqti_yuboriladi()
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
            Assert.AreEqual(0, PlayerPrefs.GetInt(Leaderboard.TimeKey), "Cheat vaqti reytingga tushdi");
            Assert.AreEqual(0f, SaveSystem.BestTime);
            Assert.IsEmpty(sent);

            session.Restart();
            Assert.IsFalse(session.Assisted);
            yield return Frames(30);
            SetPlayTime(session, 500f);
            yield return StandOnTop();
            Assert.IsTrue(session.Finished);
            Assert.AreEqual(session.PlayTime * 1000f, PlayerPrefs.GetInt(Leaderboard.TimeKey), 1f);
            Assert.AreEqual(1, Writes.Count(), "Marrada vaqt darhol yuboriladi");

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
