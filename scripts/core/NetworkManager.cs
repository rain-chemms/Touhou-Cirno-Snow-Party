using Godot;
using System;
using System.Collections.Generic;

namespace CirnoSnowParty.Core
{
    /// <summary>
    /// 本地联机：房主开 ENet 服务器，其他玩家用 IP + 端口加入。
    /// 头像采用「房主缓存 + 转播」方案：客户端上传压缩头像，房主保存并转发给其他人。
    /// </summary>
    public partial class NetworkManager : Node
    {
        public const int DefaultPort = 7777;
        /// <summary>房间总人数：8v8，共 16 人。</summary>
        public const int MaxPlayers = 16;

        /// <summary>每边座位数（我方/敌方各 8 个）。</summary>
        public const int SeatsPerSide = 8;
        private const int MaxAvatarBytes = 256 * 1024;
        private const int AvatarSide = 128;
        public const int DiscoveryPort = 7778;
        private const string DiscoveryProbe = "CIRNO_DISCOVER";
        private const string DiscoveryReply = "CIRNO_ROOM";

        public static NetworkManager Instance { get; private set; }

        public bool IsHost { get; private set; }
        public bool IsOnline { get; private set; }
        public string RoomIp { get; private set; } = "127.0.0.1";
        public int RoomPort { get; private set; } = DefaultPort;

        /// <summary>房主选择的地图 ID 与对应房间场景。</summary>
        public string RoomMapId { get; private set; } = "hakureiShrine";
        public string RoomScene { get; private set; } = "res://scenes/rooms/shrineHub.tscn";
        public string RoomMapName { get; private set; } = "博丽神社";
        public string RoomModeName { get; private set; } = "训练室";

        public event Action RoomInfoReceived;
        public event Action<string> JoinRejected;
        public event Action<string> Kicked;
        public event Action RoomsChanged;

        public sealed class PlayerInfo
        {
            public string Name = string.Empty;
            public string Ability = string.Empty;
            public string Race = string.Empty;
            public byte[] Avatar = Array.Empty<byte>();
            public int Side;   // 0 = 我方（蓝），1 = 敌方（红）
            public int Seat;   // 0..7
            public bool Ready; // 非房主玩家的准备状态
        }

        private readonly Dictionary<int, PlayerInfo> _players = new();

        public sealed class RoomEntry
        {
            public string Ip = string.Empty;
            public int Port;
            public string Name = string.Empty;
            public int Players;
            public string Map = string.Empty;
            public string MapName = string.Empty;
            public string ModeName = string.Empty;
            public double LastSeen;
        }

        private readonly Dictionary<string, RoomEntry> _rooms = new();
        public IReadOnlyCollection<RoomEntry> Rooms => _rooms.Values;

        private PacketPeerUdp _discoveryResponder;
        private PacketPeerUdp _discoveryClient;
        private double _discoverySendTimer;
        public IReadOnlyDictionary<int, PlayerInfo> Players => _players;

        public int LocalId => IsOnline ? Multiplayer.GetUniqueId() : 1;

        public event Action RosterChanged;
        public event Action Connected;
        public event Action ConnectionFailed;
        public event Action ServerDisconnected;

        public override void _Ready()
        {
            Instance = this;
            ProcessMode = ProcessModeEnum.Always;

            Multiplayer.PeerConnected += OnPeerConnected;
            Multiplayer.PeerDisconnected += OnPeerDisconnected;
            Multiplayer.ConnectedToServer += OnConnectedToServer;
            Multiplayer.ConnectionFailed += OnConnectionFailedEvent;
            Multiplayer.ServerDisconnected += OnServerDisconnectedEvent;
        }

        public override void _ExitTree()
        {
            Leave();
        }

        public override void _Process(double delta)
        {
            ReadDiscoveryProbes();

            if (_discoveryClient == null)
            {
                return;
            }

            _discoverySendTimer -= delta;
            if (_discoverySendTimer <= 0)
            {
                SendDiscoveryProbe();
                _discoverySendTimer = 1.2;
            }

            ReadDiscoveryReplies();
            PruneRooms();
        }

        // ---------------------------------------------------------------- 局域网发现

        /// <summary>房主：监听局域网发现请求并返回房间信息。</summary>
        private void StartDiscoveryResponder()
        {
            StopDiscovery();

            var udp = new PacketPeerUdp();
            if (udp.Bind(DiscoveryPort) != Error.Ok)
            {
                GD.Print($"[Discovery] 无法监听 {DiscoveryPort}");
                return;
            }

            _discoveryResponder = udp;
        }

