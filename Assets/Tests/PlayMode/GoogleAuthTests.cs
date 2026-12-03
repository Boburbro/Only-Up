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
    /// <summary>Google bilan kirish: Google oynasi va Firebase o'rniga soxtasi.</summary>
    public class GoogleAuthTests : InputTestFixture
    {
        PrefsGuard prefs;
        readonly List<Leaderboard.Request> sent = new List<Leaderboard.Request>();
        bool alreadyLinked;
        string savedDocument;

        public override void Setup()
        {
            base.Setup();
            prefs = PrefsGuard.Take();
            sent.Clear();
            alreadyLinked = false;
            savedDocument = null;
            Leaderboard.Reset();
            Leaderboard.Transport = Fake;
            PlayerProfile.Nickname = "Sinovchi";
        }

        public override void TearDown()
        {
            Leaderboard.Reset();
            Leaderboard.Transport = null;
            GoogleAuth.Prepare = null;
            GoogleAuth.Open = null;
            GoogleAuth.Poll = null;
            prefs.Restore();
            base.TearDown();
        }

        IEnumerator Fake(Leaderboard.Request request, System.Action<long, string> done)
        {
            sent.Add(request);
            yield return null;
            if (request.Url.Contains("accounts:signUp"))
                done(200, "{\"idToken\":\"GUEST\",\"refreshToken\":\"R1\",\"localId\":\"guest1\",\"expiresIn\":\"3600\"}");
            else if (request.Url.Contains("signInWithIdp"))
            {
                bool linking = request.Body.Contains("\"idToken\"");
                if (linking && alreadyLinked) done(400, "{}");
                else
                    done(200, "{\"idToken\":\"G\",\"refreshToken\":\"RG\",\"localId\":\"" +
                              (linking ? "guest1" : "google9") + "\",\"expiresIn\":\"3600\"}");
            }
            else if (request.Method == "GET") done(savedDocument != null ? 200 : 404, savedDocument ?? "{}");
            else done(200, "{}");
        }

        static IEnumerator Frames(int count = 15)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator Mehmon_hisobi_Googlega_boglanadi_va_chiqish()
        {
            Leaderboard.Record(100f, 200f);
            Leaderboard.Flush();
            yield return Frames();
            sent.Clear();

            string result = "?";
            Leaderboard.SignInWithGoogle("TOKEN", error => result = error);
            yield return Frames();
            Assert.IsNull(result);
            StringAssert.Contains("signInWithIdp", sent[0].Url);
            StringAssert.Contains("id_token=TOKEN", sent[0].Body);
            StringAssert.Contains("\"idToken\":\"GUEST\"", sent[0].Body);
            Assert.AreEqual("GET", sent[1].Method);
            Assert.IsNull(sent[1].Body);
            var write = sent.Single(r => r.Method == "PATCH");
            StringAssert.Contains("/runs_world3/guest1?", write.Url);
            Assert.IsTrue(Leaderboard.SignedInWithGoogle);

            Leaderboard.SignOut();
            Assert.IsFalse(Leaderboard.SignedInWithGoogle);
            Assert.AreEqual(0, PlayerPrefs.GetInt(Leaderboard.HeightKey));
            Assert.AreEqual("", PlayerPrefs.GetString(Leaderboard.UserKey));
        }

        [UnityTest]
        public IEnumerator Eski_Google_hisobidagi_yaxshiroq_natija_qaytadi()
        {
            Leaderboard.Record(100f, 200f);
            Leaderboard.Flush();
            yield return Frames();
            sent.Clear();
            alreadyLinked = true;
            savedDocument = "{\"name\":\"d/runs_world3/google9\",\"fields\":{\"name\":{\"stringValue\":\"Ali\"}," +
                            "\"heightDm\":{\"integerValue\":\"2500\"},\"timeMs\":{\"integerValue\":\"400000\"}}}";
            LogAssert.ignoreFailingMessages = true;
            string result = "?";
            Leaderboard.SignInWithGoogle("TOKEN", error => result = error);
            yield return Frames();
            Assert.IsNull(result);
            Assert.AreEqual(2, sent.Count(r => r.Url.Contains("signInWithIdp")), "Bog'lab bo'lmasa, o'sha hisobga kiradi");
            Assert.AreEqual("google9", PlayerPrefs.GetString(Leaderboard.UserKey));
            Assert.AreEqual(2500, PlayerPrefs.GetInt(Leaderboard.HeightKey));
            Assert.AreEqual(400000, PlayerPrefs.GetInt(Leaderboard.TimeKey));
            Assert.IsFalse(sent.Any(r => r.Method == "PATCH"), "Yaxshiroq natija ustiga yozilmaydi");
        }

        [UnityTest]
        public IEnumerator Menyuda_Google_tugmasi()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            int opened = 0;
            string answer = "";
            GoogleAuth.Open = () => opened++;
            GoogleAuth.Poll = () =>
            {
                string value = answer;
                answer = "";
                return value;
            };
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            var scene = SceneManager.GetSceneByName("MainMenu");
            SceneManager.SetActiveScene(scene);
            yield return Frames();
            var menu = Object.FindAnyObjectByType<UI.MainMenu>();
            var button = GameObject.Find("Google").GetComponent<Button>();

            button.onClick.Invoke();
            Assert.AreEqual(1, opened);
            answer = "err:Sign-in cancelled.";
            yield return Frames();
            Assert.AreEqual("Sign-in cancelled.", menu.GoogleText);

            button.onClick.Invoke();
            answer = "ok:TOKEN";
            yield return Frames(30);
            Assert.AreEqual("Signed in with Google", menu.GoogleText);
            Assert.AreEqual("Sign out", button.GetComponentInChildren<Text>().text);
            button.onClick.Invoke();
            Assert.AreEqual("Signed out", menu.GoogleText);

            SceneManager.SetActiveScene(SceneManager.CreateScene("GoogleEmpty" + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
