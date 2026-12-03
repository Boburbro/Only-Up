using UnityEngine;

namespace OnlyUp
{
    /// <summary>Bitta o'yin: balandlik, vaqt, pauza, saqlash va marra.</summary>
    public class GameSession : MonoBehaviour
    {
        /// <summary>Menyu "Davom etish" bosilganda true qiladi.</summary>
        public static bool ContinueRequested;
        /// <summary>Menyuda Flood rejimi tanlangan. Xonada rejimni xona egasi tanlaydi.</summary>
        public static bool FloodRequested;

        [SerializeField] PlayerMotor motor;
        [SerializeField] ThirdPersonCamera orbit;
        [SerializeField] Collider finish;
        [SerializeField] float autoSaveInterval = 1f;

        PlayerInputReader input;
        Vector3 spawn;
        Vector3 roomSpawn;
        float spawnYaw;
        SaveData lastSafe;
        float saveTimer;
        float boardTimer;
        bool dirty;
        /// <summary>O'yin davomida reytingga shuncha soniyada bir yuboriladi (brauzer oynasi yopilsa ham qoladi).</summary>
        const float BoardInterval = 30f;

        public PlayerMotor Motor => motor;
        public float Height => Mathf.Max(0f, motor.transform.position.y - spawn.y);
        /// <summary>Marra balandligi: marraga yetgan hammaning natijasi shu songa teng.</summary>
        public float SummitHeight => finish != null ? finish.bounds.max.y - spawn.y : float.MaxValue;
        public float PlayTime { get; private set; }
        public bool Paused { get; private set; }
        public bool Finished { get; private set; }
        /// <summary>Xonada o'ynalyaptimi: unda pauza vaqtni to'xtatmaydi va o'yin saqlanmaydi.</summary>
        public bool Multiplayer { get; private set; }
        bool hadPointerLock;
        Net.NetRoom race;
        bool soloFlood;
        FloodRun flood;

        /// <summary>Suv ko'tarilayotgan rejim.</summary>
        public bool IsFlood => race != null ? race.IsFlood : soloFlood;
        /// <summary>Ikki o'yinchi zanjir bilan bog'langan.</summary>
        public bool IsChain => race != null && race.IsChain;
        public ChainRun Chain { get; private set; }
        /// <summary>Zanjirdagi sherik cho'kkani uchun yutqazildi.</summary>
        public bool PartnerDrowned { get; private set; }
        /// <summary>Natija shaxsiy rekord va reytingga yoziladimi.</summary>
        bool Ranked => !Assisted && !IsFlood && !IsChain;
        public FloodRun Flood => flood;
        /// <summary>O'yinchi cho'kdi: bu poygada endi qatnashmaydi.</summary>
        public bool Drowned { get; private set; }
        /// <summary>Flood poygasida boshqa o'yinchi birinchi bo'lib marraga yetdi.</summary>
        public bool Beaten { get; private set; }
        /// <summary>Mag'lubiyat: o'yinchi endi yurmaydi.</summary>
        public bool Out => Drowned || Beaten;

        /// <summary>Yashirin kod ishlatilgan: bu o'yin natijasi rekord va reytingga yozilmaydi.</summary>
        public bool Assisted { get; private set; }
        /// <summary>Xonada start hali berilmagan yoki sanoq ketyapti.</summary>
        public bool WaitingForStart => race != null && !race.Racing;
        /// <summary>Xonada hamma "tayyor" bo'lishi kutilyapti: kursor bo'sh turadi.</summary>
        public bool InLobby => race != null && race.InLobby;
        /// <summary>Shu o'yin tegishli bo'lgan poyga raqami.</summary>
        public byte Round { get; private set; }

        public event System.Action<bool> PauseChanged;
        public event System.Action ReachedFinish;
        public event System.Action Lost;
        /// <summary>Xona egasi yangi poyga ochdi va o'yinchi boshlanishga qaytdi.</summary>
        public event System.Action RaceReset;

