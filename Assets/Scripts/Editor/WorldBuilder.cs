using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OnlyUp.EditorTools
{
    /// <summary>
    /// Asosiy xarita: 6 zona. Dastlabki beshtasi "qavat"lardan iborat: ular shimol, sharq va g'arbga siljib
    /// boradi (janubga hech qachon), shuning uchun yo'l aylana bo'lmaydi. Oxirgisi ulkan qo'ziqorin daraxti
    /// atrofida aylanib chiqadi. Yiqilganni ushlab qoladigan to'siq yo'q: qayerga tushsa, o'sha yerdan davom
    /// etadi. Oltinchi zonaga dengiz bo'shlig'i ustidan faqat ajdarhoda o'tiladi. Oraliqlar o'lchangan sakrash masofalariga tayanadi (JumpMetricsTests).
    /// </summary>
    public static class WorldBuilder
    {
        public const string ScenePath = "Assets/Scenes/World.unity";
        /// <summary>Qavat ichidagi yo'l shakli: asosiy yo'nalishdan necha gradus og'ishi.</summary>
        static readonly float[][] Weaves =
        {
            new[] { 0f, 22f, 42f, 50f, 30f, 6f, -22f, -44f, -50f, -28f }, // ilon izi
            new[] { 28f, 28f, -28f, -28f },                               // keng zigzag
            new[] { -45f, -45f, -45f, -15f, 15f, 45f, 45f, 45f, 15f, -15f }, // keskin burilishlar
            new[] { 0f, 0f, 18f, 36f, 36f, 8f, -26f, -26f, 0f },          // egri yo'lak
            new[] { 35f, 10f, -35f, -10f }                                // qisqa to'lqin
        };

        /// <summary>Har qavatning asosiy yo'nalishi (0 shimol, 90 sharq, -90 g'arb).</summary>
        static readonly float[] Directions = { 0f, 90f, 0f, -90f, -90f, 0f, 90f, 0f, 90f, 90f, 0f, -90f, 0f, -90f };

        static Transform level;
        static readonly List<Collider> route = new List<Collider>();
        static readonly List<int> zoneStarts = new List<int>();
        static Vector3 cursor;
        static Vector3 cursorHalf;
        static float cursorYaw, weaveYaw;
        static int floorStep, floor;
        static bool keepHeading;
        static Bounds trunkSpace;

        static Material Mat(string name, float r, float g, float b) =>
            TestSceneBuilder.Material(name, new Color(r, g, b));

        [MenuItem("Only Up/Asosiy xaritani qayta yaratish")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            level = new GameObject("Level").transform;
            route.Clear();
            zoneStarts.Clear();

            TestSceneBuilder.Box(level, "Ground", new Vector3(0f, -0.5f, 25f), new Vector3(220f, 1f, 220f),
                Mat("Ground", 0.35f, 0.3f, 0.25f));

            cursor = new Vector3(0f, 0f, 4f);
            cursorHalf = Vector3.zero;
            cursorYaw = 0f;
            keepHeading = false;
            floor = 0;
            floorStep = 0;

            Yard();
            Pipes();
            Construction();
            Sky();
            Shanty();
            DragonCrossing(out var departure, out var arrival);
            var finish = MushroomTree();
            level.gameObject.AddComponent<CourseRoute>().steps = route.ToArray();

            var dragons = DragonBuilder.Lay(level, route, zoneStarts, departure, arrival, finish,
                trunkSpace.center);
            Decorate(dragons.Airspace);

            TestSceneBuilder.AddPlayerAndCamera();
            Camera.main.farClipPlane = 600f;
            var session = new GameObject("GameSession").AddComponent<GameSession>();
            session.Configure(Object.FindAnyObjectByType<PlayerMotor>(),
                Camera.main.GetComponent<ThirdPersonCamera>(), finish);
            session.gameObject.AddComponent<UI.GameHud>();

            WorldArt.Apply(route, zoneStarts);
            DragonBuilder.Populate(dragons, route);

            EditorSceneManager.SaveScene(scene, ScenePath);
            ProjectSetup.UpdateBuildScenes();
            Debug.Log($"OnlyUp: asosiy xarita yaratildi, {route.Count} ta platforma, balandlik {cursor.y:0.0} m, " +
                      $"zonalar: {string.Join(",", zoneStarts)}, " +
                      $"qavatlar: {floor + 1}");
        }

        // ---------- 1-zona: hovli va eski binolar (oson) ----------
        static void Yard()
        {
            StartZone();
            var wood = Mat("Block", 0.75f, 0.5f, 0.25f);
            var brick = Mat("Wall", 0.55f, 0.22f, 0.17f);

            for (int i = 0; i < 12; i++) Step("Crate", 0.9f + 0.04f * i, 0.8f, new Vector3(2.4f, 0.8f, 2.4f), wood);
            NextFloor();
            for (int i = 0; i < 8; i++) Step("Balcony", 1.2f, 0.75f, new Vector3(2.4f, 0.35f, 2f), brick);
            Step("Ledge", 1.1f, 2.4f, new Vector3(3f, 0.5f, 2.4f), brick);
            for (int i = 0; i < 6; i++) Step("Crate", 1.3f, 0.8f, new Vector3(2f, 0.8f, 2f), wood);
            NextFloor();
            while (cursor.y < 33f) Step("Balcony", 1.3f, 0.8f, new Vector3(2.2f, 0.35f, 2f), brick);
        }

        // ---------- 2-zona: quvurlar va yashiklar ----------
        static void Pipes()
        {
            NextFloor();
            StartZone();
            var wood = Mat("Block", 0.75f, 0.5f, 0.25f);
            var pipe = Mat("Pipe", 0.75f, 0.65f, 0.15f);
            var rust = Mat("Rust", 0.5f, 0.28f, 0.16f);

            for (int i = 0; i < 4; i++)
            {
                Step("Beam", 1.2f, 0.6f, new Vector3(0.6f, 0.3f, 4f), pipe);
                Step("Box", 1.3f, 0.75f, new Vector3(1.6f, 1f, 1.6f), wood);
            }
            Trampoline();
            for (int i = 0; i < 4; i++) Step("Pipe", 1.4f, 0.75f, new Vector3(0.7f, 0.4f, 2.6f), pipe);
            NextFloor();
            for (int i = 0; i < 3; i++) Step("Pipe", 1.4f, 0.75f, new Vector3(0.7f, 0.4f, 2.6f), pipe);
            Bridge(7f, 2.2f);
            Step("Box", 1.2f, 0.6f, new Vector3(2f, 1f, 2f), wood);
            for (int i = 0; i < 5; i++) Step("Barrel", 1.35f, 0.8f, new Vector3(1.5f, 1.1f, 1.5f), rust);
            Step("Ledge", 1.1f, 2.4f, new Vector3(2.8f, 0.4f, 2.4f), rust);
            NextFloor();
            while (cursor.y < 73f)
            {
                Step("Beam", 1.3f, 0.7f, new Vector3(0.55f, 0.3f, 3.2f), pipe);
                Step("Box", 1.4f, 0.8f, new Vector3(1.5f, 1f, 1.5f), wood);
            }
        }

        // ---------- 3-zona: qurilish maydoni ----------
        static void Construction()
        {
            NextFloor();
            StartZone();
            var steel = Mat("Steel", 0.62f, 0.2f, 0.1f);
            var concrete = Mat("Concrete", 0.62f, 0.62f, 0.6f);

            for (int i = 0; i < 5; i++) Step("Girder", 1.45f, 0.75f, new Vector3(0.55f, 0.4f, 3.6f), steel);
            Step("Slab", 1.3f, 0.6f, new Vector3(2.6f, 0.4f, 2.6f), concrete);
            Lift(8f);
            Step("Slab", 1.2f, 0.4f, new Vector3(2.6f, 0.4f, 2.6f), concrete);
            NextFloor();
            for (int i = 0; i < 3; i++) Step("Ledge", 1.1f, 2.4f, new Vector3(2.8f, 0.4f, 2.4f), concrete);
            Step("Slab", 1.4f, 0.7f, new Vector3(2.4f, 0.4f, 2.4f), concrete);
            Spinner();
            Step("Slab", 1.2f, 0.7f, new Vector3(2.4f, 0.4f, 2.4f), concrete);
            for (int i = 0; i < 4; i++) Step("Girder", 1.5f, 0.8f, new Vector3(0.5f, 0.4f, 2.8f), steel);
            NextFloor();
            for (int i = 0; i < 2; i++) Step("Girder", 1.5f, 0.8f, new Vector3(0.5f, 0.4f, 2.8f), steel);
            Bridge(8f, 2.4f);
            Step("Slab", 1.2f, 0.6f, new Vector3(2.4f, 0.4f, 2.4f), concrete);
            while (cursor.y < 118f)
            {
                Step("Scaffold", 1.55f, 0.85f, new Vector3(1.5f, 0.25f, 1.5f), steel);
                Step("Girder", 1.45f, 0.7f, new Vector3(0.5f, 0.4f, 2.4f), steel);
            }
        }

        // ---------- 4-zona: uchib turgan toshlar (qiyin) ----------
        static void Sky()
        {
            NextFloor();
            StartZone();
            var rock = Mat("Rock", 0.42f, 0.4f, 0.38f);

            for (int i = 0; i < 10; i++)
                Step("Rock", 1.5f + 0.02f * i, 0.8f, new Vector3(1.7f - 0.04f * i, 0.8f, 1.7f - 0.04f * i), rock);
            Trampoline();
            NextFloor();
            // Uzun oraliqlar: yurib yetmaydi, Shift bilan yugurish kerak.
            for (int i = 0; i < 3; i++)
            {
                Step("Runway", 1.3f, 0.5f, new Vector3(2f, 0.5f, 5f), rock);
                Step("FarRock", 2.6f, 0.3f, new Vector3(2.4f, 0.8f, 2.4f), rock);
            }
            Bridge(7f, 2.6f);
            Step("Rock", 1.2f, 0.6f, new Vector3(2f, 0.8f, 2f), rock);
            Spinner();
            Step("Rock", 1.2f, 0.7f, new Vector3(2f, 0.8f, 2f), rock);
            NextFloor();
            Lift(7f);
            Step("Rock", 1.2f, 0.4f, new Vector3(2f, 0.8f, 2f), rock);
            Step("Ledge", 1.1f, 2.4f, new Vector3(2.4f, 0.5f, 2.2f), rock);
            while (cursor.y < 169f) Step("Rock", 1.6f, 0.85f, new Vector3(1.35f, 0.7f, 1.35f), rock);
        }

        // ---------- 5-zona: qiyshiq uychalar shaharchasi ----------
        static void Shanty()
        {
            NextFloor();
            StartZone();
            var wood = Mat("Block", 0.75f, 0.5f, 0.25f);
            var tin = Mat("Rust", 0.5f, 0.28f, 0.16f);
            var paint = Mat("Moving", 0.2f, 0.45f, 0.7f);

            for (int i = 0; i < 4; i++)
            {
                Step("Roof", 1.35f, 0.8f, new Vector3(2.2f, 0.3f, 2f), tin);
                Step("Plank", 1.3f, 0.65f, new Vector3(0.65f, 0.22f, 3.2f), wood);
            }
            Step("Container", 1.2f, 0.7f, new Vector3(2f, 1.2f, 3.2f), paint);
            Step("Ledge", 1.1f, 2.4f, new Vector3(2.6f, 0.4f, 2.2f), wood);
            NextFloor();
            // Ko'prik katta maydonchaning burchagidan emas, kichik tomdan kutib sakraladi.
            Step("Roof", 1.2f, 0.6f, new Vector3(2.2f, 0.3f, 2.4f), tin);
            Bridge(8f, 2.6f);
            Step("Roof", 1.2f, 0.6f, new Vector3(2.2f, 0.3f, 2f), tin);
            for (int i = 0; i < 4; i++) Step("Barrel", 1.4f, 0.8f, new Vector3(1.4f, 1.1f, 1.4f), tin);
            Trampoline();
            for (int i = 0; i < 3; i++) Step("Plank", 1.5f, 0.75f, new Vector3(0.55f, 0.22f, 2.8f), wood);
            Spinner();
            Step("Roof", 1.2f, 0.7f, new Vector3(2.2f, 0.3f, 2f), tin);
            NextFloor();
            // Konteynerlar ustida uzun yugurib sakrashlar.
            for (int i = 0; i < 3; i++)
            {
                Step("Container", 1.3f, 0.5f, new Vector3(2f, 1.2f, 5f), paint);
                Step("Roof", 2.6f, 0.3f, new Vector3(2.4f, 0.3f, 2.4f), tin);
            }
            Lift(9f);
            Step("Roof", 1.2f, 0.4f, new Vector3(2.2f, 0.3f, 2f), tin);
            NextFloor();
            while (cursor.y < 232f)
            {
                Step("Crate", 1.45f, 0.85f, new Vector3(1.5f, 0.8f, 1.5f), wood);
                Step("Plank", 1.45f, 0.75f, new Vector3(0.55f, 0.22f, 2.4f), wood);
                Step("Roof", 1.5f, 0.8f, new Vector3(1.7f, 0.3f, 1.6f), tin);
            }
        }

        // ---------- Ajdarho bilan kechuv ----------
        /// <summary>
        /// Ikki katta maydoncha orasida sakrab bo'lmaydigan bo'shliq: undan minib uchib o'tiladi.
        /// </summary>
        static void DragonCrossing(out Collider departure, out Collider arrival)
        {
            const float gap = 58f, climb = 6f;
            var pad = Mat("Rest", 0.82f, 0.78f, 0.68f);
            departure = Step("DragonStop", 1.2f, 0.5f, new Vector3(6f, 0.5f, 6f), pad, true);
            keepHeading = true;
            arrival = Step("DragonDrop", gap, climb, new Vector3(6f, 0.5f, 6f), pad, true);
            // Daraxt uchib kelingan yo'nalishda davom etadi, aks holda u parvoz yo'liga tushib qoladi.
            keepHeading = true;
        }

        // ---------- 6-zona: ulkan qo'ziqorin daraxti ----------
        const float SpiralRadius = 7f, TrunkRadius = 2.6f, TreeTop = 298f;

        static Collider MushroomTree()
        {
            NextFloor();
            StartZone();
            var cap = Mat("Cap", 0.62f, 0.2f, 0.16f);

            // Daraxt oldingi maydoncha ro'parasida turadi, yo'l esa uni soat mili bo'yicha aylanadi.
            Vector3 forward = Quaternion.Euler(0f, cursorYaw, 0f) * Vector3.forward;
            const float firstDiameter = 2.4f, firstGap = 1.3f;
            float restEdge = Mathf.Min(cursorHalf.x, cursorHalf.z);
            Vector3 center = cursor + forward * (restEdge + firstGap + firstDiameter * 0.5f + SpiralRadius);
            float bottom = cursor.y - 8f;
            float angle = Mathf.Atan2(-forward.x, -forward.z) * Mathf.Rad2Deg;
            float previous = firstDiameter * 0.5f;

            int count = 0;
            while (cursor.y < TreeTop - 0.8f)
            {
                // Har 18 qadamda katta dam olish qalpog'i; tepaga chiqqan sari qalpoqlar kichrayadi.
                bool rest = count > 0 && count % 18 == 0;
                float difficulty = Mathf.InverseLerp(bottom, TreeTop, cursor.y);
                // O'lcham 10 sm ga yaxlitlanadi: bir xil qalpoqlar bitta meshdan foydalanadi.
                float diameter = rest ? 3.4f : Mathf.Round(Mathf.Lerp(2.4f, 1.8f, difficulty) * 10f) / 10f;
                float gap = rest ? 1.1f : Mathf.Lerp(1.3f, 1.55f, difficulty);
                if (count > 0)
                {
                    // Qalpoqlar orasidagi vatar: oldingi radius + oraliq + yangi radius.
                    float chord = previous + gap + diameter * 0.5f;
                    angle += 2f * Mathf.Asin(chord / (2f * SpiralRadius)) * Mathf.Rad2Deg;
                }
                Vector3 position = center + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * SpiralRadius;
                position.y = cursor.y + (count == 0 ? 0.6f : 0.8f);
                Cap(rest ? "CapRest" : "Cap", position, diameter, rest ? 0.6f : 0.5f, angle + 90f, cap);
                previous = diameter * 0.5f;
                count++;
            }

            // Marra: daraxtning eng katta qalpog'i, o'rtada.
            float topDiameter = 2f * (SpiralRadius - previous - 1.3f);
            var top = new Vector3(center.x, cursor.y + 0.8f, center.z);
            var finish = Cap("CapFinish", top, topDiameter, 0.8f, 0f, Mat("Finish", 0.95f, 0.75f, 0.1f));

            float height = top.y - 0.8f - bottom;
            var trunk = new GameObject("MushroomTrunk", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            trunk.transform.SetParent(level, false);
            trunk.transform.position = new Vector3(center.x, bottom + height * 0.5f, center.z);
            var mesh = ArtKit.SaveMesh("MushroomTrunk", () => CylinderMesh(new Vector3(TrunkRadius * 2f, height, TrunkRadius * 2f), 18));
            trunk.GetComponent<MeshFilter>().sharedMesh = mesh;
            trunk.GetComponent<MeshCollider>().sharedMesh = mesh;
            trunk.GetComponent<MeshRenderer>().sharedMaterial = Mat("Trunk", 0.55f, 0.46f, 0.36f);
            trunk.isStatic = true;
            trunkSpace = new Bounds(trunk.transform.position, new Vector3(TrunkRadius * 2f, height, TrunkRadius * 2f));
            return finish;
        }

        /// <summary>Dumaloq platforma: ko'rinishi va fizik chegarasi bitta mesh.</summary>
        static Collider Cap(string kind, Vector3 top, float diameter, float thickness, float yaw, Material material)
        {
            var size = new Vector3(diameter, thickness, diameter);
            var go = new GameObject($"{route.Count:000}_{kind}", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            go.transform.SetParent(level, false);
            go.transform.SetPositionAndRotation(top + Vector3.down * thickness * 0.5f, Quaternion.Euler(0f, yaw, 0f));
            var mesh = ArtKit.SaveMesh($"Cap_{diameter:0.00}_{thickness:0.00}", () => CylinderMesh(size, 16));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var collider = go.GetComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.isStatic = true;

            cursor = top;
            cursorHalf = size * 0.5f;
            cursorYaw = yaw;
            route.Add(collider);
            return collider;
        }

        /// <summary>Haqiqiy o'lchamdagi silindr; UV metrlarda, shuning uchun tekstura cho'zilmaydi.</summary>
        static Mesh CylinderMesh(Vector3 size, int sides)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float radius = size.x * 0.5f, half = size.y * 0.5f;

            Vector3 Ring(int i, float y)
            {
                float a = i * Mathf.PI * 2f / sides;
                return new Vector3(Mathf.Sin(a) * radius, y, Mathf.Cos(a) * radius);
            }

            for (int i = 0; i <= sides; i++)
            {
                float around = i * Mathf.PI * 2f * radius / sides;
                vertices.Add(Ring(i, -half));
                uvs.Add(new Vector2(around, 0f));
                vertices.Add(Ring(i, half));
                uvs.Add(new Vector2(around, size.y));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = i * 2;
                triangles.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }
            foreach (float y in new[] { half, -half })
            {
                int middle = vertices.Count;
                vertices.Add(new Vector3(0f, y, 0f));
                uvs.Add(Vector2.zero);
                for (int i = 0; i < sides; i++)
                {
                    var p = Ring(i, y);
                    vertices.Add(p);
                    uvs.Add(new Vector2(p.x, p.z));
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = middle + 1 + i, b = middle + 1 + (i + 1) % sides;
                    triangles.AddRange(y > 0f ? new[] { middle, a, b } : new[] { middle, b, a });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---------- Qismlar ----------

        static void StartZone()
        {
            // Zona qavat boshidagi dam olish maydonchasidan boshlanadi.
            zoneStarts.Add(route.Count == 0 ? 0 : route.Count - 1);
        }

        /// <summary>
        /// Dam olish maydonchasini qo'yadi va yangi qavatni boshlaydi: yo'l boshqa tomonga va boshqa shaklda
        /// davom etadi.
        /// </summary>
        static void NextFloor()
        {
            Step("Rest", 1.2f, 0.5f, new Vector3(4f, 0.5f, 4f), Mat("Rest", 0.82f, 0.78f, 0.68f));
            floor++;
            floorStep = 0;
        }

        /// <summary>
        /// Oldingi platformadan keyingisini qo'yadi. gap: qirralar orasi, rise: ustki sirtlar farqi.
        /// </summary>
        static Collider Step(string kind, float gap, float rise, Vector3 size, Material material, bool straight = false)
        {
            float[] weave = Weaves[floor % Weaves.Length];
            // Harakatlanuvchi ko'prikdan keyingi qadam uning yurish chizig'ini davom ettiradi.
            if (!keepHeading) weaveYaw = Directions[floor % Directions.Length] + (straight ? 0f : weave[floorStep++ % weave.Length]);
            keepHeading = false;
            float yaw = weaveYaw;

            // Oldingi platforma boshqa tomonga qaragan bo'lishi mumkin: uning qirrasi shu yo'nalishda o'lchanadi.
            float turn = (yaw - cursorYaw) * Mathf.Deg2Rad;
            float edge = cursorHalf == Vector3.zero ? 0f : Mathf.Min(
                cursorHalf.z / Mathf.Max(Mathf.Abs(Mathf.Cos(turn)), 0.001f),
                cursorHalf.x / Mathf.Max(Mathf.Abs(Mathf.Sin(turn)), 0.001f));

            Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 top = cursor + direction * (edge + gap + size.z * 0.5f);
            top.y = cursor.y + rise;

            string name = $"{route.Count:000}_{kind}";
            var box = TestSceneBuilder.Box(level, name, top + Vector3.down * size.y * 0.5f, size, material);
            box.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            cursor = top;
            cursorHalf = size * 0.5f;
            cursorYaw = yaw;

            var collider = box.GetComponent<Collider>();
            route.Add(collider);
            return collider;
        }

        static void Trampoline()
        {
            var green = Mat("Bounce", 0.2f, 0.65f, 0.3f);
            Step("Trampoline", 1.3f, 0f, new Vector3(2f, 0.3f, 2f), green).gameObject.AddComponent<BouncePad>();
            Step("Landing", 1.0f, 4f, new Vector3(2.8f, 0.4f, 2.8f), Mat("Rest", 0.82f, 0.78f, 0.68f));
        }

        /// <summary>Ko'ndalang yuradigan ko'prik: bir chetida minib, ikkinchi chetida tushiladi.</summary>
        static void Bridge(float length, float speed)
        {
            var blue = Mat("Moving", 0.2f, 0.45f, 0.7f);
            // Ko'prik to'g'ri chiziqda yuradi, shuning uchun undan oldin va keyin yo'l burilmaydi.
            var box = Step("Bridge", 1.1f, 0.3f, new Vector3(2.4f, 0.35f, 2.4f), blue, true);
            keepHeading = true;
            box.gameObject.isStatic = false;
            Vector3 travel = Quaternion.Euler(0f, cursorYaw, 0f) * Vector3.forward * length;
            var mover = box.gameObject.AddComponent<MovingPlatform>();
            mover.travel = travel;
            mover.speed = speed;
            cursor += travel;
        }

        /// <summary>Lift: tepaga va pastga yuradi.</summary>
        static void Lift(float height)
        {
            var blue = Mat("Moving", 0.2f, 0.45f, 0.7f);
            var box = Step("Lift", 1.1f, 0.2f, new Vector3(2.6f, 0.35f, 2.6f), blue);
            box.gameObject.isStatic = false;
            var mover = box.gameObject.AddComponent<MovingPlatform>();
            mover.travel = Vector3.up * height;
            mover.speed = 2.2f;
            cursor += mover.travel;
        }

        static void Spinner()
        {
            var blue = Mat("Moving", 0.2f, 0.45f, 0.7f);
            var box = Step("Spinner", 1.3f, 0.5f, new Vector3(3.4f, 0.35f, 3.4f), blue);
            box.gameObject.isStatic = false;
            box.gameObject.AddComponent<RotatingPlatform>().degreesPerSecond = 30f;
        }

        // ---------- Bezak ----------

        /// <summary>
        /// Zonani tanitadigan yirik shakllar. Yo'lga yaqin tushadiganlari qo'yilmaydi.
        /// </summary>
        static void Decorate(List<Bounds> airspace)
        {
            // Aks holda collider.bounds hali yangilanmagan joyni qaytaradi va bezak yo'lga tushib qoladi.
            Physics.SyncTransforms();
            var parent = new GameObject("Scenery").transform;
            var corridor = route.Select(c =>
            {
                var bounds = c.bounds;
                var mover = c.GetComponent<MovingPlatform>();
                if (mover != null)
                {
                    var end = bounds;
                    end.center += mover.travel;
                    bounds.Encapsulate(end);
                }
                // Sakrash yoyi va kamera uchun joy.
                bounds.Expand(new Vector3(7f, 10f, 7f));
                return bounds;
            }).Append(new Bounds(trunkSpace.center, trunkSpace.size + new Vector3(3f, 2f, 3f)))
                .Concat(airspace).ToArray();

            var materials = new[]
            {
                Mat("SceneBrick", 0.45f, 0.2f, 0.16f), Mat("SceneTank", 0.4f, 0.36f, 0.24f),
                Mat("SceneSteel", 0.45f, 0.18f, 0.1f), Mat("Rock", 0.42f, 0.4f, 0.38f),
                Mat("SceneShack", 0.5f, 0.38f, 0.26f), Mat("Rock", 0.42f, 0.4f, 0.38f)
            };

            var random = new System.Random(7);
            float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);

            for (int zone = 0; zone < zoneStarts.Count; zone++)
            {
                int first = zoneStarts[zone];
                int last = zone + 1 < zoneStarts.Count ? zoneStarts[zone + 1] : route.Count;
                int placed = 0;
                for (int attempt = 0; attempt < 600 && placed < 22; attempt++)
                {
                    var anchor = route[random.Next(first, last)].bounds.center;
                    var offset = Quaternion.Euler(0f, Range(0f, 360f), 0f) * Vector3.forward * Range(9f, 22f);
                    var size = zone switch
                    {
                        0 => new Vector3(Range(4f, 8f), Range(7f, 14f), Range(4f, 8f)),
                        1 => new Vector3(Range(1f, 3f), Range(6f, 16f), Range(1f, 3f)),
                        2 => new Vector3(Range(0.5f, 0.9f), Range(10f, 20f), Range(0.5f, 0.9f)),
                        4 => new Vector3(Range(2.5f, 5f), Range(7f, 15f), Range(2.5f, 5f)),
                        _ => new Vector3(Range(3f, 9f), Range(3f, 7f), Range(3f, 9f))
                    };
                    var position = anchor + offset + Vector3.up * Range(-4f, 3f);
                    if (zone == 0) position.y = Mathf.Max(position.y, size.y * 0.5f);

                    // Burilgan shakl ham sig'ishi uchun diagonal bo'yicha tekshiriladi.
                    bool rocks = zone == 3 || zone == 5;
                    float diagonal = new Vector2(size.x, size.z).magnitude * (rocks ? 1.3f : 1f);
                    var space = new Bounds(position, new Vector3(diagonal, size.y * (rocks ? 1.5f : 1f), diagonal));
                    if (corridor.Any(c => c.Intersects(space))) continue;

                    var box = TestSceneBuilder.Box(parent, $"Scenery_{zone}_{placed}", position, size, materials[zone]);
                    box.transform.rotation = rocks
                        ? Quaternion.Euler(Range(-18f, 18f), Range(0f, 360f), Range(-18f, 18f))
                        : Quaternion.Euler(0f, Range(0f, 90f), 0f);
                    placed++;
                }
            }
        }
    }
}
