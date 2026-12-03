using UnityEngine;

namespace OnlyUp
{
    /// <summary>
    /// Zanjir rejimi: ikki o'yinchi bir-biriga bog'langan. Har kim o'z personajini o'zi hisoblaydi:
    /// zanjir tarang bo'lsa, sherik tomonga o'z ulushicha tortiladi. Ikkala tomonning ulushi yig'indisi bir.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class ChainRun : MonoBehaviour
    {
        public const float Length = 6f;
        /// <summary>Bundan uzoqqa ajralsa (qayta boshlash, dengizga tushish), tepadagi sherigining yoniga o'tadi.</summary>
        public const float SnapDistance = 16f;
        /// <summary>Batutda sakraganda zanjir shuncha soniya bo'sh turadi.</summary>
        const float BounceTime = 2.5f;
        /// <summary>Ajdarhodan tushgan o'yinchi sherigi yetib kelishini shuncha soniya kutadi.</summary>
        const float RideGrace = 4f;
        const float Stiffness = 10f;
        const float BounceSpeed = 8.5f;
        const int Links = 22;

        GameSession session;
        Net.MultiplayerGame game;
        Transform[] links;
        float free, grace;
        bool carried;

        /// <summary>Zanjir tarang: o'yinchi hozir tortilyapti.</summary>
        public bool Taut { get; private set; }
        public bool ChainVisible => links != null && links[0].gameObject.activeSelf;

        public void Configure(GameSession newSession) => session = newSession;

        /// <summary>Sherik yoki bo'lmasa null.</summary>
        public Net.RemoteAvatar Partner
        {
            get
            {
                var room = Net.NetRoom.Current;
                if (room == null || !room.IsChain) return null;
                if (game == null) game = GetComponent<Net.MultiplayerGame>();
                if (game == null) return null;
                foreach (var avatar in game.Avatars.Values)
                    if (avatar != null && avatar.Pose.Round == room.Round) return avatar;
                return null;
            }
        }

        /// <summary>
        /// Tarang zanjirda mening ulushim: 0 - qimirlamayman, 1 - butunlay men tortilaman.
        /// Qirraga osilgan ushlab qoladi, yerda turgan havodagidan mustahkamroq.
        /// </summary>
        public static float Share(MotorState me, MotorState partner)
        {
            bool iHold = me == MotorState.Hanging || me == MotorState.Climbing;
            bool theyHold = partner == MotorState.Hanging || partner == MotorState.Climbing;
            if (iHold) return 0f;
            if (theyHold) return 1f;
            bool iStand = me == MotorState.Grounded, theyStand = partner == MotorState.Grounded;
            if (iStand == theyStand) return 0.5f;
            return iStand ? 0.25f : 0.75f;
        }

        void Update()
        {
            Taut = false;
            var room = Net.NetRoom.Current;
            var partner = Partner;
            if (room == null || partner == null || !room.Racing || session.Out || session.Motor == null)
            {
                free = grace = 0f;
                carried = false;
                return;
            }
            var motor = session.Motor;
            float dt = Time.deltaTime;
            var pose = partner.Pose;
            if (motor.State == MotorState.Riding)
            {
                grace = RideGrace;
                return;
            }
            if (pose.State == MotorState.Riding)
            {
                carried = true;
                return;
            }
            if (motor.IsBouncing || (pose.State == MotorState.Airborne && pose.Velocity.y > BounceSpeed))
                free = BounceTime;
            free -= dt;
            grace -= dt;

            Vector3 mine = motor.transform.position, theirs = partner.transform.position;
            Vector3 toward = theirs - mine;
            float distance = toward.magnitude;
            if (grace > 0f || session.Finished) return;
            // Sherik ajdarhoda uchib o'tgan bo'lsa, zanjir meni ham olib o'tadi.
            if (carried)
            {
                carried = false;
                if (distance > Length)
                {
                    Join(theirs);
                    return;
                }
            }
            if (free > 0f || distance <= Length) return;
            if (distance > SnapDistance)
            {
                bool higher = mine.y > theirs.y + 0.5f ||
                              (Mathf.Abs(mine.y - theirs.y) <= 0.5f && room.LocalId > partner.Id);
                if (higher) Join(theirs);
                return;
            }
            Taut = true;
            float share = Share(motor.State, pose.State);
            if (share <= 0f) return;
            toward /= distance;
            motor.Tether(toward * ((distance - Length) * share * Mathf.Min(1f, Stiffness * dt)), toward, share);
        }

        void Join(Vector3 position) => session.Motor.Teleport(position + Vector3.up * 0.3f);

        void LateUpdate()
        {
            var partner = Partner;
            Draw(partner != null, partner != null ? partner.transform.position : default);
        }

        /// <summary>Ikki o'yinchining beli orasidagi halqalar; bo'sh zanjir o'rtasi osilib turadi.</summary>
        void Draw(bool shown, Vector3 other)
        {
            if (links == null)
            {
                if (!shown) return;
                Build();
            }
            Vector3 from = session.Motor.transform.position + Vector3.up * 0.95f;
            Vector3 to = other + Vector3.up * 0.95f;
            float sag = Mathf.Clamp((Length - Vector3.Distance(from, to)) * 0.25f, 0f, 0.8f);
            Vector3 previous = from;
            for (int i = 0; i < links.Length; i++)
            {
                links[i].gameObject.SetActive(shown);
                if (!shown) continue;
                float t = (i + 1f) / links.Length;
                Vector3 next = Vector3.Lerp(from, to, t) + Vector3.down * (sag * 4f * t * (1f - t));
                Vector3 step = next - previous;
                float size = step.magnitude;
                if (size > 0.001f)
                    links[i].SetPositionAndRotation(previous + step * 0.5f,
                        Quaternion.LookRotation(step) * Quaternion.Euler(0f, 0f, i % 2 * 90f));
                links[i].localScale = new Vector3(0.16f, 0.045f, size * 0.8f);
                previous = next;
            }
        }

        void Build()
        {
            var material = Resources.Load<Material>("Chain/ChainMetal");
            var root = new GameObject("Chain").transform;
            links = new Transform[Links];
            for (int i = 0; i < Links; i++)
            {
                var link = GameObject.CreatePrimitive(PrimitiveType.Cube);
                link.name = "Link";
                var collider = link.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                link.GetComponent<Renderer>().sharedMaterial = material;
                link.transform.SetParent(root, false);
                links[i] = link.transform;
            }
        }

        void OnDestroy()
        {
            if (links != null && links[0] != null) Destroy(links[0].parent.gameObject);
        }
    }
}