        public void Configure(PlayerMotor newMotor, ThirdPersonCamera newOrbit, Collider newFinish)
        {
            motor = newMotor;
            orbit = newOrbit;
            finish = newFinish;
        }

        string MapName => gameObject.scene.name;

        void Awake() => Multiplayer = Net.NetRoom.Current != null;

        void Start()
        {
            Time.timeScale = 1f;
            input = motor.GetComponent<PlayerInputReader>();
            spawn = motor.transform.position;
            spawnYaw = motor.transform.eulerAngles.y;
            // Esc va kursorni endi pauza menyusi boshqaradi.
            if (orbit != null)
            {
                orbit.HandlesCursorKeys = false;
                orbit.LockCursor(true);
            }

            soloFlood = !Multiplayer && FloodRequested;
            FloodRequested = false;
            var saved = !Multiplayer && !soloFlood && ContinueRequested && SaveSystem.HasSaveFor(MapName)
                ? SaveSystem.Read()
                : null;
            ContinueRequested = false;
            if (saved != null)
            {
                lastSafe = saved;
                PlayTime = saved.time;
                Assisted = saved.assisted;
                Finished = saved.finished;
                Place(saved.position, saved.yaw);
            }
            // Oldingi reytingdagi marra vaqti yangi jadvalga o'tadi.
            int legacy = PlayerPrefs.GetInt(Leaderboard.LegacyTimeKey, 0);
            if (legacy > 0 && finish != null) Leaderboard.Record(SummitHeight, legacy / 1000f);
            if (Multiplayer) JoinRoom(Net.NetRoom.Current);
            if (soloFlood || Multiplayer)
            {
                flood = gameObject.AddComponent<FloodRun>();
                flood.Configure(this);
            }
            if (Multiplayer)
            {
                Chain = gameObject.AddComponent<ChainRun>();
                Chain.Configure(this);
            }
            gameObject.AddComponent<CheatCode>();
            GameSettings.Apply();
        }

        void JoinRoom(Net.NetRoom room)
        {
            // O'yinchilar boshlanishda bir-birining ichida turmasligi uchun yonma-yon qo'yiladi.
            float side = ((int)(room.LocalId % 4) - 1.5f) * 0.9f;
            roomSpawn = spawn + Quaternion.Euler(0f, spawnYaw, 0f) * new Vector3(side, 0f, 0f);
            Place(roomSpawn, spawnYaw);
            race = room;
            Round = room.Round;
            input.Frozen = !room.Racing;
            if (room.InLobby && orbit != null) orbit.LockCursor(false);
            gameObject.AddComponent<Net.MultiplayerGame>().Configure(room, this);
        }

        void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            // F ham pauza qiladi: brauzer Esc'ni kursorni bo'shatish yoki to'liq ekrandan chiqish uchun o'zi olib qo'yadi.
            if ((keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.fKey.wasPressedThisFrame)) ||
                (pad != null && pad.startButton.wasPressedThisFrame))
            {
                SetPaused(!Paused);
                return;
            }
            if (!Out) KeepPointerLocked();
            if (Paused && !Multiplayer) return;
            if (race != null)
            {
                FollowRace();
                if (WaitingForStart) return;
                if (race.IsFlood && race.HasWinner && race.Winner != race.LocalId && !Out && !Finished)
                    Lose(false);
                if (race.IsFlood && race.IsChain && !Out && !Finished && Chain != null &&
                    Chain.Partner != null && Chain.Partner.Pose.Drowned)
                {
                    PartnerDrowned = true;
                    Lose(false);
                }
            }
            if (Out) return;

            // Poygada vaqt hammada bir xil bo'lishi uchun xona soatidan olinadi.
            if (!Finished)
                PlayTime = race != null ? (float)(race.Time - race.RaceStart) : PlayTime + Time.deltaTime;
            // Flood va zanjir natijasi oddiy rekordlarga qo'shilmaydi.
            if (Ranked) SaveSystem.SubmitHeight(Height);
            CheckFinish();
            TrackBoard();

