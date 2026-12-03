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
    public class FloodTests : InputTestFixture
    {
        PrefsGuard prefs;
        readonly System.Collections.Generic.List<NetRoom> rooms = new System.Collections.Generic.List<NetRoom>();
        static ushort port = 17900;

        public override void Setup()
        {
            base.Setup();
            prefs = PrefsGuard.Take();
            port++;
            GameSession.ContinueRequested = false;
            GameSession.FloodRequested = false;
            PlayerProfile.Nickname = "Sinovchi";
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
            SceneManager.SetActiveScene(SceneManager.CreateScene("FloodEmpty" + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(scene);
            Time.timeScale = 1f;
            GameSession.FloodRequested = false;
            prefs.Restore();
        }

        static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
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

        static IEnumerator Open(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/{scene}.unity",
                new LoadSceneParameters(LoadSceneMode.Additive));
            SceneManager.SetActiveScene(SceneManager.GetSceneByName(scene));
            yield return Frames(30);
        }

        static T One<T>() where T : Object => Object.FindAnyObjectByType<T>();

        static Button Find(string name) => GameObject.Find(name).GetComponent<Button>();

        NetRoom Host(string name)
        {
            var room = NetRoom.Create();
            rooms.Add(room);
            room.HostDirect(port, new PlayerInfo { Name = name });
            return room;
        }

        NetRoom Join(string name)
        {
            var room = NetRoom.Create();
            rooms.Add(room);
            room.JoinDirect("127.0.0.1", port, new PlayerInfo { Name = name, Character = 1 });
            return room;
        }

        static IEnumerator StartRace(NetRoom host, NetRoom guest)
        {
            guest.SetReady(true);
            yield return Until(() => host.CanStartRace, "Tayyorlik yetib bormadi");
            yield return Seconds(0.8f);
            Assert.IsTrue(host.StartRace());
            yield return Until(() => host.Racing && guest.Racing, "Poyga boshlanmadi");
        }

        static PlayerPose Pose(byte round, float height) => new PlayerPose
        {
            Position = new Vector3(3f, height, 2f), State = MotorState.Grounded, Height = height, Round = round
        };

        /// <summary>Suvni boshlanish joyidan ancha tepaga ko'taradi (vaqt o'tgandek).</summary>
        static void Raise(FloodState state) => state.Granted = -120f;

        [Test]
        public void Suv_kutadi_kotariladi_va_muz_toxtatadi()
        {
            var state = new FloodState();
            Assert.AreEqual(0f, state.Rise(FloodState.Delay));
            Assert.AreEqual(10f * FloodState.Speed, state.Rise(FloodState.Delay + 10f), 0.001f);

            Assert.IsTrue(state.Take(3, 50.0));
            Assert.IsFalse(state.Take(3, 51.0), "Bir kristal ikki marta olinmaydi");
            float frozen = state.Rise(50.0);
            Assert.AreEqual(20f * FloodState.Speed, frozen, 0.001f);
            Assert.AreEqual(frozen, state.Rise(57.0), 0.001f, "Muzlagan suv ko'tarilmaydi");
            Assert.AreEqual(frozen + 5f * FloodState.Speed, state.Rise(65.0), 0.001f);

            // Ketma-ket ikki kristal vaqtni qo'shadi.
            Assert.IsTrue(state.Take(4, 70.0));
            Assert.IsTrue(state.Take(5, 72.0));
            Assert.AreEqual(18f, state.FreezeLeft(72.0), 0.001f);
            Assert.AreEqual(state.Rise(70.0), state.Rise(90.0), 0.001f);
            Assert.AreEqual(3, state.TakenCount);
            state.Reset();
            Assert.AreEqual(0, state.TakenCount);
        }

        [UnityTest]
        public IEnumerator Classic_oyinda_suv_kotarilmaydi()
        {
            yield return Open("World");
            var session = One<GameSession>();
            Assert.IsFalse(session.IsFlood);
            Assert.IsNull(session.Flood);
            Assert.IsNull(GameObject.Find("FloodWater"));
            Assert.AreEqual("", One<GameHud>().WaterText);
        }

        [UnityTest]
        public IEnumerator Yolgiz_toshqinda_kristal_chokish_va_qayta_urinish()
        {
            var saved = new SaveData { map = GameScenes.Game, position = new Vector3(1f, 2f, 3f), time = 42f };
            SaveSystem.Write(saved);
            string before = PlayerPrefs.GetString(SaveSystem.SaveKey);
            GameSession.FloodRequested = true;
            yield return Open("World");
            var session = One<GameSession>();
            var hud = One<GameHud>();
            var flood = session.Flood;
            Assert.IsTrue(session.IsFlood);
            Assert.IsTrue(flood.WaterVisible);
            Assert.Less(session.PlayTime, 5f, "Toshqin saqlangan o'yindan boshlanmaydi");
            Assert.GreaterOrEqual(flood.Crystals.Count, 8);
            StringAssert.Contains("Water rises in", hud.WaterText);
            Vector3 start = session.Motor.transform.position;

            session.Motor.Teleport(flood.Crystals[2] - Vector3.up * 1f);
            yield return Frames(5);
            Assert.IsTrue(flood.State.IsTaken(2), "Kristal olinmadi");
            StringAssert.Contains("frozen", hud.WaterText);
            Assert.IsFalse(session.Out);

            session.Motor.Teleport(start);
            Raise(flood.State);
            yield return Frames(3);
            Assert.IsTrue(session.Drowned, "Suv ostida cho'kmadi");
            yield return Until(() => hud.LoseVisible, "Mag'lubiyat oynasi chiqmadi");
            Assert.AreEqual("YOU DROWNED", hud.LoseTitle);
            StringAssert.Contains("Ice crystals taken: 1/", hud.LoseText);
            Vector3 where = session.Motor.transform.position;
            yield return Frames(30);
            Assert.AreEqual(where, session.Motor.transform.position, "Cho'kkan o'yinchi qimirlamaydi");

            // Pauza menyusi oynani vaqtincha almashtiradi.
            session.SetPaused(true);
            yield return Frames(2);
            Assert.IsFalse(hud.LoseVisible);
            session.SetPaused(false);
            yield return Frames(2);
            Assert.IsTrue(hud.LoseVisible);

            Find("Retry").onClick.Invoke();
            yield return Frames(10);
            Assert.IsFalse(session.Out);
            Assert.IsFalse(hud.LoseVisible);
            Assert.IsTrue(session.Motor.enabled);
            Assert.AreEqual(0, flood.State.TakenCount);
            Assert.Less(Vector3.Distance(start, session.Motor.transform.position), 1f);
            Assert.AreEqual(before, PlayerPrefs.GetString(SaveSystem.SaveKey), "Classic saqlov o'zgardi");
            Assert.AreEqual(0f, SaveSystem.BestHeight, "Toshqin balandligi rekordga yozilmaydi");
        }

        [UnityTest]
        public IEnumerator Xonada_rejim_kristal_va_golibni_ega_hal_qiladi()
        {
            var host = Host("Egasi");
            var guest = Join("Dostim");
            yield return Until(() => guest.Ready && host.Players.Count == 2, "Ulanmadi");
            guest.SetReady(true);
            yield return Until(() => host.CanStartRace, "Tayyor emas");
            guest.SetFlood(true);
            Assert.IsFalse(host.IsFlood, "Mijoz rejimni o'zgartira olmaydi");
            host.SetFlood(true);
            yield return Until(() => guest.IsFlood, "Rejim mijozga yetmadi");
            Assert.IsFalse(host.CanStartRace, "Rejim o'zgarsa tayyorlik qaytadan so'raladi");
            yield return Until(() => !guest.Players[guest.LocalId].IsReady, "Tayyorlik tozalanmadi");

            yield return StartRace(host, guest);
            guest.SetLocalPose(Pose(guest.Round, 5f));
            host.SetLocalPose(Pose(host.Round, 4f));
            yield return Until(() => host.Poses.ContainsKey(guest.LocalId), "Holat yetmadi");
            host.CrystalReach = (index, feet) => index != 9;
            guest.TakeCrystal(9);
            guest.TakeCrystal(2);
            yield return Until(() => guest.Flood.IsTaken(2) && host.Flood.IsTaken(2), "Kristal sinxron emas");
            Assert.IsFalse(host.Flood.IsTaken(9), "Uzoqdagi kristal berilmasligi kerak");
            Assert.AreEqual(host.Flood.FreezeUntil, guest.Flood.FreezeUntil, 0.001);

            var drowned = Pose(guest.Round, 5f);
            drowned.Drowned = true;
            guest.SetLocalPose(drowned);
            yield return Until(() => host.Poses[guest.LocalId].Drowned, "Cho'kish yetib bormadi");
            guest.TakeCrystal(3);
            yield return Seconds(0.5f);
            Assert.IsFalse(host.Flood.IsTaken(3), "Cho'kkan o'yinchi kristal ololmaydi");

            var finished = Pose(host.Round, 300f);
            finished.FinishTime = 100f;
            host.SetLocalPose(finished);
            yield return Until(() => guest.HasWinner && guest.Winner == host.LocalId, "G'olib aniqlanmadi");

            host.NewRace();
            yield return Until(() => guest.InLobby && !guest.HasWinner && guest.Flood.TakenCount == 0,
                "Yangi poyga holatni tozalamadi");
            Assert.IsTrue(guest.IsFlood, "Rejim keyingi poygada ham qoladi");
        }

        [UnityTest]
        public IEnumerator Chokkan_oyinchi_boshqani_tomosha_qiladi_va_yangi_poygada_tiriladi()
        {
            var host = Host("Egasi");
            var guest = Join("Dostim");
            yield return Until(() => guest.Ready && host.Players.Count == 2, "Ulanmadi");
            host.SetFlood(true);
            NetRoom.Current = guest;
            yield return Open("World");
            var session = One<GameSession>();
            var hud = One<GameHud>();
            yield return StartRace(host, guest);
            host.SetLocalPose(Pose(host.Round, 20f));
            var game = One<MultiplayerGame>();
            yield return Until(() => game.Leader() != null, "Do'st ko'rinmadi");

            Raise(session.Flood.State);
            yield return Until(() => hud.LoseVisible, "Mag'lubiyat oynasi chiqmadi");
            yield return Until(() => host.Poses.ContainsKey(guest.LocalId) && host.Poses[guest.LocalId].Drowned,
                "Cho'kish xona egasiga yetmadi");
            Assert.IsFalse(GameObject.Find("Retry"), "Mijoz yangi poyga ocha olmaydi");
            Find("Watch").onClick.Invoke();
            yield return Frames(30);
            Assert.IsFalse(hud.LoseVisible);
            Vector3 camera = Camera.main.transform.position;
            Assert.Less(Vector3.Distance(camera, game.Leader().transform.position), 8f, "Kamera do'stga o'tmadi");

            host.NewRace();
            yield return Until(() => !session.Out, "Yangi poygada tirilmadi");
            yield return Frames(30);
            Assert.IsTrue(session.Motor.enabled);
            Assert.Less(Vector3.Distance(Camera.main.transform.position, session.Motor.transform.position), 8f);
        }

        [UnityTest]
        public IEnumerator Birinchi_yetgan_yutadi_qolganlar_yutqazadi()
        {
            var host = Host("Egasi");
            var guest = Join("Dostim");
            yield return Until(() => guest.Ready && host.Players.Count == 2, "Ulanmadi");
            host.SetFlood(true);
            NetRoom.Current = guest;
            yield return Open("World");
            var session = One<GameSession>();
            var hud = One<GameHud>();
            yield return StartRace(host, guest);
            var finished = Pose(host.Round, 300f);
            finished.FinishTime = 90f;
            host.SetLocalPose(finished);
            yield return Until(() => session.Beaten && hud.LoseVisible, "Yutqazish ko'rinmadi");
            Assert.AreEqual("YOU LOSE", hud.LoseTitle);
            StringAssert.Contains("Egasi reached the top first!", hud.LoseText);
        }

        [UnityTest]
        public IEnumerator Menyuda_rejim_tanlanadi()
        {
            yield return Open("MainMenu");
            var menu = One<MainMenu>();
            menu.SelectFlood(false);
            Find("Mode").onClick.Invoke();
            Assert.IsTrue(menu.FloodSelected);
            StringAssert.Contains("Play flood", menu.StartButton.GetComponentInChildren<Text>().text);
            Find("Mode").onClick.Invoke();
            Assert.IsFalse(menu.FloodSelected);
        }
    }
}
