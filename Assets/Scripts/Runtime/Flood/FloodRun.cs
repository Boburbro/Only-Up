using System.Collections.Generic;
using UnityEngine;

namespace OnlyUp
{
    /// <summary>
    /// Flood rejimi sahnada: ko'tarilayotgan suv, yo'ldagi muz kristallari va cho'kish.
    /// Hammasi o'yin boshida koddan yaratiladi, xarita sahnasi o'zgarmaydi.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class FloodRun : MonoBehaviour
    {
        /// <summary>Personajning cho'kish nuqtasi oyog'idan shuncha tepada.</summary>
        public const float ChestHeight = 0.9f;
        public const float PickRadius = 1.4f;
        /// <summary>Kristallar orasidagi eng kam balandlik farqi.</summary>
        const float CrystalSpacing = 22f;
        const float FirstCrystal = 8f;
        const float AskInterval = 0.5f;

        GameSession session;
        FloodState local = new FloodState();
        Transform water;
        float seaLevel = -6.9f;
        float askTimer;
        readonly List<Transform> crystals = new List<Transform>();
        readonly List<Vector3> places = new List<Vector3>();

        public FloodState State => Room != null ? Room.Flood : local;
        Net.NetRoom Room => session.Multiplayer ? Net.NetRoom.Current : null;
        public IReadOnlyList<Vector3> Crystals => places;
        public float WaterLevel { get; private set; }
        public bool WaterVisible => water != null && water.gameObject.activeSelf;
        /// <summary>Suv bilan o'yinchi ko'kragi orasi; manfiy bo'lsa cho'kkan.</summary>
        public float Gap => session.Motor.transform.position.y + ChestHeight - WaterLevel;

        /// <summary>Suv va kristallar vaqti: start berilgandan beri soniya.</summary>
        public double Clock
        {
            get
            {
                var room = Room;
                if (room == null) return session.PlayTime;
                return room.Racing ? room.Time - room.RaceStart : 0.0;
            }
        }

        public void Configure(GameSession newSession) => session = newSession;

        void Start()
        {
            BuildWater();
            BuildCrystals();
            if (Room != null) Room.CrystalReach = CanReach;
            Refresh();
        }

        void OnDestroy()
        {
            if (Net.NetRoom.Current != null && Net.NetRoom.Current.CrystalReach == CanReach)
                Net.NetRoom.Current.CrystalReach = null;
        }

        void BuildWater()
        {
            var material = Resources.Load<Material>("Flood/FloodWater");
            var sea = FindAnyObjectByType<SeaDrift>();
            GameObject surface;
            if (sea != null)
            {
                seaLevel = sea.GetComponent<Renderer>().bounds.max.y;
                surface = Instantiate(sea.gameObject);
            }
            else
            {
                surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
                surface.transform.position = new Vector3(0f, seaLevel - 0.1f, 0f);
                surface.transform.localScale = new Vector3(4000f, 0.2f, 4000f);
            }
            surface.name = "FloodWater";
            foreach (var collider in surface.GetComponentsInChildren<Collider>()) Destroy(collider);
            surface.GetComponent<Renderer>().sharedMaterial = material;
            water = surface.transform;
        }

        /// <summary>Kristallar yo'ldagi qimirlamaydigan platformalarga, hammada bir xil tartibda qo'yiladi.</summary>
        void BuildCrystals()
        {
            var route = FindAnyObjectByType<CourseRoute>();
            if (route == null) return;
            var material = Resources.Load<Material>("Flood/IceCrystal");
            var mesh = Octahedron();
            var root = new GameObject("IceCrystals").transform;
            float start = session.Motor.transform.position.y;
            float next = FirstCrystal;
            for (int i = 0; i < route.steps.Length - 1 && places.Count < FloodState.MaxCrystals; i++)
            {
                var step = route.steps[i];
                if (step.GetComponentInParent<CarryingSurface>() != null || step.GetComponent<BouncePad>() != null)
                    continue;
                var bounds = step.bounds;
                if (bounds.max.y - start < next) continue;
                var place = new Vector3(bounds.center.x, bounds.max.y + 1.1f, bounds.center.z);
                next = bounds.max.y - start + CrystalSpacing;

                var crystal = new GameObject($"IceCrystal_{places.Count}", typeof(MeshFilter), typeof(MeshRenderer));
                crystal.transform.SetParent(root, false);
                crystal.transform.position = place;
                crystal.transform.localScale = new Vector3(0.35f, 0.55f, 0.35f);
                crystal.GetComponent<MeshFilter>().sharedMesh = mesh;
                crystal.GetComponent<MeshRenderer>().sharedMaterial = material;
                crystals.Add(crystal.transform);
                places.Add(place);
            }
        }

        static Mesh Octahedron()
        {
            Vector3[] tips = { Vector3.up, Vector3.down };
            Vector3[] ring = { Vector3.right, Vector3.back, Vector3.left, Vector3.forward };
            var points = new List<Vector3>();
            foreach (var tip in tips)
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = ring[i], b = ring[(i + 1) % 4];
                    points.Add(tip);
                    points.Add(tip.y > 0f ? a : b);
                    points.Add(tip.y > 0f ? b : a);
                }
            var triangles = new int[points.Count];
            for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
            var mesh = new Mesh { name = "Crystal" };
            mesh.SetVertices(points);
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>Xona egasi mijozning so'rovini tekshiradi: u kristalga haqiqatan yaqinmi.</summary>
        bool CanReach(int index, Vector3 feet) =>
            index >= 0 && index < places.Count &&
            // Holat sekundiga 15 marta keladi, shuning uchun chegara kengroq.
            (feet + Vector3.up * ChestHeight - places[index]).sqrMagnitude < 36f;

        void LateUpdate()
        {
            Refresh();
            if (!session.IsFlood || session.Out || session.Finished || session.WaitingForStart) return;
            if (Gap < 0f)
            {
                session.Drown();
                return;
            }
            Collect();
        }

        void Refresh()
        {
            bool on = session.IsFlood;
            WaterLevel = seaLevel + (on ? State.Rise(Clock) : 0f);
            if (water == null) return;
            water.gameObject.SetActive(on);
            // Dengiz bilan bir tekislikda miltillamasligi uchun biroz tepada.
            water.position = new Vector3(water.position.x, WaterLevel - 0.08f, water.position.z);
            for (int i = 0; i < crystals.Count; i++)
            {
                bool shown = on && !State.IsTaken(i);
                crystals[i].gameObject.SetActive(shown);
                if (!shown) continue;
                crystals[i].SetPositionAndRotation(places[i] + Vector3.up * (Mathf.Sin(Time.time * 2f + i) * 0.15f),
                    Quaternion.Euler(0f, Time.time * 90f + i * 40f, 0f));
            }
        }

        void Collect()
        {
            askTimer -= Time.deltaTime;
            if (session.Paused && !session.Multiplayer) return;
            Vector3 chest = session.Motor.transform.position + Vector3.up * ChestHeight;
            for (int i = 0; i < places.Count; i++)
            {
                if (State.IsTaken(i) || (chest - places[i]).sqrMagnitude > PickRadius * PickRadius) continue;
                var room = Room;
                if (room == null)
                {
                    if (local.Take(i, Clock)) Picked();
                }
                else if (askTimer <= 0f)
                {
                    askTimer = AskInterval;
                    room.TakeCrystal(i);
                    Picked();
                }
                return;
            }
        }

        void Picked()
        {
            if (GameAudio.Current != null) GameAudio.Current.PlayClick();
        }

        /// <summary>Yolg'iz o'yinda qaytadan boshlash: suv pastga tushadi, kristallar joyiga qaytadi.</summary>
        public void ResetLocal()
        {
            local.Reset();
            Refresh();
        }
    }
}
