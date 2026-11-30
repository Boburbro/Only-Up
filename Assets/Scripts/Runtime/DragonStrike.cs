using UnityEngine;

namespace OnlyUp
{
    /// <summary>
    /// Aylana bo'ylab uchadigan va har aylanishda bir marta yo'ldagi maydoncha ustidan o'tadigan ajdarho.
    /// Yo'liga tushgan o'yinchini uchirib yuboradi. Davri o'zgarmas va uzoqdan ko'rinadi, shuning uchun
    /// uni kutib o'tkazib yuborish mumkin. Obyekt markazi ajdarho gavdasining o'rtasida.
    /// </summary>
    public class DragonStrike : MonoBehaviour
    {
        public const float BodyRadius = 2f;
        public const float HeadRadius = 1.1f;
        /// <summary>Boshning gavda markazidan oldinga masofasi.</summary>
        public const float HeadReach = 2.6f;
        /// <summary>Personajning urilish nuqtasi oyog'idan shuncha tepada.</summary>
        public const float ChestHeight = 0.9f;

        public Collider target;
        public Vector3 center;
        public float radius = 20f;
        /// <summary>Zarba nuqtasining qarshisida shuncha balandda uchadi.</summary>
        public float lift = 6f;
        /// <summary>Aylananing zarba nuqtasiga qaragan yo'nalishi, gradus.</summary>
        public float yaw;
        public float period = 12f;
        /// <summary>Boshlanishda birinchi zarbagacha o'tadigan davr ulushi.</summary>
        public float startDelay = 0.6f;
        public float knockSpeed = 9f;
        public float knockUp = 6f;

        PlayerMotor motor;
        double elapsed;
        float cooldown;

        public event System.Action Struck;

        /// <summary>O'yinchi necha marta urilgan.</summary>
        public int Hits { get; private set; }

        /// <summary>Maydoncha ustidan keyingi o'tishgacha qolgan soniya.</summary>
        public float TimeToStrike => (float)((1.0 - Phase) * period);

        double Phase
        {
            get
            {
                double turns = elapsed / period + 1.0 - startDelay;
                return turns - System.Math.Floor(turns);
            }
        }

        /// <summary>Aylananing berilgan ulushidagi joy; 0 va 1 zarba nuqtasi.</summary>
        public Vector3 PointAt(float turn)
        {
            float angle = turn * Mathf.PI * 2f;
            var local = new Vector3(Mathf.Sin(angle) * radius, lift * (1f - Mathf.Cos(angle)) * 0.5f,
                Mathf.Cos(angle) * radius);
            return center + Quaternion.Euler(0f, yaw, 0f) * local;
        }

        void Start()
        {
            motor = FindAnyObjectByType<PlayerMotor>();
            Place();
        }

        void Update()
        {
            // Ko'p o'yinchili o'yinda hammada ajdarho bir joyda bo'lishi uchun umumiy soat olinadi.
            elapsed = WorldClock.Shared?.Invoke() ?? elapsed + Time.deltaTime;
            cooldown -= Time.deltaTime;
            Place();
            TryHit();
        }

        void Place()
        {
            float turn = (float)Phase;
            Vector3 position = PointAt(turn);
            Vector3 ahead = PointAt(turn + 0.01f) - position;
            // Burilayotgan tomoniga biroz yonboshlaydi.
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(ahead) * Quaternion.Euler(0f, 0f, -12f));
        }

        void TryHit()
        {
            if (motor == null || cooldown > 0f || motor.State == MotorState.Riding) return;
            Vector3 chest = motor.transform.position + Vector3.up * ChestHeight;
            Vector3 head = transform.position + transform.forward * HeadReach;
            if ((chest - transform.position).sqrMagnitude > BodyRadius * BodyRadius &&
                (chest - head).sqrMagnitude > HeadRadius * HeadRadius)
                return;

            Vector3 push = transform.forward;
            push.y = 0f;
            motor.Knockback(push.normalized * knockSpeed + Vector3.up * knockUp);
            cooldown = 2f;
            Hits++;
            Struck?.Invoke();
        }
    }
}