        /// <summary>客机：广播搜索局域网房间。</summary>
        public void StartDiscovery()
        {
            if (_discoveryClient != null)
            {
                return;
            }

            var udp = new PacketPeerUdp();
            if (udp.Bind(0) != Error.Ok)
            {
                return;
            }

            udp.SetBroadcastEnabled(true);
            _discoveryClient = udp;
            _discoverySendTimer = 0;
        }

        /// <summary>立即清空列表并重新广播搜索（手动刷新按钮）。</summary>
        public void RefreshDiscovery()
        {
            if (_rooms.Count > 0)
            {
                _rooms.Clear();
                NotifyRooms();
            }

            _discoverySendTimer = 0;
        }

        public void StopDiscovery()
        {
            _discoveryResponder?.Close();
            _discoveryResponder = null;

            _discoveryClient?.Close();
            _discoveryClient = null;

            if (_rooms.Count > 0)
            {
                _rooms.Clear();
                if (IsInsideTree())
                {
                    NotifyRooms();
                }
            }
        }

        private void SendDiscoveryProbe()
        {
            if (_discoveryClient == null)
            {
                return;
            }

            var payload = DiscoveryProbe.ToUtf8Buffer();
            _discoveryClient.SetDestAddress("255.255.255.255", DiscoveryPort);
            _discoveryClient.PutPacket(payload);
        }

        private void ReadDiscoveryProbes()
        {
            if (_discoveryResponder == null)
            {
                return;
            }

            while (_discoveryResponder.GetAvailablePacketCount() > 0)
            {
                var packet = _discoveryResponder.GetPacket();
                var text = packet.GetStringFromUtf8();
                if (text != DiscoveryProbe)
                {
                    continue;
                }

                var ip = _discoveryResponder.GetPacketIP();
                var port = _discoveryResponder.GetPacketPort();
                var hostName = GameState.Instance?.PlayerName ?? "房主";
                var info = $"{DiscoveryReply}|{RoomMapId}|{_players.Count}|{RoomPort}|{RoomIp}|{hostName}|{RoomMapName}|{RoomModeName}";
                _discoveryResponder.SetDestAddress(ip, port);
                _discoveryResponder.PutPacket(info.ToUtf8Buffer());
            }
        }

        private void ReadDiscoveryReplies()
        {
            while (_discoveryClient != null && _discoveryClient.GetAvailablePacketCount() > 0)
            {
                var packet = _discoveryClient.GetPacket();
                var text = packet.GetStringFromUtf8();
                var parts = text.Split('|');
                if (parts.Length < 8 || parts[0] != DiscoveryReply)
                {
                    continue;
                }

                var entry = new RoomEntry
                {
                    Map = parts[1],
                    Players = int.TryParse(parts[2], out var players) ? players : 0,
                    Port = int.TryParse(parts[3], out var port) ? port : DefaultPort,
                    Ip = _discoveryClient.GetPacketIP(),
                    Name = string.IsNullOrWhiteSpace(parts[5]) ? "房主的房间" : parts[5],
                    MapName = parts[6],
                    ModeName = parts[7],
                    LastSeen = Time.GetTicksMsec() / 1000.0,
                };

                // 同一房间可能通过不同网卡被发现，按 房间名 + 端口 去重
                _rooms[$"{entry.Name}:{entry.Port}"] = entry;
                NotifyRooms();
            }
        }

        private void PruneRooms()
        {
            var now = Time.GetTicksMsec() / 1000.0;
            var stale = new System.Collections.Generic.List<string>();

            foreach (var pair in _rooms)
            {
                if (now - pair.Value.LastSeen > 5.0)
                {
                    stale.Add(pair.Key);
                }
            }

            if (stale.Count == 0)
            {
                return;
            }

            foreach (var key in stale)
            {
                _rooms.Remove(key);
            }

            NotifyRooms();
        }

        // ---------------------------------------------------------------- 房间

        public bool Host(int port = DefaultPort)
        {
            if (IsOnline)
            {
                return false;
            }

            var peer = new ENetMultiplayerPeer();
            if (peer.CreateServer(port, MaxPlayers) != Error.Ok)
            {
                return false;
            }

            Multiplayer.MultiplayerPeer = peer;
            IsHost = true;
            IsOnline = true;
            RoomPort = port;
            RoomIp = GetLocalIpv4();

            _players.Clear();
            _players[1] = LocalInfo();
            NotifyRoster();
            StartDiscoveryResponder();
            return true;
        }