            saveTimer += Time.deltaTime;
            if (IsSafeToSave())
            {
                lastSafe = new SaveData { position = motor.transform.position, yaw = motor.transform.eulerAngles.y };
                dirty = true;
            }
            if (dirty && saveTimer >= autoSaveInterval) Save();
        }

        /// <summary>
        /// Reyting uchun: yerda turib yetilgan eng baland nuqta va unga ketgan vaqt. Havodagi balandlik
        /// (sakrash, batut, ajdarho) hisoblanmaydi. Marra balandligi faqat marraga yetganda yoziladi.
        /// </summary>
        void TrackBoard()
        {
            if (!Finished && Ranked && motor.IsGrounded)
                Leaderboard.Record(Mathf.Min(Height, SummitHeight - 0.1f), PlayTime);
            if ((boardTimer += Time.unscaledDeltaTime) < BoardInterval) return;
            boardTimer = 0f;
            Leaderboard.Flush();
        }

        void FollowRace()
        {
            if (race.Round != Round)
            {
                Round = race.Round;
                SetPaused(false);
                PlayTime = 0f;
                Finished = false;
                Assisted = false;
                Revive();
                Place(roomSpawn, spawnYaw);
                if (orbit != null) orbit.LockCursor(false);
                hadPointerLock = false;
                RaceReset?.Invoke();
            }
            bool frozen = !race.Racing;
            // Start berilganda kursor qulflanadi (brauzer rad etsa, ekranni bosish kifoya).
            if (input.Frozen && !frozen && !Paused && orbit != null) orbit.LockCursor(true);
            input.Frozen = frozen;
        }

        /// <summary>
        /// Faqat qimirlamaydigan sirt ustida turilgan joy saqlanadi: havoda, qirrada,
        /// harakatlanuvchi platformada yoki batutda saqlansa, qaytganda yiqilib ketish mumkin.
        /// </summary>
        bool IsSafeToSave()
        {
            if (!motor.IsGrounded) return false;
            if (!Physics.Raycast(motor.transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 0.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false;
            return hit.collider.GetComponentInParent<CarryingSurface>() == null &&
                   hit.collider.GetComponent<BouncePad>() == null;
        }

        /// <summary>
        /// Brauzer kursorni faqat bosishdan keyin qulflaydi va Esc bosilganda o'zi bo'shatadi
        /// (bu tugma o'yinga yetib kelmasligi mumkin).
        /// </summary>
        void KeepPointerLocked()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Paused || InLobby || UI.TouchControls.Needed || orbit == null) { hadPointerLock = false; return; }
            if (Cursor.lockState == CursorLockMode.Locked) hadPointerLock = true;
            else if (hadPointerLock) { hadPointerLock = false; SetPaused(true); }
            else if (UnityEngine.InputSystem.Mouse.current?.leftButton.wasPressedThisFrame == true)
                orbit.LockCursor(true);
#endif
        }

        public void Save()
        {
            // Xonadagi natija yolg'iz o'yindagi saqlovning ustiga yozilmaydi.
            // Flood o'yini saqlanmaydi va oddiy o'yin saqlovini buzmaydi.
            if (Multiplayer || soloFlood || lastSafe == null) return;
            lastSafe.map = MapName;
            lastSafe.time = PlayTime;
            lastSafe.finished = Finished;
            lastSafe.assisted = Assisted;
            SaveSystem.Write(lastSafe);
            saveTimer = 0f;
            dirty = false;
        }

        void CheckFinish()
        {
            if (Finished || finish == null || !motor.IsGrounded) return;
            if (!Physics.Raycast(motor.transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 0.6f) ||
                hit.collider != finish)
                return;
            Finished = true;
            if (Ranked)
            {
                SaveSystem.SubmitFinishTime(PlayTime);
                Leaderboard.Record(SummitHeight, PlayTime);
            }
            lastSafe = new SaveData { position = motor.transform.position, yaw = motor.transform.eulerAngles.y };
            Save();
            Leaderboard.Flush();
            ReachedFinish?.Invoke();
        }

        /// <summary>Suv o'yinchiga yetdi.</summary>
        public void Drown()
        {
            if (IsFlood && !Out && !Finished) Lose(true);
        }

        void Lose(bool drowned)
        {
            if (drowned) Drowned = true;
            else Beaten = true;
            input.Frozen = true;
            motor.enabled = false;
            if (orbit != null) orbit.LockCursor(false);
            hadPointerLock = false;
            Lost?.Invoke();
        }

        void Revive()
        {
            if (!Out) return;
            Drowned = Beaten = PartnerDrowned = false;
            motor.enabled = true;
            input.Frozen = false;
        }

        public void SetPaused(bool paused)
        {
            if (Paused == paused) return;
            Paused = paused;
            Time.timeScale = paused && !Multiplayer ? 0f : 1f;
            input.enabled = !paused;
            if (orbit != null) orbit.LockCursor(!paused && !InLobby && !Out);
            if (paused)
            {
                Save();
                // Marrada tarmoq bo'lmagan bo'lsa, qayta urinish.
                Leaderboard.Flush();
            }
            PauseChanged?.Invoke(paused);
        }

        public void Restart()
        {
            if (Multiplayer)
            {
                // Cho'kkan yoki yutqazgan o'yinchi yangi poygani kutadi.
                if (Out)
                {
                    SetPaused(false);
                    return;
                }
                // Poyga vaqti davom etadi, o'yinchi faqat boshlanish joyiga qaytadi.
                Place(roomSpawn, spawnYaw);
                SetPaused(false);
                return;
            }
            if (!soloFlood) SaveSystem.Delete();
            else
            {
                Revive();
                flood.ResetLocal();
            }
            lastSafe = null;
            dirty = false;
            PlayTime = 0f;
            Finished = false;
            Assisted = false;
            Place(spawn, spawnYaw);
            SetPaused(false);
        }

        /// <summary>
        /// O'yinchini balandligi so'ralganiga eng yaqin qimirlamaydigan platforma ustiga qo'yadi va
        /// keyingi platformaga qaratadi. Marraning o'zi tanlanmaydi.
        /// </summary>
        public void JumpToHeight(float meters)
        {
            var route = FindAnyObjectByType<CourseRoute>();
            if (route == null || WaitingForStart || Out) return;
            var steps = route.steps;
            int best = -1;
            float bestGap = float.MaxValue;
            for (int i = 0; i < steps.Length - 1; i++)
            {
                if (steps[i].GetComponent<CarryingSurface>() != null || steps[i].GetComponent<BouncePad>() != null)
                    continue;
                float gap = Mathf.Abs(steps[i].bounds.max.y - spawn.y - meters);
                if (gap >= bestGap) continue;
                bestGap = gap;
                best = i;
            }
            if (best < 0) return;

            var top = new Vector3(steps[best].bounds.center.x, steps[best].bounds.max.y + 0.05f,
                steps[best].bounds.center.z);
            Vector3 ahead = steps[best + 1].bounds.center - top;
            Assisted = true;
            Place(top, Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg);
        }

        void Place(Vector3 position, float yaw)
        {
            motor.Teleport(position);
            motor.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (orbit != null) orbit.Bind(motor.transform, input);
        }

        void OnApplicationQuit() => Save();

        /// <summary>Telefonda ilova fonga o'tsa (qo'ng'iroq, boshqa ilova), o'yin to'xtab saqlanadi.</summary>
        void OnApplicationPause(bool background)
        {
            if (!background || !Application.isMobilePlatform || input == null) return;
            SetPaused(true);
            Save();
        }

        void OnDestroy() => Time.timeScale = 1f;
    }
}
