using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace OnlyUp.Net
{
    /// <summary>
    /// Bitta xona. Har kim o'z personajini o'zi boshqaradi va holatini xona egasiga yuboradi;
    /// xona egasi hammaning holatini qolganlarga tarqatadi. O'yinchilar bir-biriga to'qnashmaydi.
    /// </summary>
    public class NetRoom : MonoBehaviour
    {
        public const int MaxPlayers = 8;
        public const float SendInterval = 1f / 15f;
        /// <summary>Poyga boshlanishi uchun kamida shuncha o'yinchi kerak.</summary>
        public const int MinRacers = 2;
        /// <summary>"Boshlash" bosilgandan startgacha o'tadigan soniya.</summary>
        public const float Countdown = 3f;
        const string Version = "tepaga-4";
        const string RacingReason = "The race has already started. Ask the host to open a new race.";

        const string HelloMessage = "hello";
        const string RosterMessage = "roster";
        const string PoseMessage = "pose";
        const string SnapshotMessage = "snapshot";
        const string ReadyMessage = "ready";
        const string CrystalMessage = "crystal";

        readonly Dictionary<ulong, PlayerInfo> players = new Dictionary<ulong, PlayerInfo>();
        readonly Dictionary<ulong, PlayerPose> poses = new Dictionary<ulong, PlayerPose>();

        NetworkManager network;
        UnityTransport transport;
        PlayerInfo me;
        PlayerPose myPose;
        bool hasPose;
        bool closed;
        bool leaving;
        double clockOffset;
        bool clockSynced;
        float sendTimer;

        /// <summary>O'yin qatnashayotgan xona; yolg'iz o'yinda null.</summary>
        public static NetRoom Current { get; set; }
        /// <summary>Xona yopilganda bosh menyuda ko'rsatiladigan sabab.</summary>
        public static string LastMessage;

        public string Code { get; private set; } = "";
        public bool IsHost => network != null && network.IsServer;
        /// <summary>Xonaga to'liq kirilgan: o'yinni boshlash mumkin.</summary>
        public bool Ready { get; private set; }
        public bool Closed => closed;
        /// <summary>Poyga boshlanadigan vaqt (<see cref="Time"/> bo'yicha); hali lobbida bo'lsa 0.</summary>
        public double RaceStart { get; private set; }
        /// <summary>Nechanchi poyga: xona egasi yangisini ochganda oshadi.</summary>
        public byte Round { get; private set; }
        public bool InLobby => RaceStart <= 0.0;
        /// <summary>Poyga ketyapti: start berilgan va sanoq tugagan.</summary>
        public bool Racing => !InLobby && clockSynced && Time >= RaceStart;
        /// <summary>Start berilgan, lekin sanoq hali tugamagan bo'lsa qolgan soniya; aks holda 0.</summary>
        public float CountdownLeft => InLobby || !clockSynced ? 0f : Mathf.Max(0f, (float)(RaceStart - Time));
        /// <summary>Xona egasidan boshqa o'yinchilardan nechtasi tayyor.</summary>
        public int ReadyCount => players.Count(p => p.Key != NetworkManager.ServerClientId && p.Value.IsReady);
        public bool CanStartRace => IsHost && Ready && InLobby && players.Count >= MinRacers &&
                                    ReadyCount == players.Count - 1 &&
                                    (!IsChain || players.Count == ChainPlayers);
        public string CloseReason { get; private set; } = "";

        /// <summary>Xona egasi tanlagan rejim: suv ko'tariladigan poyga.</summary>
        public bool IsFlood { get; private set; }
        /// <summary>Zanjir rejimi: roppa-rosa ikki o'yinchi bir-biriga bog'lanadi.</summary>
        public bool IsChain { get; private set; }
        public const int ChainPlayers = 2;
        /// <summary>Suv va kristallar holati. Faqat xona egasi o'zgartiradi, qolganlar nusxasini oladi.</summary>
        public FloodState Flood { get; } = new FloodState();
        /// <summary>Flood poygasida marraga birinchi yetgan o'yinchi bormi (xona egasi aniqlaydi).</summary>
        public bool HasWinner { get; private set; }
        public ulong Winner { get; private set; }
        /// <summary>O'yin sahnasi beradi: shu joyda turgan o'yinchi shu kristalni ola oladimi.</summary>
        public Func<int, Vector3, bool> CrystalReach;
        public ulong LocalId => network != null ? network.LocalClientId : 0;
        public IReadOnlyDictionary<ulong, PlayerInfo> Players => players;
        /// <summary>Boshqa o'yinchilarning oxirgi kelgan holati.</summary>
        public IReadOnlyDictionary<ulong, PlayerPose> Poses => poses;

        public event Action<string> WasClosed;

        /// <summary>Xona egasi ochgandan beri o'tgan vaqt (hamma uchun bir xil).</summary>
        public double Time => UnityEngine.Time.realtimeSinceStartupAsDouble + clockOffset;

        public static NetRoom Create()
        {
            var go = new GameObject("NetRoom");
            DontDestroyOnLoad(go);
            var room = go.AddComponent<NetRoom>();
            room.Setup();
            return room;
        }

        void Setup()
        {
            // NetworkManager birinchi qo'shiladi: obyekt o'chirilsa, u transportdan oldin yopilishi kerak.
            network = gameObject.AddComponent<NetworkManager>();
            transport = gameObject.AddComponent<UnityTransport>();
            network.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                // Har kim sahnani o'zi yuklaydi, tarmoq faqat o'yinchilar holatini tashiydi.
                EnableSceneManagement = false,
                ConnectionApproval = true
            };
            network.OnClientConnectedCallback += OnConnected;
            network.OnClientDisconnectCallback += OnDisconnected;
            network.OnTransportFailure += () => Close("Network connection lost");
        }

        // ---------- Ulanish ----------

        /// <summary>Internet orqali xona ochadi (Unity Relay). Kod <see cref="Code"/> da bo'ladi.</summary>
        public async Task HostOnlineAsync(PlayerInfo info)
        {
            var (data, code) = await RelayConnector.CreateAsync(MaxPlayers - 1);
            if (this == null || closed) return;
            transport.UseWebSockets = true;
            transport.SetRelayServerData(data);
            Code = code;
            StartHost(info);
        }

        public async Task JoinOnlineAsync(string code, PlayerInfo info)
        {
            var data = await RelayConnector.JoinAsync(code);
            if (this == null || closed) return;
            transport.UseWebSockets = true;
            transport.SetRelayServerData(data);
            Code = code;
            StartClient(info);
        }

        /// <summary>Relay'siz to'g'ridan-to'g'ri ulanish (testlar va mahalliy tarmoq uchun).</summary>
        public void HostDirect(ushort port, PlayerInfo info, bool webSockets = false)
        {
            transport.UseWebSockets = webSockets;
            transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            Code = "LOCAL";
            StartHost(info);
        }

        public void JoinDirect(string address, ushort port, PlayerInfo info, bool webSockets = false)
        {
            transport.UseWebSockets = webSockets;
            transport.SetConnectionData(address, port);
            Code = "LOCAL";
            StartClient(info);
        }

        void StartHost(PlayerInfo info)
        {
            me = info;
            clockOffset = -UnityEngine.Time.realtimeSinceStartupAsDouble;
            clockSynced = true;
            network.ConnectionApprovalCallback = Approve;
            network.NetworkConfig.ConnectionData = System.Text.Encoding.ASCII.GetBytes(Version);
            if (!network.StartHost())
            {
                Close("Could not create the room");
                return;
            }
            Register();
            players[LocalId] = me;
            Ready = true;
        }

        void StartClient(PlayerInfo info)
        {
            me = info;
            network.NetworkConfig.ConnectionData = System.Text.Encoding.ASCII.GetBytes(Version);
            if (!network.StartClient())
            {
                Close("Could not join the room");
                return;
            }
            Register();
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            string version = System.Text.Encoding.ASCII.GetString(request.Payload ?? new byte[0]);
            bool own = request.ClientNetworkId == NetworkManager.ServerClientId;
            if (!own && version != Version) response.Reason = "Game version mismatch";
            else if (!own && network.ConnectedClientsIds.Count >= MaxPlayers) response.Reason = "The room is full";
            else if (!own && !InLobby) response.Reason = RacingReason;
            else response.Approved = true;
            response.CreatePlayerObject = false;
        }

        void Register()
        {
            var messages = network.CustomMessagingManager;
            messages.RegisterNamedMessageHandler(HelloMessage, OnHello);
            messages.RegisterNamedMessageHandler(RosterMessage, OnRoster);
            messages.RegisterNamedMessageHandler(PoseMessage, OnPose);
            messages.RegisterNamedMessageHandler(SnapshotMessage, OnSnapshot);
            messages.RegisterNamedMessageHandler(ReadyMessage, OnReady);
            messages.RegisterNamedMessageHandler(CrystalMessage, OnCrystal);
        }

        void OnConnected(ulong id)
        {
            if (IsHost || id != LocalId) return;
            var writer = new FastBufferWriter(256, Allocator.Temp);
            using (writer)
            {
                NetText.WriteName(ref writer, me.Name);
                writer.WriteValueSafe((byte)me.Character);
                network.CustomMessagingManager.SendNamedMessage(HelloMessage, NetworkManager.ServerClientId, writer,
                    NetworkDelivery.ReliableSequenced);
            }
        }

        void OnDisconnected(ulong id)
        {
            if (closed) return;
            if (IsHost && id != LocalId)
            {
                poses.Remove(id);
                if (players.Remove(id)) SendRoster();
                return;
            }
            if (IsHost) return;
            string reason = network.DisconnectReason;
            // Sababni faqat rad javobi beradi; aks holda xona yopilgan yoki aloqa uzilgan.
            if (string.IsNullOrEmpty(reason) || reason.Contains("Disconnect"))
                reason = Ready ? "The room closed or the connection was lost" : "Could not join the room";
            Close(reason);
        }

        // ---------- Xabarlar ----------

        void OnHello(ulong sender, FastBufferReader reader)
        {
            if (!IsHost) return;
            var info = new PlayerInfo { Name = NetText.ReadName(ref reader) };
            reader.ReadValueSafe(out byte character);
            info.Character = character;
            players[sender] = info;
            SendRoster();
        }

        void SendRoster()
        {
            var writer = new FastBufferWriter(128 + players.Count * 160, Allocator.Temp);
            using (writer)
            {
                writer.WriteValueSafe(Round);
                writer.WriteValueSafe(RaceStart);
                writer.WriteValueSafe(IsFlood);
                writer.WriteValueSafe(IsChain);
                writer.WriteValueSafe(Flood.Taken);
                writer.WriteValueSafe(Flood.Granted);
                writer.WriteValueSafe(Flood.FreezeUntil);
                writer.WriteValueSafe(HasWinner);
                writer.WriteValueSafe(Winner);
                writer.WriteValueSafe((byte)players.Count);
                foreach (var pair in players)
                {
                    writer.WriteValueSafe(pair.Key);
                    NetText.WriteName(ref writer, pair.Value.Name);
                    writer.WriteValueSafe((byte)pair.Value.Character);
                    writer.WriteValueSafe(pair.Value.IsReady);
                }
                SendToClients(RosterMessage, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        void OnRoster(ulong sender, FastBufferReader reader)
        {
            if (IsHost || sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out byte round);
            reader.ReadValueSafe(out double raceStart);
            Round = round;
            RaceStart = double.IsFinite(raceStart) ? raceStart : 0.0;
            reader.ReadValueSafe(out bool flood);
            reader.ReadValueSafe(out bool chain);
            reader.ReadValueSafe(out ulong taken);
            reader.ReadValueSafe(out float granted);
            reader.ReadValueSafe(out double freezeUntil);
            reader.ReadValueSafe(out bool hasWinner);
            reader.ReadValueSafe(out ulong winner);
            IsFlood = flood;
            IsChain = chain;
            Flood.Taken = taken;
            Flood.Granted = float.IsFinite(granted) ? granted : 0f;
            Flood.FreezeUntil = double.IsFinite(freezeUntil) ? freezeUntil : 0.0;
            HasWinner = hasWinner;
            Winner = winner;
            reader.ReadValueSafe(out byte count);
            players.Clear();
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong id);
                var info = new PlayerInfo { Name = NetText.ReadName(ref reader) };
                reader.ReadValueSafe(out byte character);
                info.Character = character;
                reader.ReadValueSafe(out info.IsReady);
                players[id] = info;
            }
            foreach (var gone in poses.Keys.Where(id => !players.ContainsKey(id)).ToArray()) poses.Remove(gone);
            if (players.ContainsKey(LocalId)) Ready = true;
        }

        // ---------- Poyga ----------

        /// <summary>Mijoz o'zining tayyorligini bildiradi. Xona egasi o'rniga u startni o'zi beradi.</summary>
        public void SetReady(bool ready)
        {
            if (IsHost || !Ready || closed || !InLobby) return;
            var writer = new FastBufferWriter(8, Allocator.Temp);
            using (writer)
            {
                writer.WriteValueSafe(Round);
                writer.WriteValueSafe(ready);
                network.CustomMessagingManager.SendNamedMessage(ReadyMessage, NetworkManager.ServerClientId, writer,
                    NetworkDelivery.ReliableSequenced);
            }
        }

        void OnReady(ulong sender, FastBufferReader reader)
        {
            if (!IsHost || !InLobby || !players.TryGetValue(sender, out var info)) return;
            reader.ReadValueSafe(out byte round);
            reader.ReadValueSafe(out bool ready);
            // Oldingi poygadan kechikib kelgan javob hisobga olinmaydi.
            if (round != Round) return;
            info.IsReady = ready;
            players[sender] = info;
            SendRoster();
        }

        /// <summary>Xona egasi lobbida rejimni tanlaydi. Tayyorlik qaytadan so'raladi.</summary>
        public void SetFlood(bool flood)
        {
            if (!IsHost || !Ready || !InLobby || IsFlood == flood) return;
            IsFlood = flood;
            ClearReady();
            SendRoster();
        }

        public void SetChain(bool chain)
        {
            if (!IsHost || !Ready || !InLobby || IsChain == chain) return;
            IsChain = chain;
            ClearReady();
            SendRoster();
        }

        void ClearReady()
        {
            foreach (var id in players.Keys.ToArray())
            {
                var info = players[id];
                info.IsReady = false;
                players[id] = info;
            }
        }

        // ---------- Flood ----------

        /// <summary>Kristalga tegildi. Kim olganini xona egasi hal qiladi.</summary>
        public void TakeCrystal(int index)
        {
            if (!Ready || closed || !IsFlood || !Racing || index < 0 || index >= FloodState.MaxCrystals) return;
            if (IsHost)
            {
                Grant(index);
                return;
            }
            var writer = new FastBufferWriter(8, Allocator.Temp);
            using (writer)
            {
                writer.WriteValueSafe(Round);
                writer.WriteValueSafe((byte)index);
                network.CustomMessagingManager.SendNamedMessage(CrystalMessage, NetworkManager.ServerClientId,
                    writer, NetworkDelivery.ReliableSequenced);
            }
        }

        void OnCrystal(ulong sender, FastBufferReader reader)
        {
            if (!IsHost || !IsFlood || !Racing || !players.ContainsKey(sender)) return;
            reader.ReadValueSafe(out byte round);
            reader.ReadValueSafe(out byte index);
            if (round != Round || !poses.TryGetValue(sender, out var pose) || pose.Drowned) return;
            if (CrystalReach != null && !CrystalReach(index, pose.Position)) return;
            Grant(index);
        }

        void Grant(int index)
        {
            if (Flood.Take(index, Time - RaceStart)) SendRoster();
        }

        /// <summary>Xona egasi g'olibni aniqlaydi: marraga eng kam vaqtda yetgan o'yinchi.</summary>
        void JudgeWinner()
        {
            // Zanjirda ikkalasi bir jamoa: biri ikkinchisini yutmaydi.
            if (!IsFlood || IsChain || HasWinner || !Racing) return;
            float best = float.MaxValue;
            ulong winner = 0;
            if (hasPose && myPose.Round == Round && myPose.FinishTime > 0f)
            {
                best = myPose.FinishTime;
                winner = LocalId;
            }
            foreach (var pair in poses)
            {
                if (pair.Value.Round != Round || pair.Value.FinishTime <= 0f || pair.Value.FinishTime >= best) continue;
                best = pair.Value.FinishTime;
                winner = pair.Key;
            }
            if (best == float.MaxValue) return;
            HasWinner = true;
            Winner = winner;
            SendRoster();
        }

        /// <summary>Xona egasi startni beradi: hamma uchun bir vaqtda sanoq boshlanadi.</summary>
        public bool StartRace()
        {
            if (!CanStartRace) return false;
            RaceStart = Time + Countdown;
            SendRoster();
            return true;
        }

        /// <summary>Xona egasi hammani boshlanish joyiga, lobbiga qaytaradi.</summary>
        public void NewRace()
        {
            if (!IsHost || !Ready || InLobby) return;
            RaceStart = 0.0;
            Round++;
            Flood.Reset();
            HasWinner = false;
            Winner = 0;
            ClearReady();
            SendRoster();
        }

        /// <summary>O'yin har kadrda o'z holatini beradi, yuborish esa belgilangan tezlikda.</summary>
        public void SetLocalPose(PlayerPose pose)
        {
            myPose = pose;
            hasPose = true;
        }

        void OnPose(ulong sender, FastBufferReader reader)
        {
            if (!IsHost || !players.ContainsKey(sender)) return;
            var pose = PlayerPose.Read(ref reader);
            if (pose.IsValid) poses[sender] = pose;
        }

        void OnSnapshot(ulong sender, FastBufferReader reader)
        {
            if (IsHost || sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out double hostTime);
            SyncClock(hostTime);
            reader.ReadValueSafe(out byte count);
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong id);
                var pose = PlayerPose.Read(ref reader);
                if (id != LocalId && pose.IsValid) poses[id] = pose;
            }
        }

        void SyncClock(double hostTime)
        {
            double delay = transport.GetCurrentRtt(NetworkManager.ServerClientId) * 0.0005;
            double offset = hostTime + delay - UnityEngine.Time.realtimeSinceStartupAsDouble;
            // Birinchi marta darhol, keyin silliq: platforma o'yinchi ostida sakrab ketmasligi kerak.
            if (!clockSynced || Math.Abs(offset - clockOffset) > 0.5) clockOffset = offset;
            else clockOffset += (offset - clockOffset) * 0.05;
            clockSynced = true;
        }

        void Update()
        {
            if (!Ready || closed || (sendTimer += UnityEngine.Time.unscaledDeltaTime) < SendInterval) return;
            sendTimer = Mathf.Min(sendTimer - SendInterval, SendInterval);

            if (IsHost)
            {
                JudgeWinner();
                SendSnapshot();
            }
            else if (hasPose)
            {
                var writer = new FastBufferWriter(128, Allocator.Temp);
                using (writer)
                {
                    myPose.Write(ref writer);
                    network.CustomMessagingManager.SendNamedMessage(PoseMessage, NetworkManager.ServerClientId,
                        writer, NetworkDelivery.UnreliableSequenced);
                }
            }
        }

        void SendSnapshot()
        {
            // 8 o'yinchi uchun paket bitta tarmoq paketiga (~1200 bayt) sig'adi.
            var writer = new FastBufferWriter(1200, Allocator.Temp);
            using (writer)
            {
                writer.WriteValueSafe(Time);
                writer.WriteValueSafe((byte)(poses.Count + (hasPose ? 1 : 0)));
                if (hasPose)
                {
                    writer.WriteValueSafe(LocalId);
                    myPose.Write(ref writer);
                }
                foreach (var pair in poses)
                {
                    writer.WriteValueSafe(pair.Key);
                    pair.Value.Write(ref writer);
                }
                SendToClients(SnapshotMessage, writer, NetworkDelivery.UnreliableSequenced);
            }
        }

        void SendToClients(string name, FastBufferWriter writer, NetworkDelivery delivery)
        {
            foreach (var id in network.ConnectedClientsIds)
                if (id != LocalId)
                    network.CustomMessagingManager.SendNamedMessage(name, id, writer, delivery);
        }

        // ---------- Yopish ----------

        /// <summary>O'yinchi o'zi chiqadi. Xona egasi chiqsa, xona hamma uchun yopiladi.</summary>
        public void Leave()
        {
            Shutdown();
            if (Current == this)
            {
                Current = null;
                WorldClock.Shared = null;
            }
            if (leaving) return;
            leaving = true;
            StartCoroutine(DestroyWhenStopped());
        }

        /// <summary>Tarmoq to'liq yopilmasdan obyekt o'chirilsa, transport xato beradi.</summary>
        IEnumerator DestroyWhenStopped()
        {
            yield return null;
            while (network != null && (network.ShutdownInProgress || network.IsListening)) yield return null;
            Destroy(gameObject);
        }

        /// <summary>
        /// Xona o'z-o'zidan yopildi. Obyekt va <see cref="Current"/> saqlanib qoladi:
        /// o'yin yoki menyu sababni o'qib, <see cref="Leave"/> chaqiradi.
        /// </summary>
        void Close(string reason)
        {
            if (closed) return;
            CloseReason = reason;
            Shutdown();
            WasClosed?.Invoke(reason);
        }

        void Shutdown()
        {
            if (closed) return;
            closed = true;
            Ready = false;
            if (network != null) network.Shutdown();
        }

        void OnDestroy()
        {
            if (Current != this) return;
            Current = null;
            WorldClock.Shared = null;
        }
    }
}