        public bool Join(string ip, int port)
        {
            if (IsOnline)
            {
                return false;
            }

            var peer = new ENetMultiplayerPeer();
            if (peer.CreateClient(ip, port) != Error.Ok)
            {
                return false;
            }

            Multiplayer.MultiplayerPeer = peer;
            IsHost = false;
            RoomPort = port;
            RoomIp = ip;
            return true;
        }

        /// <summary>房主设置本房间的地图，并广播给已连接的客户端。</summary>
        public void SetRoomInfo(string mapId, string scenePath, string mapName = null, string modeName = null)
        {
            RoomMapId = mapId;
            RoomScene = scenePath;
            RoomMapName = string.IsNullOrEmpty(mapName) ? mapId : mapName;
            RoomModeName = string.IsNullOrEmpty(modeName) ? GameState.ModeTitle(GameState.Instance?.Mode) : modeName;

            if (IsHost && IsOnline)
            {
                Rpc(nameof(ClientRoomInfo), mapId, scenePath);
            }
        }

        /// <summary>客户端切换准备状态，交给房主统一广播。</summary>
        public void SetReady(bool ready)
        {
            if (!IsOnline || IsHost)
            {
                return;
            }

            RpcId(1, nameof(ServerReceiveReady), ready);
        }

        /// <summary>房主开始游戏前检查是否全员准备。</summary>
        public bool AllReady()
        {
            foreach (var pair in _players)
            {
                if (pair.Key == 1 || pair.Value.Ready)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        private void ServerReceiveReady(bool ready)
        {
            if (!IsHost)
            {
                return;
            }

            var id = (int)Multiplayer.GetRemoteSenderId();
            if (_players.TryGetValue(id, out var info))
            {
                info.Ready = ready;
                BroadcastRoster(includeAvatars: false);
            }
        }

        /// <summary>房主踢人。</summary>
        public void Kick(int peerId)
        {
            if (!IsHost || peerId == 1 || !_players.ContainsKey(peerId))
            {
                return;
            }

            RpcId(peerId, nameof(ClientKicked), "你已被房主移出房间");

            var id = peerId;
            GetTree().CreateTimer(0.5).Timeout += () =>
            {
                Multiplayer.MultiplayerPeer?.DisconnectPeer(id);
            };

            _players.Remove(peerId);
            BroadcastRoster(includeAvatars: false);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        private void ClientKicked(string reason)
        {
            Leave();
            Kicked?.Invoke(reason);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        private void ClientJoinRejected(string reason)
        {
            Leave();
            JoinRejected?.Invoke(reason);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        private void ClientRoomInfo(string mapId, string scenePath)
        {
            RoomMapId = mapId;
            RoomScene = scenePath;
            RoomInfoReceived?.Invoke();
        }

        public void Leave()
        {
            StopDiscovery();

            // 主动断开，确保房主立刻收到 PeerDisconnected
            Multiplayer.MultiplayerPeer?.Close();
            Multiplayer.MultiplayerPeer = null;
            IsHost = false;
            IsOnline = false;
            _players.Clear();
            NotifyRoster();
        }

        public static string GetLocalIpv4()
        {
            foreach (var address in IP.GetLocalAddresses())
            {
                if (address.Contains('.') && !address.StartsWith("127."))
                {
                    return address;
                }
            }

            return "127.0.0.1";
        }

        // ---------------------------------------------------------------- 事件

        private void OnConnectedToServer()
        {
            IsOnline = true;
            GD.Print($"[Network] 已连接到 {RoomIp}:{RoomPort}");
            SubmitLocalInfo();
            Connected?.Invoke();
        }

        private void OnPeerConnected(long id)
        {
            GD.Print($"[Network] 玩家加入: {id}");
            if (IsHost)
            {
                // 房间已满：连接建立后立刻拒绝，不再发送房间信息
                if (_players.Count >= MaxPlayers)
                {
                    RpcId(id, nameof(ClientJoinRejected), "房间人数已满，无法加入");

                    // 留出时间让对方收到拒绝消息，再断开连接
                    var peerId = (int)id;
                    GetTree().CreateTimer(0.6).Timeout += () =>
                    {
                        Multiplayer.MultiplayerPeer?.DisconnectPeer(peerId);
                    };
                    return;
                }

                // 新玩家进来后，房主先同步地图，再发当前名单（含头像）
                RpcId(id, nameof(ClientRoomInfo), RoomMapId, RoomScene);
                BroadcastRoster();
            }
        }

        private void OnPeerDisconnected(long id)
        {
            if (!IsHost)
            {
                return;
            }

            // 无论名册里是否还有记录，都刷新一次，保证房主界面及时更新
            var removed = _players.Remove((int)id);
            GD.Print($"[Network] 玩家离开: {id} removed={removed} players={_players.Count}");
            BroadcastRoster(includeAvatars: false);
        }

        private void OnConnectionFailedEvent() => ConnectionFailed?.Invoke();
        private void OnServerDisconnectedEvent()
        {
            IsOnline = false;
            _players.Clear();
            NotifyRoster();
            ServerDisconnected?.Invoke();
        }

        // ---------------------------------------------------------------- 玩家信息

        private PlayerInfo LocalInfo()
        {
            var state = GameState.Instance;
            return new PlayerInfo
            {
                Name = state?.PlayerName ?? "无名妖怪",
                Ability = state?.Ability ?? string.Empty,
                Race = state?.Race ?? string.Empty,
                Avatar = BuildAvatarPng(state?.AvatarPath),
                Side = state?.TeamSide ?? 0,
                Seat = state?.TeamSeat ?? 0,
            };
        }

        /// <summary>把本地头像裁成正方形、缩到 128 并转成 PNG 字节，便于同步。</summary>
        public static byte[] BuildAvatarPng(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return Array.Empty<byte>();
            }

            var image = new Image();
            if (image.Load(path) != Error.Ok)
            {
                return Array.Empty<byte>();
            }

            var side = Math.Min(image.GetWidth(), image.GetHeight());
            var offset = new Vector2I((image.GetWidth() - side) / 2, (image.GetHeight() - side) / 2);
            var square = image.GetRegion(new Rect2I(offset, new Vector2I(side, side)));

            if (square.GetWidth() > AvatarSide)
            {
                square.Resize(AvatarSide, AvatarSide, Image.Interpolation.Bilinear);
            }

            var bytes = square.SavePngToBuffer();
            return bytes.Length <= MaxAvatarBytes ? bytes : Array.Empty<byte>();
        }

        private void SubmitLocalInfo()
        {
            var info = LocalInfo();
            RpcId(1, nameof(ServerReceiveInfo), info.Name, info.Ability, info.Race, info.Avatar, info.Side, info.Seat);
        }

        /// <summary>请求换边/换位；房主端直接处理，客户端转发给房主。</summary>
        public void RequestSeat(int side, int seat)
        {
            if (!IsOnline)
            {
                return;
            }

            if (IsHost)
            {
                ApplySeatRequest(1, side, seat);
            }
            else
            {
                RpcId(1, nameof(ServerReceiveSeat), side, seat);
            }
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        private void ServerReceiveSeat(int side, int seat)
        {
            if (!IsHost)
            {
                return;
            }

            ApplySeatRequest((int)Multiplayer.GetRemoteSenderId(), side, seat);
        }

        private bool TryFindOccupant(int selfId, int side, int seat, out PlayerInfo occupant)
        {
            foreach (var pair in _players)
            {
                if (pair.Key != selfId && pair.Value.Side == side && pair.Value.Seat == seat)
                {
                    occupant = pair.Value;
                    return true;
                }
            }

            occupant = null;
            return false;
        }

        private void ApplySeatRequest(int peerId, int side, int seat)
        {
            if (!_players.TryGetValue(peerId, out var info))
            {
                return;
            }

            side = Mathf.Clamp(side, 0, 1);
            seat = Mathf.Clamp(seat, 0, SeatsPerSide - 1);

            // 已经在该座位，无需处理（避免重复请求导致反复交换）
            if (info.Side == side && info.Seat == seat)
            {
                return;
            }

            // 目标座位是否已被占用
            if (TryFindOccupant(peerId, side, seat, out var occupant))
            {
                // 双方位置互换：同队只换座位，跨阵营连阵营一起换
                var myOldSide = info.Side;
                var myOldSeat = info.Seat;

                occupant.Side = myOldSide;
                occupant.Seat = myOldSeat;
            }

            info.Side = side;
            info.Seat = seat;
            BroadcastRoster(includeAvatars: false);
        }

        [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false)]
        private void ServerReceiveInfo(string name, string ability, string race, byte[] avatar, int side, int seat)
        {
            if (!IsHost)
            {
                return;
            }

            var id = (int)Multiplayer.GetRemoteSenderId();
            side = Mathf.Clamp(side, 0, 1);
            seat = Mathf.Clamp(seat, 0, SeatsPerSide - 1);

            // 房间已满：拒绝加入并通知对方
            if (!_players.ContainsKey(id) && _players.Count >= MaxPlayers)
            {
                RpcId(id, nameof(ClientJoinRejected), "房间人数已满，无法加入");
                return;
            }

            // 目标座位被占时优先找同队空位，再退到另一队空位
            if (TryFindOccupant(id, side, seat, out _))
            {
                var assigned = false;

                for (var offset = 1; offset < SeatsPerSide && !assigned; offset++)
                {
                    var candidate = (seat + offset) % SeatsPerSide;
                    if (!TryFindOccupant(id, side, candidate, out _))
                    {
                        seat = candidate;
                        assigned = true;
                    }
                }

                if (!assigned)
                {
                    var otherSide = side == 0 ? 1 : 0;
                    for (var candidate = 0; candidate < SeatsPerSide; candidate++)
                    {
                        if (!TryFindOccupant(id, otherSide, candidate, out _))
                        {
                            side = otherSide;
                            seat = candidate;
                            assigned = true;
                            break;
                        }
                    }
                }

                // 两边都满：拒绝
                if (!assigned)
                {
                    RpcId(id, nameof(ClientJoinRejected), "房间人数已满，无法加入");
                    return;
                }
            }

            _players[id] = new PlayerInfo
            {
                Name = string.IsNullOrWhiteSpace(name) ? $"玩家{id}" : name,
                Ability = ability ?? string.Empty,
                Race = race ?? string.Empty,
                Avatar = avatar ?? Array.Empty<byte>(),
                Side = side,
                Seat = seat,
            };

            BroadcastRoster();
        }

        private void BroadcastRoster(bool includeAvatars = true)
        {
            var ids = new int[_players.Count];
            var names = new string[_players.Count];
            var abilities = new string[_players.Count];
            var races = new string[_players.Count];
            var sides = new int[_players.Count];
            var seats = new int[_players.Count];
            var avatars = new Godot.Collections.Array();
            var readies = new byte[_players.Count];

            var i = 0;
            foreach (var pair in _players)
            {
                ids[i] = pair.Key;
                names[i] = pair.Value.Name;
                abilities[i] = pair.Value.Ability;
                races[i] = pair.Value.Race;
                avatars.Add(includeAvatars ? pair.Value.Avatar : Array.Empty<byte>());
                sides[i] = pair.Value.Side;
                seats[i] = pair.Value.Seat;
                readies[i] = (byte)(pair.Value.Ready ? 1 : 0);
                i++;
            }

            ApplyRosterLocal(ids, names, abilities, races, avatars, sides, seats, readies, includeAvatars);
            Rpc(nameof(ClientApplyRoster), ids, names, abilities, races, avatars, sides, seats, readies, includeAvatars);
        }

        [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false)]
        private void ClientApplyRoster(int[] ids, string[] names, string[] abilities, string[] races,
            Godot.Collections.Array avatars, int[] sides, int[] seats, byte[] readies, bool includeAvatars)
        {
            ApplyRosterLocal(ids, names, abilities, races, avatars, sides, seats, readies, includeAvatars);
        }

        private void ApplyRosterLocal(int[] ids, string[] names, string[] abilities, string[] races,
            Godot.Collections.Array avatars, int[] sides, int[] seats, byte[] readies, bool includeAvatars)
        {
            // 只同步座位时保留已有头像缓存，避免每次换位都重传图片
            var avatarCache = new Dictionary<int, byte[]>();
            foreach (var pair in _players)
            {
                avatarCache[pair.Key] = pair.Value.Avatar;
            }

            _players.Clear();

            for (var i = 0; i < ids.Length; i++)
            {
                _players[ids[i]] = new PlayerInfo
                {
                    Name = names[i],
                    Ability = abilities[i],
                    Race = races[i],
                    Avatar = includeAvatars
                        ? avatars[i].AsByteArray()
                        : avatarCache.TryGetValue(ids[i], out var cached) ? cached : Array.Empty<byte>(),
                    Side = sides[i],
                    Seat = seats[i],
                    Ready = readies[i] != 0,
                };
            }

            NotifyRoster();
        }

        private void NotifyRoster()
        {
            if (!IsInsideTree())
            {
                return;
            }

            SafeInvoke(RosterChanged);
        }

        private void NotifyRooms()
        {
            if (!IsInsideTree())
            {
                return;
            }

            SafeInvoke(RoomsChanged);
        }

        private static void SafeInvoke(Action handlers)
        {
            if (handlers == null)
            {
                return;
            }

            foreach (var handler in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)handler)();
                }
                catch (System.Exception ex)
                {
                    GD.Print($"[Network] 忽略失效回调: {ex.Message}");
                }
            }
        }
    }
}
