using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OnlyUp.EditorTools
{
    /// <summary>
    /// Muz ajdarho: modelni ma'lumot faylidan yig'adi va xaritaga uch xil vazifada joylaydi - uzoqda uchib
    /// yuradigan va marrada kutadigan, yo'lni kesib o'tib xalaqit beradigan va minib uchiladigan.
    /// </summary>
    public static class DragonBuilder
    {
        const string DataPath = "Assets/Art/Dragon/ice_dragon.json";
        const float FrameTime = 1f / 24f;
        /// <summary>Modelning o'z o'lchamida gavda o'rtasi.</summary>
        static readonly Vector3 BodyCenter = new Vector3(0f, 2.9f, 0f);
        /// <summary>Modelning o'z o'lchamida egar: qanotlar orasidagi orqa.</summary>
        static readonly Vector3 SaddlePoint = new Vector3(0f, 3.85f, 0.2f);
        const string SaddleBone = "spine.005";

        const float RideScale = 0.75f, StrikeScale = 0.6f;

        [System.Serializable]
        class Data
        {
            public string[] boneNames;
            public int[] boneParents;
            public float[] restPositions, restRotations, bindPoses, vertices, boneWeights;
            public int[] boneIndices, body, wing, claw, mouth;
            public int frameCount;
            public float[] framePositions, frameRotations, frameScales;
        }

        static Data data;
        static Mesh mesh;
        static AnimationClip clip;
        static Material[] skins;

        static Vector3 V(float[] a, int i) => new Vector3(a[i * 3], a[i * 3 + 1], a[i * 3 + 2]);
        static Quaternion Q(float[] a, int i) => new Quaternion(a[i * 4], a[i * 4 + 1], a[i * 4 + 2], a[i * 4 + 3]);

        // ---------- Model ----------

        static void Prepare()
        {
            data = JsonUtility.FromJson<Data>(AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath).text);
            mesh = ArtKit.SaveMesh("IceDragon", BuildMesh);
            clip = SaveClip(BuildClip());
            skins = new[]
            {
                Skin("DragonBody", new Color(0.2f, 0.62f, 0.68f)),
                Skin("DragonWing", new Color(0.11f, 0.24f, 0.45f)),
                Skin("DragonClaw", new Color(0.84f, 0.93f, 0.96f)),
                Skin("DragonMouth", new Color(0.05f, 0.09f, 0.13f))
            };
        }

        static Material Skin(string name, Color color)
        {
            var material = ArtKit.Flat(name, color, 0.35f);
            // Qanot pardasi ba'zi joyda bir qavatli: ikki tomondan ham ko'rinishi kerak.
            material.SetFloat("_Cull", 0f);
            // Uzoqda tuman ichida ham rangi bilinib tursin.
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 0.18f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return material;
        }

        /// <summary>Qirrali (past poligonli) ko'rinish uchun har uchburchak o'z nuqtalariga ega.</summary>
        static Mesh BuildMesh()
        {
            var vertices = new List<Vector3>();
            var weights = new List<BoneWeight>();
            var parts = new[] { data.body, data.wing, data.claw, data.mouth };
            var triangles = new List<int>[parts.Length];

            for (int part = 0; part < parts.Length; part++)
            {
                triangles[part] = new List<int>();
                foreach (int source in parts[part])
                {
                    triangles[part].Add(vertices.Count);
                    vertices.Add(V(data.vertices, source));
                    weights.Add(new BoneWeight
                    {
                        boneIndex0 = data.boneIndices[source * 4], weight0 = data.boneWeights[source * 4],
                        boneIndex1 = data.boneIndices[source * 4 + 1], weight1 = data.boneWeights[source * 4 + 1],
                        boneIndex2 = data.boneIndices[source * 4 + 2], weight2 = data.boneWeights[source * 4 + 2],
                        boneIndex3 = data.boneIndices[source * 4 + 3], weight3 = data.boneWeights[source * 4 + 3]
                    });
                }
            }

            var result = new Mesh { subMeshCount = parts.Length };
            result.SetVertices(vertices);
            for (int part = 0; part < parts.Length; part++) result.SetTriangles(triangles[part], part);
            result.boneWeights = weights.ToArray();
            result.bindposes = Enumerable.Range(0, data.boneNames.Length).Select(bone =>
            {
                var matrix = new Matrix4x4();
                for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    matrix[row, column] = data.bindPoses[bone * 16 + row * 4 + column];
                return matrix;
            }).ToArray();
            result.RecalculateNormals();
            result.RecalculateBounds();
            return result;
        }

        static string BonePath(int bone)
        {
            int parent = data.boneParents[bone];
            return parent < 0 ? data.boneNames[bone] : BonePath(parent) + "/" + data.boneNames[bone];
        }

        static AnimationClip BuildClip()
        {
            var result = new AnimationClip { legacy = true, frameRate = 24f, wrapMode = WrapMode.Loop };
            int bones = data.boneNames.Length;
            for (int bone = 0; bone < bones; bone++)
            {
                string path = BonePath(bone);
                void Curves(string property, string axes, float[] values, int width)
                {
                    for (int axis = 0; axis < width; axis++)
                    {
                        var keys = new Keyframe[data.frameCount];
                        for (int frame = 0; frame < keys.Length; frame++)
                            keys[frame] = new Keyframe(frame * FrameTime,
                                values[(frame * bones + bone) * width + axis]);
                        var curve = new AnimationCurve(keys);
                        for (int key = 0; key < keys.Length; key++) curve.SmoothTangents(key, 0f);
                        result.SetCurve(path, typeof(Transform), $"{property}.{axes[axis]}", curve);
                    }
                }
                Curves("localPosition", "xyz", data.framePositions, 3);
                Curves("localRotation", "xyzw", data.frameRotations, 4);
                Curves("localScale", "xyz", data.frameScales, 3);
            }
            result.EnsureQuaternionContinuity();
            return result;
        }

        static AnimationClip SaveClip(AnimationClip fresh)
        {
            string path = ArtKit.Generated + "/DragonFly.anim";
            fresh.name = "DragonFly";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(fresh, path);
                return fresh;
            }
            EditorUtility.CopySerialized(fresh, existing);
            Object.DestroyImmediate(fresh);
            return existing;
        }

        /// <summary>Yangi ajdarho. Qaytgan obyektning markazi gavda o'rtasida, boshi +Z tomonda.</summary>
        static GameObject Create(Transform parent, string name, float scale, float flapSpeed)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var model = new GameObject("Model", typeof(Animation)).transform;
            model.SetParent(root.transform, false);
            model.localPosition = -BodyCenter;

            var bones = new Transform[data.boneNames.Length];
            for (int i = 0; i < bones.Length; i++) bones[i] = new GameObject(data.boneNames[i]).transform;
            for (int i = 0; i < bones.Length; i++)
            {
                int up = data.boneParents[i];
                bones[i].SetParent(up < 0 ? model : bones[up], false);
                bones[i].localPosition = V(data.restPositions, i);
                bones[i].localRotation = Q(data.restRotations, i);
            }

            var skin = new GameObject("Skin", typeof(SkinnedMeshRenderer)).GetComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(model, false);
            skin.sharedMesh = mesh;
            skin.bones = bones;
            skin.sharedMaterials = skins;
            // Qanot va dum harakatidagi eng chekka nuqtalar ham shu ichida.
            skin.localBounds = new Bounds(new Vector3(0f, 2.9f, -2.4f), new Vector3(14f, 7f, 17f));

            // Sahnada ham uchish holatida tursin.
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localPosition = V(data.framePositions, i);
                bones[i].localRotation = Q(data.frameRotations, i);
                bones[i].localScale = V(data.frameScales, i);
            }

            var animation = model.GetComponent<Animation>();
            animation.AddClip(clip, clip.name);
            animation.clip = clip;
            animation.playAutomatically = true;
            animation.cullingType = AnimationCullingType.AlwaysAnimate;
            // Katta jonivor sekinroq qanot qoqadi.
            root.AddComponent<WingFlap>().speed = flapSpeed;
            root.transform.localScale = Vector3.one * scale;
            return root;
        }

        // ---------- Xaritadagi joylar ----------

        public class Plan
        {
            public Collider Departure, Arrival, Finish;
            public Vector3[] RidePath;
            public Vector3 TreeAxis;
            public readonly List<DragonStrike> Strikes = new List<DragonStrike>();
            /// <summary>Ajdarholar uchadigan bo'shliq: bezaklar shu yerga qo'yilmaydi.</summary>
            public readonly List<Bounds> Airspace = new List<Bounds>();
        }

        /// <summary>Parvoz yo'llarini hisoblaydi. Ajdarholarning o'zi bezaklardan keyin yaratiladi.</summary>
        public static Plan Lay(Transform parent, List<Collider> route, List<int> zoneStarts, Collider departure,
            Collider arrival, Collider finish, Vector3 treeAxis)
        {
            Physics.SyncTransforms();
            var plan = new Plan { Departure = departure, Arrival = arrival, Finish = finish, TreeAxis = treeAxis };

            // Ajdarho maydonchaning oldida kutadi va oxirida narigisining orqasida to'xtaydi: dumi ham,
            // boshi ham platformani teshib o'tmaydi.
            Vector3 from = departure.bounds.center, to = arrival.bounds.center;
            Vector3 along = to - from;
            along.y = 0f;
            along.Normalize();
            Vector3 saddle = (SaddlePoint - BodyCenter) * RideScale;
            var wait = new Vector3(from.x, departure.bounds.max.y + 1f - saddle.y, from.z) + along * 11.5f;
            var drop = new Vector3(to.x, arrival.bounds.max.y + 2f - saddle.y, to.z) - along * 8f;
            plan.RidePath = new[] { wait, wait + along * 14f + Vector3.up * 9f, drop - along * 14f + Vector3.up * 9f, drop };

            var ride = new GameObject("RidePreview").AddComponent<DragonRide>();
            ride.path = plan.RidePath;
            for (int i = 0; i <= 24; i++)
            {
                plan.Airspace.Add(new Bounds(ride.FlightPoint(i / 24f), new Vector3(12f, 8f, 12f)));
                plan.Airspace.Add(new Bounds(ride.ReturnPoint(i / 24f), new Vector3(12f, 8f, 12f)));
            }
            Object.DestroyImmediate(ride.gameObject);
            plan.Airspace.Add(new Bounds(Perch(plan), new Vector3(22f, 14f, 22f)));

            // Xalaqit beradigan ajdarholar: 4- va 5-zonalarning dam olish maydonchalarida.
            foreach (int zone in new[] { 3, 4 })
            {
                var strike = PlaceStrike(parent, route, zoneStarts[zone] + 4, zoneStarts[zone + 1] - 4,
                    plan.Strikes.Count);
                plan.Strikes.Add(strike);
                for (int i = 0; i < 48; i++)
                    plan.Airspace.Add(new Bounds(strike.PointAt(i / 48f), new Vector3(10f, 7f, 10f)));
            }
            return plan;
        }

        /// <summary>Marradagi ajdarho daraxtning qaysi tomonida turadi.</summary>
        static Vector3 Aside(Plan plan) => Quaternion.Euler(0f, 90f, 0f) *
            Vector3.ProjectOnPlane(plan.Arrival.bounds.center - plan.TreeAxis, Vector3.up).normalized;

        static Vector3 Perch(Plan plan) =>
            new Vector3(plan.TreeAxis.x, plan.Finish.bounds.max.y + 2.5f, plan.TreeAxis.z) + Aside(plan) * 19f;

        static DragonStrike PlaceStrike(Transform parent, List<Collider> route, int first, int last, int number)
        {
            var strike = new GameObject($"DragonStrike_{number}").AddComponent<DragonStrike>();
            strike.transform.SetParent(parent, false);
            strike.startDelay = 0.6f - 0.25f * number;

            // Zonaning o'rtasiga yaqin maydonchalar oldin sinaladi.
            var pads = Enumerable.Range(first, last - first).Where(i => route[i].name.EndsWith("_Rest"))
                .OrderBy(i => Mathf.Abs(i - (first + last) / 2));
            // Chiziq avval aynan o'rtadan, keyin qo'shni platformalardan chetroqdan sinaladi.
            var offsets = new List<Vector3> { Vector3.zero };
            foreach (float distance in new[] { 0.7f, 1.4f })
            for (int i = 0; i < 8; i++)
                offsets.Add(Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * distance);

            foreach (int pad in pads)
            foreach (var offset in offsets)
            foreach (float radius in new[] { 20f, 24f, 16f })
            foreach (float lift in new[] { 7f, 11f, -7f, -11f, 4f })
            for (int turn = 0; turn < 16; turn++)
            {
                var step = route[pad];
                strike.target = step;
                strike.radius = radius;
                strike.lift = lift;
                strike.yaw = turn * 22.5f;
                var hit = new Vector3(step.bounds.center.x, step.bounds.max.y + 1.7f, step.bounds.center.z) + offset;
                strike.center = hit - Quaternion.Euler(0f, strike.yaw, 0f) * Vector3.forward * radius;
                if (Fair(strike, route, pad)) return strike;
            }
            throw new System.InvalidOperationException($"{number}-ajdarho uchun bo'sh aylana topilmadi");
        }

        /// <summary>Ajdarho faqat nishon maydonchada turgan o'yinchini urishi va boshqa joyga tegmasligi kerak.</summary>
        static bool Fair(DragonStrike strike, List<Collider> route, int pad)
        {
            const int samples = 240;
            for (int i = 0; i < samples; i++)
            {
                Vector3 body = strike.PointAt(i / (float)samples);
                Vector3 ahead = (strike.PointAt((i + 1f) / samples) - body).normalized;
                Vector3 head = body + ahead * DragonStrike.HeadReach;
                for (int step = 0; step < route.Count; step++)
                {
                    if (step == pad) continue;
                    var bounds = route[step].bounds;
                    var mover = route[step].GetComponent<MovingPlatform>();
                    if (mover != null)
                    {
                        var end = bounds;
                        end.center += mover.travel;
                        bounds.Encapsulate(end);
                    }
                    // Platforma ustida turgan o'yinchining ko'kragi aylanib yuradigan quti.
                    bounds.center += Vector3.up * DragonStrike.ChestHeight;
                    if (Vector3.Distance(bounds.ClosestPoint(body), body) < DragonStrike.BodyRadius + 0.5f ||
                        Vector3.Distance(bounds.ClosestPoint(head), head) < DragonStrike.HeadRadius + 0.5f)
                        return false;
                }
            }
            return true;
        }

        /// <summary>Rejadagi hamma ajdarhoni yaratadi. ArtKit tayyor bo'lgandan keyin chaqiriladi.</summary>
        public static void Populate(Plan plan, List<Collider> route)
        {
            Prepare();
            var parent = new GameObject("Dragons").transform;

            foreach (var strike in plan.Strikes)
            {
                strike.transform.SetParent(parent, true);
                var model = Create(strike.transform, "Dragon", StrikeScale, 1f);
                model.transform.localPosition = Vector3.zero;
                strike.transform.position = strike.PointAt(0.5f);
            }

            var mount = Create(parent, "DragonRide", RideScale, 0.8f);
            mount.transform.position = plan.RidePath[0];
            var ride = mount.AddComponent<DragonRide>();
            ride.departure = plan.Departure;
            ride.arrival = plan.Arrival;
            ride.path = plan.RidePath;
            var bone = mount.GetComponentsInChildren<Transform>().First(t => t.name == SaddleBone);
            var seat = new GameObject("Seat").transform;
            seat.position = mount.transform.TransformPoint(SaddlePoint - BodyCenter);
            seat.SetParent(bone, true);
            ride.seat = seat;
            ride.seatOffset = SaddlePoint - BodyCenter;
            var along = plan.RidePath[3] - plan.RidePath[0];
            along.y = 0f;
            mount.transform.rotation = Quaternion.LookRotation(along);

            Marker(parent, ride.BoardPoint, ride.boardRadius);

            // Xarita atrofida uzoqdan aylanib yuradigan ikkita ajdarho.
            var area = route[0].bounds;
            foreach (var step in route) area.Encapsulate(step.bounds);
            float outer = new Vector2(area.extents.x, area.extents.z).magnitude + 14f;
            Circle(parent, "DragonSky_0", 1.5f, new Vector3(area.center.x, 125f, area.center.z), outer, 5f, 40f);
            Circle(parent, "DragonSky_1", 1.1f, new Vector3(area.center.x, 245f, area.center.z), outer * 0.8f, -6f, 200f);

            // Marrada kutadigan ajdarho: daraxt yonida, o'yinchi tomonga qarab havoda turadi.
            Vector3 aside = Aside(plan);
            Vector3 perch = Perch(plan);
            float face = Quaternion.LookRotation(-aside).eulerAngles.y;
            // Radiusi nol Cruiser joyida turib tebranadi va startAngle - 90 tomonga qaraydi.
            var host = Circle(parent, "DragonFinish", 1.3f, perch, 0f, 0f, face - 90f);
            host.bobHeight = 0.7f;
            host.roll = 0f;
            host.transform.SetPositionAndRotation(perch, Quaternion.Euler(0f, face, 0f));
        }

        static Cruiser Circle(Transform parent, string name, float scale, Vector3 center, float radius, float speed,
            float startAngle)
        {
            var dragon = Create(parent, name, scale, 0.65f);
            var cruiser = dragon.AddComponent<Cruiser>();
            cruiser.center = center;
            cruiser.radius = radius;
            cruiser.degreesPerSecond = speed;
            cruiser.startAngle = startAngle;
            cruiser.bobHeight = 2f;
            cruiser.bobSpeed = 0.5f;
            cruiser.roll = 6f;
            dragon.transform.position = center + Quaternion.Euler(0f, startAngle, 0f) * Vector3.forward * radius;
            return cruiser;
        }

        /// <summary>Ajdarhoga minish doirasi: maydonchadagi yorug' halqa.</summary>
        static void Marker(Transform parent, Vector3 center, float radius)
        {
            var glow = ArtKit.Flat("DragonMarker", new Color(0.45f, 0.95f, 1f));
            glow.EnableKeyword("_EMISSION");
            glow.SetColor("_EmissionColor", new Color(0.3f, 0.9f, 1f) * 1.4f);
            glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            var ring = new GameObject("BoardMarker").transform;
            ring.SetParent(parent, false);
            const int pieces = 24;
            for (int i = 0; i < pieces; i++)
            {
                var turn = Quaternion.Euler(0f, i * 360f / pieces, 0f);
                ArtKit.Block(ring, "Mark", center + turn * Vector3.forward * radius + Vector3.up * 0.03f,
                    new Vector3(radius * 0.19f, 0.05f, 0.16f), turn, glow);
            }
        }
    }
}
