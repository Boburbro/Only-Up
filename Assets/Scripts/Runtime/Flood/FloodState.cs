namespace OnlyUp
{
    /// <summary>
    /// Suv toshqini holati: suv qachondan qancha ko'tarilgani va qaysi muz kristallari olingani.
    /// Vaqt poyga (yoki yolg'iz o'yin) boshidan soniyada. Xonada buni faqat xona egasi o'zgartiradi.
    /// </summary>
    public class FloodState
    {
        /// <summary>Boshlanishdan suv qimirlaguncha o'tadigan soniya.</summary>
        public const float Delay = 30f;
        /// <summary>Suvning ko'tarilish tezligi, m/s.</summary>
        public const float Speed = 0.4f;
        /// <summary>Bitta muz kristali suvni shuncha soniya to'xtatadi.</summary>
        public const float FreezeTime = 10f;
        public const int MaxCrystals = 64;

        /// <summary>Olingan kristallar: har biri bitta bit.</summary>
        public ulong Taken;
        /// <summary>Olingan kristallar bergan jami muzlash vaqti.</summary>
        public float Granted;
        /// <summary>Suv shu vaqtgacha muzlab turadi.</summary>
        public double FreezeUntil;

        public bool IsTaken(int index) => (Taken & (1UL << index)) != 0;

        public int TakenCount
        {
            get
            {
                int count = 0;
                for (ulong bits = Taken; bits != 0; bits &= bits - 1) count++;
                return count;
            }
        }

        public bool Take(int index, double now)
        {
            if (index < 0 || index >= MaxCrystals || IsTaken(index)) return false;
            Taken |= 1UL << index;
            // Muzlab turgan suvga yangi kristal vaqt qo'shadi.
            FreezeUntil = System.Math.Max(FreezeUntil, now) + FreezeTime;
            Granted += FreezeTime;
            return true;
        }

        public float FreezeLeft(double now) => (float)System.Math.Max(0.0, FreezeUntil - now);

        /// <summary>Suv boshlang'ich sathidan qancha ko'tarilgan.</summary>
        public float Rise(double now) =>
            (float)System.Math.Max(0.0, now - (Granted - FreezeLeft(now)) - Delay) * Speed;

        /// <summary>Suv qimirlay boshlaguncha qolgan soniya (muzlash hisobga olinmaydi).</summary>
        public float DelayLeft(double now) =>
            (float)System.Math.Max(0.0, Delay - (now - (Granted - FreezeLeft(now))));

        public void Reset()
        {
            Taken = 0;
            Granted = 0f;
            FreezeUntil = 0.0;
        }
    }
}
