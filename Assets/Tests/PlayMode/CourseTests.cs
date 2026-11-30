using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace OnlyUp.Tests
{
    /// <summary>Sinov sahnasidagi yo'lni faqat klaviatura tugmalari bilan bosib o'tadi.</summary>
    public class CourseTests : InputTestFixture
    {
        PrefsGuard prefs;
        Keyboard keyboard;
        PlayerMotor motor;
        Transform steer;
        System.Collections.Generic.Dictionary<MovingPlatform, Vector3> startPoints;

        public override void Setup()
        {
            base.Setup();
            prefs = PrefsGuard.Take();
            keyboard = InputSystem.AddDevice<Keyboard>();
            Time.captureDeltaTime = 1f / 60f;
        }

        [UnityTearDown]
        public IEnumerator CloseCourseScene()
        {
            // Sinov sahnasi keyingi testlarga xalaqit bermasligi uchun yopiladi.
            var course = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("Empty" + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(course);
        }

        public override void TearDown()
        {
            Time.captureDeltaTime = 0f;
            prefs.Restore();
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator Sinov_sahnasida_yerdan_oxirgi_platformagacha_chiqish_mumkin()
        {
            yield return Open("Assets/Scenes/TestScene.unity");
            var steps = new[] { "Step1", "Step2", "Step3", "Air1", "Air2", "Air3", "Beam" }
                .Select(n => GameObject.Find(n).GetComponent<Collider>()).ToArray();
            yield return Climb(steps);
        }

        [UnityTest]
        public IEnumerator Xaritani_boshidan_marragacha_bosib_otish_mumkin()
        {
            yield return Open("Assets/Scenes/Course.unity");
            var route = Object.FindAnyObjectByType<CourseRoute>();
            Assert.Greater(route.steps.Length, 40);
            yield return Climb(route.steps);
            Assert.GreaterOrEqual(motor.transform.position.y, 49.5f, "Marra 50 m atrofida bo'lishi kerak");
            var session = Object.FindAnyObjectByType<GameSession>();
            Assert.IsTrue(session.Finished, "Marra aniqlanmadi");
            for (int i = 0; i < 200 && !Object.FindAnyObjectByType<UI.GameHud>().VictoryVisible; i++)
                yield return null;
            Assert.IsTrue(Object.FindAnyObjectByType<UI.GameHud>().VictoryVisible);
            Assert.Greater(SaveSystem.BestTime, 10f);
        }

        [UnityTest]
        public IEnumerator Bezaklar_yol_ustiga_tushmagan()
        {
            yield return Open("Assets/Scenes/World.unity");
            var route = Object.FindAnyObjectByType<CourseRoute>();
            // Tosh bezaklarining fizik chegarasi WorldArt ichida turadi.
            var scenery = GameObject.Find("Scenery").GetComponentsInChildren<Collider>()
                .Concat(GameObject.Find("WorldArt").GetComponentsInChildren<Collider>()).ToArray();
            Assert.Greater(scenery.Length, 40, "Bezak juda kam");
            foreach (var step in route.steps)
            {
                var space = step.bounds;
                space.Expand(new Vector3(5f, 6f, 5f));
                foreach (var item in scenery)
                    Assert.IsFalse(space.Intersects(item.bounds), $"{item.name} yo'lga yaqin: {step.name}");
            }
        }

        [UnityTest]
        public IEnumerator Ulkan_bezaklar_yol_ustini_tosmaydi()
        {
            yield return Open("Assets/Scenes/World.unity");
            var route = Object.FindAnyObjectByType<CourseRoute>().steps;
            // Fizik chegarasi yo'q bezak ham yo'lni ko'zdan to'sadi, shuning uchun ko'rinishi tekshiriladi.
            // Tog'lar alohida tekshiriladi; bulut va dengiz esa to'siq emas.
            var large = new[] { "WorldArt", "Scenery", "Landscape" }
                .SelectMany(n => GameObject.Find(n).GetComponentsInChildren<MeshRenderer>())
                .Where(r => r.enabled && Mathf.Max(r.bounds.size.x, r.bounds.size.y, r.bounds.size.z) > 8f)
                .Where(r => r.name.StartsWith("rock"))
                .ToArray();
            Assert.Greater(large.Length, 8, "Katta toshlar topilmadi: tekshiruv ishlamayapti");
            var blocked = new System.Collections.Generic.List<string>();
            foreach (var rock in large)
            {
                var near = route.Where(step =>
                {
                    var space = step.bounds;
                    space.Expand(new Vector3(8f, 8f, 8f));
                    return space.Intersects(rock.bounds);
                }).ToArray();
                if (near.Length > 0)
                    blocked.Add($"{rock.name} o'lcham {rock.bounds.size} joy {rock.bounds.center}: " +
                                $"{near.Length} ta platforma, birinchisi {near[0].name}");
            }
            Assert.IsEmpty(blocked, string.Join("\n", blocked));
        }

        [UnityTest]
        public IEnumerator Balanddan_yiqilgan_oyinchi_pastga_tushib_ketadi()
        {
            yield return Open("Assets/Scenes/World.unity");
            Assert.IsNull(GameObject.Find("CatchDecks"), "Ushlab qoluvchi to'siqlar qolib ketgan");
            var route = Object.FindAnyObjectByType<CourseRoute>();
            // Yo'lning o'rtasidagi balandliklardan: yon tomonda, 24 m ichida hech narsa ushlamaydigan joylar ko'p.
            var high = route.steps.Where(s => s.bounds.max.y > 20f).ToArray();
            int open = 0;
            foreach (var step in high)
            {
                var from = step.bounds.center + step.transform.right * (step.bounds.extents.magnitude + 3f);
                from.y = step.bounds.max.y;
                if (!Physics.Raycast(from, Vector3.down, 15f)) open++;
            }
            Assert.Greater(open, high.Length * 0.6f, $"Yiqilishda ushlab qoladigan joy ko'p: ochiq {open}/{high.Length}");
        }

        [UnityTest]
        public IEnumerator Atrofdagi_manzara_butun_va_yolga_xalaqit_bermaydi()
        {
            foreach (var path in new[] { "Assets/Scenes/MainMenu.unity", "Assets/Scenes/World.unity" })
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                    new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
                    .Where(f => f.name == "Slopes" || f.name == "Forest").ToArray();
                Assert.Greater(filters.Length, 10, path + ": tog'lar yo'q");
                foreach (var mesh in filters.Select(f => f.sharedMesh).Distinct())
                {
                    // NaN nuqta tog'da qora chetli teshik bo'lib ko'rinadi.
                    foreach (var p in mesh.vertices.Concat(mesh.normals))
                        Assert.IsTrue(float.IsFinite(p.x + p.y + p.z), $"{mesh.name}: buzilgan nuqta");
                }
            }

            var route = Object.FindAnyObjectByType<CourseRoute>();
            var land = GameObject.Find("Landscape");
            Assert.IsEmpty(land.GetComponentsInChildren<Collider>(), "Manzarada fizik chegara bo'lmasligi kerak");
            // Qo'zg'almas manzara yo'l ustiga chiqib qolmasin.
            var mountains = land.transform.Find("Mountains").GetComponentsInChildren<MeshRenderer>();
            foreach (var step in route.steps)
            foreach (var mountain in mountains)
            {
                var area = mountain.bounds;
                var local = mountain.transform.InverseTransformPoint(step.bounds.center);
                // Birlik tog'ning radiusi 100 m: yo'l undan tashqarida bo'lishi kerak.
                Assert.Greater(new Vector2(local.x, local.z).magnitude, 100f,
                    $"{step.name} {mountain.transform.parent.name} ichida ({area.center})");
            }
        }

        /// <summary>
        /// Sahnaga saqlangan komponent o'z nomidagi faylda turishi shart. Aks holda editorda hammasi
        /// ishlaydi, tayyor o'yin esa sahnani o'qiy olmaydi ("level0 is corrupted").
        /// </summary>
        [Test]
        public void Sahnadagi_har_bir_komponent_oz_nomidagi_faylda()
        {
            var pattern = new System.Text.RegularExpressions.Regex(
                @"m_Script: \{fileID: 11500000, guid: (\w+), type: 3\}\s+m_Name:.*\s+" +
                @"m_EditorClassIdentifier: OnlyUp\.Runtime::(\S+)");
            int checkedCount = 0;
            foreach (var scene in System.IO.Directory.GetFiles("Assets/Scenes", "*.unity"))
            foreach (System.Text.RegularExpressions.Match match in pattern.Matches(System.IO.File.ReadAllText(scene)))
            {
                string file = UnityEditor.AssetDatabase.GUIDToAssetPath(match.Groups[1].Value);
                string type = match.Groups[2].Value.Split('.').Last();
                Assert.AreEqual(type, System.IO.Path.GetFileNameWithoutExtension(file), $"{scene}: {type}");
                checkedCount++;
            }
            Assert.Greater(checkedCount, 20, "Sahnalarda komponent topilmadi: tekshiruv ishlamayapti");
        }

        [UnityTest]
        public IEnumerator Platforma_korinishi_tosiq_bilan_mos()
        {
            yield return Open("Assets/Scenes/World.unity");
            var route = Object.FindAnyObjectByType<CourseRoute>();
            var movers = route.steps.Where(s => s.GetComponent<CarryingSurface>() != null).ToArray();
            Assert.IsNotEmpty(movers);
            for (int i = 0; i < 90; i++) yield return null;

            foreach (var step in movers)
            {
                var art = step.transform.Find("Art").GetComponent<Renderer>();
                Assert.Less(Vector3.Distance(art.bounds.center, step.bounds.center), 0.05f,
                    $"{step.name}: ko'rinish platformadan ajralib qolgan");
            }

            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null) continue;
                Assert.IsNotNull(filter.sharedMesh, $"{renderer.name}: mesh yo'qolgan");
                foreach (var material in renderer.sharedMaterials)
                    Assert.IsNotNull(material, $"{renderer.name}: material yo'qolgan");
            }
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Asosiy_xaritani_boshidan_marragacha_bosib_otish_mumkin()
        {
            yield return Open("Assets/Scenes/World.unity");
            var route = Object.FindAnyObjectByType<CourseRoute>();
            Assert.Greater(route.steps.Length, 280);
            var strikes = Object.FindObjectsByType<DragonStrike>();
            yield return Climb(route.steps);
            Assert.AreEqual(0, strikes.Sum(s => s.Hits), "Kutib o'tgan botni ajdarho urmasligi kerak");

            Assert.That(motor.transform.position.y, Is.InRange(285f, 315f), "Marra 300 m atrofida bo'lishi kerak");
            var session = Object.FindAnyObjectByType<GameSession>();
            var hud = Object.FindAnyObjectByType<UI.GameHud>();
            Assert.IsTrue(session.Finished, "Marra aniqlanmadi");
            for (int i = 0; i < 200 && !hud.VictoryVisible; i++) yield return null;
            Assert.IsTrue(hud.VictoryVisible, "G'alaba ekrani chiqmadi");
            Assert.IsTrue(session.Paused);
            Assert.IsFalse(hud.PauseMenuVisible);
            StringAssert.Contains(SaveSystem.FormatTime(session.PlayTime), hud.VictoryText);
            StringAssert.Contains(SaveSystem.FormatHeight(session.Height), hud.VictoryText);

            GameObject.Find("PlayAgain").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsFalse(hud.VictoryVisible);
            Assert.IsFalse(session.Finished);
            Assert.Less(session.Height, 0.2f);
            Assert.AreEqual(1f, Time.timeScale);
        }

        // ---------- Yashirin kod ----------

        IEnumerator Type(string text)
        {
            foreach (char c in text)
            {
                var key = c == ' ' ? keyboard.spaceKey
                    : char.IsDigit(c) ? keyboard[c == '0' ? Key.Digit0 : Key.Digit1 + (c - '1')]
                    : keyboard[Key.A + (c - 'a')];
                Press(key);
                for (int i = 0; i < 4; i++) yield return null;
                Release(key);
                for (int i = 0; i < 4; i++) yield return null;
            }
        }

        IEnumerator Enter()
        {
            Press(keyboard.enterKey);
            yield return null;
            Release(keyboard.enterKey);
            for (int i = 0; i < 30; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator Yashirin_kod_sorlgan_balandlikdagi_platformaga_otkazadi()
        {
            yield return Open("Assets/Scenes/World.unity");
            var session = Object.FindAnyObjectByType<GameSession>();
            var hud = Object.FindAnyObjectByType<UI.GameHud>();
            var start = motor.transform.position;

            yield return Type("bobur cheat 100");
            // Enter bosilguncha hech narsa bo'lmaydi: personaj yurmaydi ham, sakramaydi ham.
            Assert.Less(Vector3.Distance(start, motor.transform.position), 0.05f, "Yozish paytida qimirladi");
            Assert.AreEqual("", hud.HintText);

            yield return Enter();
            Assert.That(session.Height, Is.InRange(97f, 103f));
            Assert.IsTrue(motor.IsGrounded, "Platforma ustida turmayapti");
            Assert.IsFalse(motor.GetComponent<PlayerInputReader>().Muted);

            // Boshqaruv qaytgan: Space yana sakratadi.
            float height = motor.transform.position.y;
            Press(keyboard.spaceKey);
            for (int i = 0; i < 15; i++) yield return null;
            Release(keyboard.spaceKey);
            Assert.Greater(motor.transform.position.y, height + 0.5f);
        }

        [UnityTest]
        public IEnumerator Yashirin_kod_har_xil_balandlikda_ishlaydi()
        {
            yield return Open("Assets/Scenes/World.unity");
            var session = Object.FindAnyObjectByType<GameSession>();
            foreach (int meters in new[] { 250, 30, 190, 999 })
            {
                yield return Type("bobur cheat " + meters);
                yield return Enter();
                Assert.That(session.Height, Is.InRange(Mathf.Min(meters, 297) - 5f, Mathf.Min(meters, 300) + 5f),
                    meters + " m");
                Assert.IsTrue(motor.IsGrounded, meters + " m: yerda emas");
                Assert.IsFalse(session.Finished, "Marraning o'ziga qo'ymasligi kerak");
            }
        }

        [UnityTest]
        public IEnumerator Chala_yoki_xato_kod_ishlamaydi()
        {
            yield return Open("Assets/Scenes/World.unity");
            var input = motor.GetComponent<PlayerInputReader>();
            var start = motor.transform.position;
            foreach (var text in new[] { "cheat 100", "bobur cheat ", "bobur 100" })
            {
                yield return Type(text);
                yield return Enter();
                Assert.Less(motor.transform.position.y, start.y + 2f, text);
            }
            Assert.IsFalse(input.Muted, "Xato koddan keyin boshqaruv qotib qoldi");

            // Chala qoldirilgan yozuv bir necha soniyadan keyin unutiladi.
            yield return Type("bobur");
            Assert.IsTrue(input.Muted);
            for (int i = 0; i < 330; i++) yield return null;
            Assert.IsFalse(input.Muted);
        }

        // ---------- Ajdarholar ----------

        IEnumerator Stand(Collider step)
        {
            motor.Teleport(new Vector3(step.bounds.center.x, step.bounds.max.y + 0.05f, step.bounds.center.z));
            for (int i = 0; i < 15; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator Ajdarho_maydonchada_turgan_oyinchini_uchirib_yuboradi()
        {
            yield return Open("Assets/Scenes/World.unity");
            var strikes = Object.FindObjectsByType<DragonStrike>();
            Assert.AreEqual(2, strikes.Length);
            foreach (var strike in strikes)
            {
                // Ajdarho uzoqlashgan paytni kutadi, keyin o'yinchini maydoncha o'rtasiga qo'yadi.
                for (int i = 0; i < 2000 && (strike.TimeToStrike > strike.period - 2f ||
                                             strike.TimeToStrike < strike.period - 4f); i++)
                    yield return null;
                int before = strike.Hits;
                yield return Stand(strike.target);
                Assert.AreEqual(before, strike.Hits);
                var stood = motor.transform.position;
                bool warned = false;
                var hud = Object.FindAnyObjectByType<UI.GameHud>();
                for (int i = 0; i < strike.period * 60f && strike.Hits == before; i++)
                {
                    yield return null;
                    warned |= hud.HintText.Contains("DRAGON");
                }
                Assert.AreEqual(before + 1, strike.Hits, strike.name + ": urmadi");
                Assert.IsTrue(warned, "Ogohlantirish chiqmadi");
                for (int i = 0; i < 40; i++) yield return null;
                var moved = motor.transform.position - stood;
                moved.y = 0f;
                Assert.Greater(moved.magnitude, 2.5f, strike.name + ": zarba kuchsiz");
            }
        }

        [UnityTest]
        public IEnumerator Ajdarho_qoshni_platformalardagi_oyinchiga_tegmaydi()
        {
            yield return Open("Assets/Scenes/World.unity");
            var route = Object.FindAnyObjectByType<CourseRoute>().steps;
            foreach (var strike in Object.FindObjectsByType<DragonStrike>())
            {
                int pad = System.Array.IndexOf(route, strike.target);
                foreach (int neighbour in new[] { pad - 1, pad + 1 })
                {
                    if (route[neighbour].GetComponent<CarryingSurface>() != null) continue;
                    yield return Stand(route[neighbour]);
                    for (int i = 0; i < (strike.period + 1f) * 60f; i++) yield return null;
                    Assert.AreEqual(0, strike.Hits, $"{strike.name} {route[neighbour].name} dagi o'yinchiga tegdi");
                }
            }
        }

        [UnityTest]
        public IEnumerator Ajdarho_minib_keyingi_zonaga_olib_otadi_va_qaytadi()
        {
            yield return Open("Assets/Scenes/World.unity");
            var ride = Object.FindAnyObjectByType<DragonRide>();
            var gap = ride.arrival.bounds.center - ride.departure.bounds.center;
            Assert.Greater(new Vector2(gap.x, gap.z).magnitude, 40f, "Bo'shliqdan sakrab o'tib bo'lmasligi kerak");

            for (int round = 0; round < 2; round++)
            {
                yield return Stand(ride.departure);
                for (int i = 0; i < 200 && motor.State != MotorState.Riding; i++) yield return null;
                Assert.AreEqual(MotorState.Riding, motor.State, "Minmadi");
                for (int i = 0; i < 1200 && motor.State == MotorState.Riding; i++)
                {
                    yield return null;
                    if (ride.State == DragonRide.Phase.Flying)
                        Assert.Less(Vector3.Distance(motor.transform.position, ride.seat.position), 0.4f);
                }
                for (int i = 0; i < 40; i++) yield return null;
                Assert.IsTrue(motor.IsGrounded, "Tushirgandan keyin yerda emas");
                Assert.Less(Mathf.Abs(motor.transform.position.y - ride.arrival.bounds.max.y), 0.2f);
                for (int i = 0; i < 1200 && ride.State != DragonRide.Phase.Waiting; i++) yield return null;
                Assert.AreEqual(DragonRide.Phase.Waiting, ride.State, "Ajdarho qaytmadi");
            }
        }

        [UnityTest]
        public IEnumerator Parvoz_paytida_qayta_boshlash_ajdarhoni_qaytaradi()
        {
            yield return Open("Assets/Scenes/World.unity");
            var ride = Object.FindAnyObjectByType<DragonRide>();
            var session = Object.FindAnyObjectByType<GameSession>();
            yield return Stand(ride.departure);
            for (int i = 0; i < 400 && ride.State != DragonRide.Phase.Flying; i++) yield return null;
            for (int i = 0; i < 90; i++) yield return null;
            session.Restart();
            for (int i = 0; i < 30; i++) yield return null;
            Assert.AreNotEqual(MotorState.Riding, motor.State);
            Assert.Less(session.Height, 0.3f);
            Assert.AreEqual(0f, Camera.main.GetComponent<ThirdPersonCamera>().ExtraDistance);
            for (int i = 0; i < 1200 && ride.State != DragonRide.Phase.Waiting; i++) yield return null;
            Assert.AreEqual(DragonRide.Phase.Waiting, ride.State);
        }

        [UnityTest]
        public IEnumerator Ajdarholar_platformalarni_teshib_otmaydi()
        {
            yield return Open("Assets/Scenes/World.unity");
            Assert.AreEqual(6, Object.FindObjectsByType<WingFlap>().Length);
            var ride = Object.FindAnyObjectByType<DragonRide>();
            var solid = Object.FindAnyObjectByType<CourseRoute>().steps
                .Append(GameObject.Find("MushroomTrunk").GetComponent<Collider>()).ToArray();
            for (int i = 0; i <= 60; i++)
            foreach (var point in new[] { ride.FlightPoint(i / 60f), ride.ReturnPoint(i / 60f) })
            foreach (var item in solid)
            {
                if (item == ride.departure || item == ride.arrival) continue;
                Assert.Greater(Vector3.Distance(item.bounds.ClosestPoint(point), point), 4f,
                    $"Parvoz yo'li {item.name} ga juda yaqin");
            }
            // Animatsiya ishlayapti: qanot suyagi qimirlaydi.
            var wing = ride.GetComponentsInChildren<Transform>().First(t => t.name == "Wing.002.L.002");
            var start = ride.transform.InverseTransformPoint(wing.position);
            float moved = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                moved = Mathf.Max(moved, Vector3.Distance(start, ride.transform.InverseTransformPoint(wing.position)));
            }
            Assert.Greater(moved, 1f, "Qanot qoqmayapti");
        }

        /// <summary>Harakatlanuvchi platforma yo'lning shu chetida turibdimi.</summary>
        static bool At(MovingPlatform mover, Vector3 end) => Vector3.Distance(mover.transform.position, end) < 0.3f;

        IEnumerator Open(string path)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path,
                new LoadSceneParameters(LoadSceneMode.Single));
            // Platformalar hali yurmagan paytdagi joylari yozib olinadi.
            startPoints = Object.FindObjectsByType<MovingPlatform>().ToDictionary(m => m, m => m.transform.position);
            yield return null;
            motor = Object.FindAnyObjectByType<PlayerMotor>();
            // Bot yo'nalishni shu "kamera"ni burib tanlaydi, qolgani oddiy W tugmasi.
            steer = new GameObject("Steer").transform;
            motor.CameraTransform = steer;
            for (int i = 0; i < 20; i++) yield return null;
        }

        IEnumerator Climb(Collider[] steps)
        {
            var player = motor.transform;
            bool forward = false;
            // Har bir harakatlanuvchi platformaning boshlang'ich joyi (u yurishni boshlashidan oldin emas,
            // yurish chizig'ining ikki cheti kerak).
            var origins = steps.Select(s => s.GetComponent<MovingPlatform>())
                .Where(m => m != null).ToDictionary(m => m, m => startPoints[m]);

            var ride = Object.FindAnyObjectByType<DragonRide>();
            var strikes = Object.FindObjectsByType<DragonStrike>();

            for (int index = 0; index < steps.Length; index++)
            {
                var target = steps[index];

                // Bo'shliqdan ajdarho olib o'tadi: bot jo'nash maydonchasida turib, tushirishini kutadi.
                if (ride != null && target == ride.arrival)
                {
                    int wait = 0;
                    while (motor.State != MotorState.Riding && wait++ < 600) yield return null;
                    Assert.Less(wait, 600, "Ajdarho olib ketmadi");
                    while (motor.State == MotorState.Riding && wait++ < 2400) yield return null;
                    for (int i = 0; i < 30; i++) yield return null;
                    Assert.IsTrue(motor.IsGrounded && Mathf.Abs(player.position.y - target.bounds.max.y) < 0.2f,
                        $"Ajdarho yetkazmadi: {player.position}, nishon: {target.bounds.center}");
                    continue;
                }

                // Hujumchi ajdarho o'tib ketishini kutib, keyin uning maydonchasiga chiqadi.
                var danger = strikes.FirstOrDefault(s => s.target == target);
                if (danger != null)
                {
                    int wait = 0;
                    while (!(danger.TimeToStrike < danger.period - 1f && danger.TimeToStrike > danger.period - 2f) &&
                           wait++ < 2000)
                        yield return null;
                    Assert.Less(wait, 2000);
                }
                var mover = target.GetComponent<MovingPlatform>();
                var riding = index > 0 ? steps[index - 1].GetComponent<MovingPlatform>() : null;

                // Platforma yaqin chetiga kelguncha (minish uchun) yoki narigi chetiga
                // yetguncha (undan tushish uchun) joyida kutadi.
                if (mover != null || riding != null)
                {
                    var waitFor = mover != null ? mover : riding;
                    var end = mover != null ? origins[mover] : origins[riding] + riding.travel;
                    // Chetga endi yaqinlashayotgan paytni tutadi, shunda sakrashga vaqt qoladi.
                    bool wasNear = At(waitFor, end);
                    int guard = 0;
                    while (guard++ < 1500)
                    {
                        yield return null;
                        bool near = At(waitFor, end);
                        if (near && !wasNear) break;
                        wasNear = near;
                    }
                    Assert.Less(guard, 1500, $"{target.name}: platforma kelmadi");
                }

                bool pad = target.GetComponent<BouncePad>() != null;
                bool landed = false, jumpHeld = false;
                int sinceJump = 0;

                for (int frame = 0; frame < 420 && !landed; frame++)
                {
                    Vector3 to = target.bounds.center - player.position;
                    to.y = 0f;
                    bool hanging = motor.State == MotorState.Hanging || motor.State == MotorState.Climbing;
                    bool wantForward = hanging || to.magnitude > 0.25f;
                    if (!hanging && to.sqrMagnitude > 0.01f) steer.rotation = Quaternion.LookRotation(to);

                    if (wantForward != forward)
                    {
                        if (wantForward) Press(keyboard.wKey);
                        else Release(keyboard.wKey);
                        forward = wantForward;
                    }
                    else if (jumpHeld && ++sinceJump > 6 && motor.IsGrounded)
                    {
                        Release(keyboard.spaceKey);
                        jumpHeld = false;
                    }
                    else if (!jumpHeld && motor.IsGrounded && wantForward)
                    {
                        Vector3 near = target.ClosestPoint(player.position);
                        near.y = player.position.y;
                        bool close = Vector3.Distance(near, player.position) < 0.7f;
                        bool edge = !Physics.Raycast(player.position + to.normalized * 0.3f + Vector3.up * 0.3f,
                            Vector3.down, 0.7f);
                        if (close || edge)
                        {
                            Press(keyboard.spaceKey);
                            jumpHeld = true;
                            sinceJump = 0;
                        }
                    }

                    yield return null;

                    bool onTop = Mathf.Abs(player.position.y - target.bounds.max.y) < 0.15f;
                    landed = pad
                        ? motor.Velocity.y > 10f && to.magnitude < 1.4f
                        : motor.IsGrounded && to.magnitude < 0.6f && onTop;
                    // Oxirgi platformada marra aniqlanishi kifoya.
                    var game = Object.FindAnyObjectByType<GameSession>();
                    if (index == steps.Length - 1 && game != null && game.Finished) landed = true;
                    if (ride != null && target == ride.departure && motor.State == MotorState.Riding) landed = true;
                }

                Assert.IsTrue(landed,
                    $"{index}-qadam ({target.name}) ga chiqib bo'lmadi, o'yinchi: {player.position}, nishon: {target.bounds.center}");

                // Batutdan keyin to'xtamasdan keyingi platformaga yo'naladi.
                if (pad) continue;
                if (forward) { Release(keyboard.wKey); forward = false; yield return null; }
                if (jumpHeld) Release(keyboard.spaceKey);
                for (int i = 0; i < 15; i++) yield return null;
            }
        }
    }
}
