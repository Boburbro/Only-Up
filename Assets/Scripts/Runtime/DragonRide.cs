using UnityEngine;

namespace OnlyUp
{
    /// <summary>
    /// Minib uchiladigan ajdarho. Jo'nash maydonchasi oldida kutadi; o'yinchi belgilangan doirada turib
    /// tursa, uni ustiga oladi, dengiz ustidan narigi maydonchaga olib o'tadi va o'zi qaytib keladi.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class DragonRide : MonoBehaviour
    {
        public enum Phase { Waiting, Boarding, Flying, Dismounting, Returning }

        public Collider departure;
        public Collider arrival;
        /// <summary>O'yinchi o'tiradigan joy: ajdarho umurtqasiga bog'langan, qanot bilan birga qimirlaydi.</summary>
        public Transform seat;
        /// <summary>Egarning gavda markaziga nisbatan joyi (ajdarhoning o'z o'lchamida).</summary>
        public Vector3 seatOffset;
        /// <summary>Gavda markazi uchun egri chiziq: kutish joyi, ikki yo'naltiruvchi nuqta, tushirish joyi.</summary>
        public Vector3[] path = new Vector3[4];
        public float flightTime = 9f;
        public float returnTime = 8f;
        public float boardDelay = 0.5f;
        public float boardRadius = 2.2f;
        public float hopTime = 0.8f;
        /// <summary>Qaytishda egri chiziq shuncha yonga chiqadi, shunda yo'lini orqaga takrorlamaydi.</summary>
        public float returnSwing = 18f;

        PlayerMotor motor;
        ThirdPersonCamera orbit;
        Vector3 hopFrom;
        float timer;

        public Phase State { get; private set; } = Phase.Waiting;

        public Vector3 BoardPoint =>
            new Vector3(departure.bounds.center.x, departure.bounds.max.y, departure.bounds.center.z);

        Vector3 LandPoint =>
            new Vector3(arrival.bounds.center.x, arrival.bounds.max.y, arrival.bounds.center.z);

        /// <summary>Parvoz egri chizig'idagi joy, t: 0..1.</summary>
        public Vector3 FlightPoint(float t) => Bezier(path[0], path[1], path[2], path[3], t);

        public Vector3 ReturnPoint(float t)
        {
            Vector3 side = Vector3.Cross(Vector3.up, path[3] - path[0]).normalized * returnSwing;
            return Bezier(path[3], path[2] + side, path[1] + side, path[0], t);
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        Quaternion Forward
        {
            get
            {
                Vector3 flat = path[3] - path[0];
                flat.y = 0f;
                return Quaternion.LookRotation(flat);
            }
        }

        void Start()
        {
            motor = FindAnyObjectByType<PlayerMotor>();
            if (Camera.main != null) orbit = Camera.main.GetComponent<ThirdPersonCamera>();
            transform.SetPositionAndRotation(path[0], Forward);
        }

        void Update()
        {
            if (motor == null) return;
            float dt = Time.deltaTime;
            bool carrying = State == Phase.Boarding || State == Phase.Flying || State == Phase.Dismounting;
            // O'yinchi boshqa joyga ko'chirilsa (qayta boshlash), ajdarho yolg'iz qaytadi.
            if (carrying && motor.State != MotorState.Riding)
            {
                Release();
                // Hali uchib ketmagan bo'lsa, joyida qoladi; aks holda qaytish yo'li boshidan boshlanadi.
                if (State == Phase.Boarding) Begin(Phase.Waiting);
                else Begin(Phase.Returning);
            }

            switch (State)
            {
                case Phase.Waiting:
                    transform.SetPositionAndRotation(path[0] + Vector3.up * Mathf.Sin(Time.time * 2f) * 0.25f, Forward);
                    timer = OnBoardingSpot() ? timer + dt : 0f;
                    if (timer < boardDelay) break;
                    motor.BeginRide();
                    hopFrom = motor.transform.position;
                    if (orbit != null) orbit.ExtraDistance = 5f;
                    Begin(Phase.Boarding);
                    break;
                case Phase.Boarding:
                    timer += dt;
                    if (timer >= hopTime) Begin(Phase.Flying);
                    break;
                case Phase.Flying:
                    timer += dt;
                    Fly(Mathf.SmoothStep(0f, 1f, timer / flightTime), FlightPoint);
                    if (timer < flightTime) break;
                    transform.SetPositionAndRotation(path[3], Forward);
                    hopFrom = seat.position;
                    Begin(Phase.Dismounting);
                    break;
                case Phase.Dismounting:
                    timer += dt;
                    if (timer < hopTime) break;
                    motor.Teleport(LandPoint + Vector3.up * 0.05f);
                    Release();
                    Begin(Phase.Returning);
                    break;
                case Phase.Returning:
                    timer += dt;
                    Fly(Mathf.SmoothStep(0f, 1f, timer / returnTime), ReturnPoint);
                    if (timer >= returnTime) Begin(Phase.Waiting);
                    break;
            }
        }

        // Animatsiya egarni Update'dan keyin siljitadi, kamera esa shundan keyin o'qiydi.
        void LateUpdate()
        {
            if (motor == null || motor.State != MotorState.Riding) return;
            var player = motor.transform;
            if (State == Phase.Boarding) player.position = Hop(hopFrom, seat.position, timer / hopTime);
            else if (State == Phase.Flying) player.position = seat.position;
            else if (State == Phase.Dismounting) player.position = Hop(hopFrom, LandPoint, timer / hopTime);
            else return;
            player.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        }

        static Vector3 Hop(Vector3 from, Vector3 to, float t)
        {
            t = Mathf.Clamp01(t);
            return Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 2f;
        }

        void Fly(float t, System.Func<float, Vector3> curve)
        {
            Vector3 position = curve(t);
            Vector3 ahead = curve(Mathf.Min(t + 0.02f, 1f)) - curve(Mathf.Max(t - 0.02f, 0f));
            Quaternion look = ahead.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(ahead) : transform.rotation;
            transform.SetPositionAndRotation(position,
                Quaternion.RotateTowards(transform.rotation, look, 160f * Time.deltaTime));
        }

        bool OnBoardingSpot()
        {
            if (!motor.IsGrounded) return false;
            Vector3 offset = motor.transform.position - BoardPoint;
            return Mathf.Abs(offset.y) < 0.4f && new Vector2(offset.x, offset.z).magnitude < boardRadius;
        }

        void Begin(Phase next)
        {
            State = next;
            timer = 0f;
        }

        void Release()
        {
            if (orbit != null) orbit.ExtraDistance = 0f;
        }

        void OnDisable() => Release();

        /// <summary>Boshqa o'yinchi minib ketayotganda uning ostiga ko'rsatiladigan nusxa.</summary>
        public GameObject CloneUnder(Transform rider)
        {
            var holder = new GameObject("Mount");
            holder.transform.SetParent(rider, false);
            holder.transform.localScale = transform.localScale;
            holder.transform.localPosition = -Vector3.Scale(seatOffset, transform.localScale);
            Instantiate(transform.Find("Model").gameObject, holder.transform, false);
            return holder;
        }
    }
}
