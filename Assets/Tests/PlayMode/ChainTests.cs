using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using OnlyUp.Net;
using OnlyUp.UI;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace OnlyUp.Tests
{
    public class ChainTests : InputTestFixture
    {
        PrefsGuard prefs;
        readonly System.Collections.Generic.List<NetRoom> rooms = new System.Collections.Generic.List<NetRoom>();
        static ushort port = 18000;

        public override void Setup()
        {
            base.Setup();
            prefs = PrefsGuard.Take();
            port++;
            PlayerProfile.Nickname = "Dostim";
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
        }

        public override void TearDown() => base.TearDown();

        [UnityTearDown]
        public IEnumerator Down()
        {
            for (int i = rooms.Count - 1; i >= 0; i--)
                if (rooms[i] != null) rooms[i].Leave();
            for (float wait = Time.realtimeSinceStartup + 5f;
                 rooms.Any(r => r != null) && Time.realtimeSinceStartup < wait;) yield return null;
            rooms.Clear();
            NetRoom.Current = null;
            NetRoom.LastMessage = null;
            WorldClock.Shared = null;
            var scene = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("ChainEmpty" + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(scene);
            Time.timeScale = 1f;
            prefs.Restore();
        }

        static IEnumerator Seconds(float seconds)
        {
            for (float end = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < end;) yield return null;
        }

        static IEnumerator Until(System.Func<bool> condition, string failure, float seconds = 8f)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, failure);
                yield return null;
            }
        }

        NetRoom Host()
        {
            var room = NetRoom.Create();
            rooms.Add(room);
            room.HostDirect(port, new PlayerInfo { Name = "Egasi" });
            return room;
        }

        NetRoom Join(string name = "Dostim")
        {
            var room = NetRoom.Create();
            rooms.Add(room);
            room.JoinDirect("127.0.0.1", port, new PlayerInfo { Name = name, Character = 1 });
            return room;
        }

        static IEnumerator StartRace(NetRoom host, params NetRoom[] guests)
        {
            foreach (var guest in guests) guest.SetReady(true);
            yield return Until(() => host.CanStartRace, "Tayyorlik yetib bormadi");
            yield return Seconds(0.8f);
            Assert.IsTrue(host.StartRace());
            yield return Until(() => host.Racing && guests.All(g => g.Racing), "Poyga boshlanmadi");
        }

        static PlayerPose Pose(byte round, Vector3 position) => new PlayerPose
        {
            Position = position, State = MotorState.Grounded, Height = position.y, Round = round
        };

        [Test]
        public void Ulushlar_yigindisi_bir_va_osilgan_ushlab_qoladi()
        {
            var states = new[] { MotorState.Grounded, MotorState.Airborne, MotorState.Sliding };
            foreach (var a in states)
            foreach (var b in states)
                Assert.AreEqual(1f, ChainRun.Share(a, b) + ChainRun.Share(b, a), 0.001f);
            Assert.AreEqual(0f, ChainRun.Share(MotorState.Hanging, MotorState.Airborne));
            Assert.AreEqual(1f, ChainRun.Share(MotorState.Airborne, MotorState.Hanging));
            Assert.Greater(ChainRun.Share(MotorState.Airborne, MotorState.Grounded), 0.5f);
        }

        [UnityTest]
        public IEnumerator Zanjir_poygasi_roppa_rosa_ikki_kishi_bilan_boshlanadi()
        {
            var host = Host();
            var guest = Join();
            var third = Join("Vali");
            yield return Until(() => guest.Ready && third.Ready && host.Players.Count == 3, "Ulanmadi");
            guest.SetChain(true);
            Assert.IsFalse(host.IsChain);
            host.SetChain(true);
            host.SetFlood(true);
            yield return Until(() => guest.IsChain && guest.IsFlood, "Rejim yetib bormadi");
            guest.SetReady(true);
            third.SetReady(true);
            yield return Until(() => host.ReadyCount == 2, "Tayyorlik yetib bormadi");
            Assert.IsFalse(host.CanStartRace, "Uch kishi bilan zanjir bo'lmaydi");
            third.Leave();
            yield return Until(() => host.CanStartRace, "Ikki kishi bilan boshlanmadi");
            yield return Seconds(0.5f);
            Assert.IsTrue(host.StartRace());
            yield return Until(() => guest.Racing, "Poyga boshlanmadi");

            // Zanjirda biri marraga yetsa, ikkinchisi yutqazgan hisoblanmaydi.
            var finished = Pose(host.Round, new Vector3(0f, 300f, 0f));
            finished.FinishTime = 100f;
            host.SetLocalPose(finished);
            yield return Seconds(0.8f);
            Assert.IsFalse(guest.HasWinner);
        }

        [UnityTest]
        public IEnumerator Zanjir_tortadi_va_sherik_choksa_ikkalasi_yutqazadi()
        {
            var host = Host();
            var guest = Join();
            yield return Until(() => guest.Ready && host.Players.Count == 2, "Ulanmadi");
            host.SetChain(true);
            host.SetFlood(true);
            NetRoom.Current = guest;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/World.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            SceneManager.SetActiveScene(SceneManager.GetSceneByName("World"));
            for (int i = 0; i < 30; i++) yield return null;
            var session = Object.FindAnyObjectByType<GameSession>();
            var motor = session.Motor;
            yield return StartRace(host, guest);
            yield return Seconds(0.5f);
            Vector3 start = motor.transform.position;

            Vector3 other = start + motor.transform.right * 9f;
            host.SetLocalPose(Pose(host.Round, other));
            yield return Until(() => session.Chain.ChainVisible, "Zanjir ko'rinmadi");
            yield return Until(() => Vector3.Distance(motor.transform.position, other) < ChainRun.Length + 0.4f,
                "Zanjir tortmadi", 4f);
            Assert.Greater(Vector3.Distance(motor.transform.position, other), ChainRun.Length - 1f);

            // Juda uzoqqa ajralsa, sherigining yoniga o'tadi.
            Vector3 far = start + motor.transform.right * -25f + Vector3.up * 0.1f;
            motor.Teleport(far + Vector3.up * 30f);
            host.SetLocalPose(Pose(host.Round, start));
            yield return Until(() => Vector3.Distance(motor.transform.position, start) < ChainRun.Length + 1f,
                "Tepadagi sherigining yoniga o'tmadi", 3f);

            var drowned = Pose(host.Round, start);
            drowned.Drowned = true;
            host.SetLocalPose(drowned);
            var hud = Object.FindAnyObjectByType<GameHud>();
            yield return Until(() => session.PartnerDrowned && hud.LoseVisible, "Birga yutqazilmadi");
            StringAssert.Contains("partner drowned", hud.LoseText);
            Assert.AreEqual(0, PlayerPrefs.GetInt(Leaderboard.HeightKey), "Zanjir natijasi reytingga tushmaydi");

            host.NewRace();
            yield return Until(() => !session.Out, "Yangi poygada tiklanmadi");
            Assert.IsTrue(guest.IsChain);
        }
    }
}
