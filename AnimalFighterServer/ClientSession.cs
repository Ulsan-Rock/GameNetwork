using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace AnimalFighterServer
{
    public class ClientSession
    {
        public int    PlayerId { get; private set; }
        public string Nickname { get; private set; } = "Unknown";

        public bool LoggedIn    { get; private set; }
        public bool IsConnected => _isConnected;

        public int  UdpToken    { get; private set; }

        public int X { get; set; }
        public int Y { get; set; }
        public int PrevX { get; set; }
        public int PrevY { get; set; }

        public System.Net.EndPoint? UdpEndPoint { get; set; }

        public int LastSeq { get; set; }

        public int AckSeq { get; set; }

        public long NextStepTick { get; set; }

        public int  SelectedCharacter { get; set; }

        public int  Character { get; set; }

        public bool Ready { get; set; }

        public bool InMatch { get; set; }
        public bool Alive   { get; set; }
        public int  Hp      { get; set; }
        public int  MaxHp   { get; set; }
        public int  FacingDx { get; set; } = 1;
        public int  FacingDy { get; set; }
        public int  SkillDx  { get; set; }
        public int  SkillDy  { get; set; }

        public long NextFireTick  { get; set; }
        public long NextSkillTick { get; set; }

        public bool PendingFire  { get; set; }
        public int  FireDx       { get; set; }
        public int  FireDy       { get; set; }
        public bool PendingSkill { get; set; }

        public long SpeedUntil      { get; set; }
        public long PowerUntil      { get; set; }
        public long InvincibleUntil { get; set; }
        public bool HasShield       { get; set; }

        public int  Kills            { get; set; }
        public int  DamageDealt      { get; set; }
        public int  EliminationOrder { get; set; }
        public int  Ranking          { get; set; }
        public int  Points           { get; set; }
        public int  ItemsTaken       { get; set; }

        public int DbPlayerId { get; set; }

        public int TotalPoints { get; set; }

        private volatile GameLoop? _room;
        public GameLoop? Room { get => _room; set => _room = value; }

        public const int MAX_NICKNAME = 20;
        public const int MAX_CHAT     = 100;

        private readonly Socket _socket;
        private volatile bool _isConnected = true;

        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

        private DateTime _lastChatAt = DateTime.MinValue;

        public ClientSession(Socket socket, int playerId)
        {
            _socket  = socket;
            PlayerId = playerId;
            UdpToken = Random.Shared.Next(100000, int.MaxValue);
        }

        public async Task RunAsync()
        {
            Console.WriteLine($"[접속] ID:{PlayerId}  {_socket.RemoteEndPoint}");

            try
            {
                while (_isConnected)
                {
                    string? json = await PacketHelper.ReceiveAsync(_socket);
                    if (json == null) break;

                    await HandlePacketAsync(json);
                }
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset ||
                                             ex.SocketErrorCode == SocketError.ConnectionAborted ||
                                             ex.SocketErrorCode == SocketError.OperationAborted)
            {
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[에러] ID:{PlayerId}  {ex.Message}");
            }
            finally
            {
                Disconnect();
            }
        }

        private async Task HandlePacketAsync(string json)
        {
            int type;
            try
            {
                type = Newtonsoft.Json.Linq.JObject.Parse(json).Value<int?>("Type") ?? 0;
            }
            catch (Exception)
            {
                Console.WriteLine($"[경고] ID:{PlayerId} 깨진 패킷");
                return;
            }

            if (!LoggedIn && type != PacketType.LOGIN) return;

            switch (type)
            {
                case PacketType.LOGIN:
                    if (!LoggedIn) await HandleLoginAsync(json);
                    break;

                case PacketType.CHAT:
                    HandleChat(json);
                    break;

                case PacketType.SELECT:
                    HandleSelect(json);
                    break;

                case PacketType.READY:
                    HandleReady(json);
                    break;

                case PacketType.ROOM:
                    HandleRoom(json);
                    break;

                default:
                    Console.WriteLine($"[경고] 모르는 패킷 타입: {type}");
                    break;
            }
        }

        public static string CleanNickname(string? raw, int playerId)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (raw ?? "").Trim())
            {
                if (c == ',' || c == '|' || c == ';' || c == ':' || char.IsControl(c)) continue;
                sb.Append(c);
            }
            string nick = sb.ToString().Trim();
            if (nick.Length == 0)           nick = $"Player{playerId}";
            if (nick.Length > MAX_NICKNAME) nick = nick.Substring(0, MAX_NICKNAME);
            return nick;
        }

        private async Task HandleLoginAsync(string json)
        {
            LoginPacket? login = JsonConvert.DeserializeObject<LoginPacket>(json);
            if (login == null) return;

            string nick = CleanNickname(login.Nickname, PlayerId);
            Nickname = nick;
            SelectedCharacter = Math.Clamp(login.Character, 0, GameRules.Characters.Length - 1);
            Character = SelectedCharacter;

            string greeting;

            if (Db.IsAvailable)
            {
                try
                {
                    PlayerRecord player = await PlayerRepository.LoginAsync(nick);

                    if (!GameServer.Instance.TryClaimAccount(player.Id, PlayerId))
                    {
                        Console.WriteLine($"[로그인] 거부 — {player.Nickname} 은(는) 이미 접속 중");
                        await SendAsync(new NoticePacket
                        {
                            Type    = PacketType.PLAYER_OUT,
                            Message = $"{player.Nickname} 계정은 이미 접속 중입니다. 다른 닉네임으로 접속하세요."
                        });
                        Disconnect();
                        return;
                    }

                    DbPlayerId  = player.Id;
                    Nickname    = player.Nickname;
                    TotalPoints = player.TotalPoints;

                    greeting = player.GamesPlayed == 0
                        ? $"{Nickname}님, 처음 오셨네요! 환영합니다."
                        : $"{Nickname}님, 다시 오셨네요! 통산 {player.GamesPlayed}판 {player.Wins}승 · {player.TotalKills}킬 · 누적 {player.TotalPoints}점";

                    Task<string> rankText = RankTextAsync(Nickname);
                    Task<string> lastText = LastMatchTextAsync(Nickname);
                    greeting += await rankText + await lastText;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[DB] 로그인 실패 — 손님으로 입장 : {ex.Message}");
                    DbPlayerId = 0;
                    greeting   = $"{Nickname}님, 환영합니다. (DB 연결 실패 — 이번 판은 저장되지 않습니다)";
                }
            }
            else
            {
                greeting = $"{Nickname}님, 환영합니다. (DB 없이 실행 중 — 저장되지 않습니다)";
            }

            Console.WriteLine($"[로그인] {Nickname} (접속번호 {PlayerId} · DB id {DbPlayerId} · {GameRules.Character(Character).Name})");

            await SendAsync(new WelcomePacket
            {
                PlayerId    = PlayerId,
                Message     = greeting,
                Nickname    = Nickname,
                UdpToken    = UdpToken,
                Character   = Character,
                TotalPoints = TotalPoints,
                Stats       = GameRules.StatsText(),
            });
            if (!_isConnected) return;

            LoggedIn = true;

            GameServer.Instance.Rooms.Request(this, RoomRequestKind.Login, login.Room);
        }

        private void HandleChat(string json)
        {
            ChatPacket? chat = JsonConvert.DeserializeObject<ChatPacket>(json);
            string msg = (chat?.Message ?? "").Trim();
            if (msg.Length == 0) return;
            if (msg.Length > MAX_CHAT) msg = msg.Substring(0, MAX_CHAT);

            if ((DateTime.Now - _lastChatAt).TotalMilliseconds < 500) return;
            _lastChatAt = DateTime.Now;

            GameLoop? room = Room;
            Console.WriteLine($"[채팅 {room?.Code ?? "-"}] {Nickname} : {msg}");
            var echo = new ChatEchoPacket { Nickname = Nickname, Message = msg };
            if (room != null) room.Broadcast(echo);
            else _ = SendAsync(echo);
        }

        private void HandleSelect(string json)
        {
            SelectPacket? p = JsonConvert.DeserializeObject<SelectPacket>(json);
            if (p == null) return;
            if (p.Character < 0 || p.Character >= GameRules.Characters.Length) return;

            GameServer.Instance.Rooms.Request(this, RoomRequestKind.Select, value: p.Character);
        }

        private void HandleReady(string json)
        {
            ReadyPacket? p = JsonConvert.DeserializeObject<ReadyPacket>(json);
            if (p == null) return;

            Ready = p.Ready != 0;
            Room?.MarkLobbyDirty();
        }

        private void HandleRoom(string json)
        {
            RoomPacket? p = JsonConvert.DeserializeObject<RoomPacket>(json);
            if (p == null) return;

            RoomRequestKind? kind = p.Action switch
            {
                RoomAction.QUICK  => RoomRequestKind.Quick,
                RoomAction.CREATE => RoomRequestKind.Create,
                RoomAction.JOIN   => RoomRequestKind.Join,
                RoomAction.OPEN   => RoomRequestKind.Open,
                _                 => null,
            };
            if (kind == null) return;

            GameServer.Instance.Rooms.Request(this, kind.Value, p.Code);
        }

        private static async Task<string> RankTextAsync(string nickname)
        {
            if (!RedisCache.IsAvailable) return "";
            try
            {
                int? rank = await RankingCache.RankOfAsync(nickname);
                return rank == null ? "" : $" · 전체 {rank}위";
            }
            catch (Exception)
            {
                return "";
            }
        }

        private static async Task<string> LastMatchTextAsync(string nickname)
        {
            if (!MongoStore.IsAvailable) return "";
            try
            {
                var recent = await MatchLogRepository.RecentByNicknameAsync(nickname, 1);
                if (recent.Count == 0) return "";

                LogPlayer? me = recent[0].Players.Find(p => p.Nickname == nickname);
                return me == null ? "" : $" · 지난 판 {me.Ranking}위 ({me.Kills}킬 · {GameRules.MapNames[Math.Clamp(recent[0].Map, 0, 2)]})";
            }
            catch (Exception)
            {
                return "";
            }
        }

        public Task SendAsync(object packet) => SendFrameAsync(PacketHelper.Frame(packet));

        public async Task SendFrameAsync(byte[] frame)
        {
            if (!_isConnected) return;

            await _sendLock.WaitAsync();
            try
            {
                if (!_isConnected) return;
                await PacketHelper.SendFrameAsync(_socket, frame);
            }
            catch
            {
                Disconnect();
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public void Disconnect()
        {
            if (!_isConnected) return;
            _isConnected = false;

            Console.WriteLine($"[퇴장] {Nickname} (ID:{PlayerId})");

            try
            {
                _socket.Shutdown(SocketShutdown.Both);
                _socket.Close();
            }
            catch { }

            GameServer.Instance.RemoveSession(PlayerId);
            if (DbPlayerId != 0)
                GameServer.Instance.ReleaseAccount(DbPlayerId, PlayerId);

            GameLoop? room = Room;
            if (LoggedIn && room != null)
            {
                room.Broadcast(new NoticePacket
                {
                    Type    = PacketType.PLAYER_OUT,
                    Message = $"{Nickname}님이 나갔습니다."
                }, PlayerId);
                room.MarkLobbyDirty();
            }
        }
    }
}
