using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace AnimalFighterServer
{
    /// <summary>
    /// 클라이언트 한 명과의 연결을 담당 (3주차)
    ///
    /// 클라이언트가 접속할 때마다 이 객체가 하나씩 만들어집니다.
    /// 수신 루프는 사람마다 따로 돕니다 (4주차 async — 한 명이 느려도 다른 사람은 안 멈춤).
    ///
    /// ★ 이 클래스의 "게임 상태" 칸(Hp · X · Y · Alive …)은 GameLoop 의 틱만 바꿉니다.
    ///   TCP 수신 쪽은 "원한다" 는 표시(SelectedCharacter · Ready)만 남기고,
    ///   실제 반영은 틱이 합니다. 그래서 lock 이 필요 없습니다. (6주차 구조)
    /// </summary>
    public class ClientSession
    {
        public int    PlayerId { get; private set; }
        public string Nickname { get; private set; } = "Unknown";

        // ── 접속 상태 ──
        public bool LoggedIn    { get; private set; }
        public bool IsConnected => _isConnected;

        /// <summary>[애니멀 파이터] HELLO 에 같이 와야 하는 UDP 토큰 (WELCOME 으로 알려줌)</summary>
        public int  UdpToken    { get; private set; }

        // ── 5주차 : 위치 ──
        public int X { get; set; }
        public int Y { get; set; }
        public int PrevX { get; set; }
        public int PrevY { get; set; }

        /// <summary>이 플레이어의 UDP 주소 (HELLO 로 등록)</summary>
        public System.Net.EndPoint? UdpEndPoint { get; set; }

        /// <summary>받아본 중 가장 큰 시퀀스 — 오래된 패킷 버리기 (5주차)</summary>
        public int LastSeq { get; set; }

        /// <summary>걸음에 실제로 쓴 시퀀스 — 클라 예측 맞추기용 영수증 (6주차)</summary>
        public int AckSeq { get; set; }

        /// <summary>다음 걸음이 가능해지는 틱 — 속도핵 방어 (6주차)</summary>
        public long NextStepTick { get; set; }

        // ═══════════════════════════════════════
        // [애니멀 파이터] 대기실
        // ═══════════════════════════════════════

        /// <summary>대기실에서 고른 캐릭터 (다음 판부터 적용)</summary>
        public int  SelectedCharacter { get; set; }

        /// <summary>지금 쓰는 캐릭터 — 판 도중에는 판 시작 때 것으로 고정</summary>
        public int  Character { get; set; }

        public bool Ready { get; set; }

        // ═══════════════════════════════════════
        // [애니멀 파이터] 전투 상태 — 전부 서버만 바꿉니다
        // ═══════════════════════════════════════

        public bool InMatch { get; set; }          // 이번 판 참가자인가
        public bool Alive   { get; set; }
        public int  Hp      { get; set; }
        public int  MaxHp   { get; set; }
        public int  FacingDx { get; set; } = 1;    // 바라보는 방향 (마지막으로 걸은 방향)
        public int  FacingDy { get; set; }
        public int  SkillDx  { get; set; }         // SKILL 패킷이 알려준 방향 (0,0 이면 FacingDx/Dy)
        public int  SkillDy  { get; set; }

        public long NextFireTick  { get; set; }
        public long NextSkillTick { get; set; }

        // 쏠래 · 스킬 쓸래 — 받는 쪽이 표시만 하고 틱이 꺼내 씀
        public bool PendingFire  { get; set; }
        public int  FireDx       { get; set; }
        public int  FireDy       { get; set; }
        public bool PendingSkill { get; set; }

        // 버프 (끝나는 틱)
        public long SpeedUntil      { get; set; }
        public long PowerUntil      { get; set; }
        public long InvincibleUntil { get; set; }
        public bool HasShield       { get; set; }

        // 이번 판 기록
        public int  Kills            { get; set; }
        public int  DamageDealt      { get; set; }
        public int  EliminationOrder { get; set; }   // 0 = 탈락 안 함
        public int  Ranking          { get; set; }
        public int  Points           { get; set; }   // 이번 판에 받은 포인트
        public int  ItemsTaken       { get; set; }

        // ── 8주차 : DB ──

        /// <summary>
        /// DB 의 players.id (로그인할 때 채워집니다)
        ///
        ///   PlayerId     접속할 때마다 새로 받는 번호 (서버를 끄면 사라짐)
        ///   DbPlayerId   DB 에 영원히 남는 번호
        ///
        /// 0 이면 DB 없이 들어온 손님입니다. 결과가 저장되지 않습니다.
        /// </summary>
        public int DbPlayerId { get; set; }

        /// <summary>DB 에 저장된 누적 포인트 (로그인할 때 읽어 옴)</summary>
        public int TotalPoints { get; set; }

        /// <summary>닉네임 최대 길이 — players.nickname VARCHAR(20) 과 같아야 합니다</summary>
        public const int MAX_NICKNAME = 20;
        public const int MAX_CHAT     = 100;

        private readonly Socket _socket;
        private volatile bool _isConnected = true;

        /// <summary>
        /// [애니멀 파이터] 보내기 순서 지키기
        ///
        /// 틱 루프(피격 · 킬 알림)와 저장 작업자(랭킹 알림)가 같은 소켓에 동시에 보낼 수 있습니다.
        /// 큰 패킷이 반쯤 나간 사이에 다른 패킷이 끼면 길이 머리말이 어긋나 연결이 깨집니다.
        /// 한 번에 하나씩만 보내도록 줄을 세웁니다. (4주차 async + 잠금)
        /// </summary>
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

        private DateTime _lastChatAt = DateTime.MinValue;

        public ClientSession(Socket socket, int playerId)
        {
            _socket  = socket;
            PlayerId = playerId;
            UdpToken = Random.Shared.Next(100000, int.MaxValue);
        }

        // ═══════════════════════════════════════
        // 수신 루프 — 클라이언트가 보낸 패킷을 계속 받음
        // ═══════════════════════════════════════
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
            catch (Exception ex)
            {
                Console.WriteLine($"[에러] ID:{PlayerId}  {ex.Message}");
            }
            finally
            {
                Disconnect();
            }
        }

        // ═══════════════════════════════════════
        // 패킷 처리
        // ═══════════════════════════════════════
        private async Task HandlePacketAsync(string json)
        {
            dynamic? packet;
            try { packet = JsonConvert.DeserializeObject(json); }
            catch (JsonException) { Console.WriteLine($"[경고] ID:{PlayerId} 깨진 JSON"); return; }
            if (packet == null || packet.Type == null) return;

            int type = (int)packet.Type;

            // 로그인 전에는 로그인만 받습니다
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

                default:
                    Console.WriteLine($"[경고] 모르는 패킷 타입: {type}");
                    break;
            }
        }

        /// <summary>
        /// 닉네임 다듬기
        ///
        /// ★ , | ; : 는 UDP 패킷과 점수판의 구분자입니다.
        ///   닉네임에 "|" 가 들어가면 STATE 를 읽는 쪽에서 칸이 밀립니다.
        ///   (패킷 모양을 깨뜨리는 입력 — 8주차 인젝션과 같은 종류의 문제)
        /// </summary>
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

        /// <summary>
        /// 로그인 처리
        ///
        /// ── 8주차 : DB 에서 플레이어를 찾거나 만듭니다 ──
        ///   이 함수는 "이 사람 전용" 수신 루프에서 돌기 때문에
        ///   DB 를 기다리는 동안 멈추는 건 이 사람의 로그인뿐입니다. 게임 루프는 계속 돕니다.
        /// </summary>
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

                    // ── 같은 계정이 이미 접속해 있으면 막기 (8주차) ──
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
                    Nickname    = player.Nickname;     // ★ DB 에 있는 이름이 진짜입니다
                    TotalPoints = player.TotalPoints;

                    greeting = player.GamesPlayed == 0
                        ? $"{Nickname}님, 처음 오셨네요! 환영합니다."
                        : $"{Nickname}님, 다시 오셨네요! 통산 {player.GamesPlayed}판 {player.Wins}승 · {player.TotalKills}킬 · 누적 {player.TotalPoints}점";

                    // ── 9주차 : 전체 순위 (Redis) ──
                    greeting += await RankTextAsync(Nickname);

                    // ── 10주차 : 지난 판 기록 (MongoDB) ──
                    greeting += await LastMatchTextAsync(Nickname);
                }
                catch (Exception ex)
                {
                    // DB 가 죽어 있어도 게임은 됩니다. 저장만 안 됩니다.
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
            });

            // 대기실에서 돌아다닐 자리 (가운데쯤 아무 데나)
            X = PrevX = Random.Shared.Next(4, GameRules.MAP_W - 4);
            Y = PrevY = Random.Shared.Next(3, GameRules.MAP_H - 3);

            LoggedIn = true;

            // 판이 진행 중이면 지금 상황을, 대기실이면 대기실 상태를 알려 줍니다
            await GameServer.Instance.Loop.SendCurrentStateAsync(this);

            GameServer.Instance.Broadcast(new NoticePacket
            {
                Type    = PacketType.PLAYER_IN,
                Message = $"{Nickname}님이 입장했습니다."
            }, exceptPlayerId: PlayerId);

            GameServer.Instance.Loop.MarkLobbyDirty();
        }

        /// <summary>
        /// [애니멀 파이터] 채팅
        ///
        /// 길이 제한 + 0.5초에 한 번 (도배 방지). 받은 내용은 그대로 모두에게 돌려줍니다.
        /// </summary>
        private void HandleChat(string json)
        {
            ChatPacket? chat = JsonConvert.DeserializeObject<ChatPacket>(json);
            string msg = (chat?.Message ?? "").Trim();
            if (msg.Length == 0) return;
            if (msg.Length > MAX_CHAT) msg = msg.Substring(0, MAX_CHAT);

            if ((DateTime.Now - _lastChatAt).TotalMilliseconds < 500) return;
            _lastChatAt = DateTime.Now;

            Console.WriteLine($"[채팅] {Nickname} : {msg}");
            GameServer.Instance.Broadcast(new ChatEchoPacket { Nickname = Nickname, Message = msg });
        }

        /// <summary>[애니멀 파이터] 캐릭터 고르기 — 판 도중이면 다음 판부터</summary>
        private void HandleSelect(string json)
        {
            SelectPacket? p = JsonConvert.DeserializeObject<SelectPacket>(json);
            if (p == null) return;
            if (p.Character < 0 || p.Character >= GameRules.Characters.Length) return;

            SelectedCharacter = p.Character;
            GameServer.Instance.Loop.MarkLobbyDirty();
        }

        /// <summary>[애니멀 파이터] 준비 / 준비 취소</summary>
        private void HandleReady(string json)
        {
            ReadyPacket? p = JsonConvert.DeserializeObject<ReadyPacket>(json);
            if (p == null) return;

            Ready = p.Ready != 0;
            GameServer.Instance.Loop.MarkLobbyDirty();
        }

        /// <summary>
        /// [9주차] 인사말 뒤에 붙일 전체 순위 — " · 전체 2위"
        /// ★ 순위 하나 못 읽었다고 로그인이 실패하면 안 됩니다.
        /// </summary>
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

        /// <summary>[10주차] 인사말 뒤에 붙일 지난 판 기록 (MongoDB)</summary>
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

        // ═══════════════════════════════════════
        // 전송
        // ═══════════════════════════════════════
        public Task SendAsync(object packet) => SendFrameAsync(PacketHelper.Frame(packet));

        /// <summary>이미 [길이][JSON] 으로 만든 패킷 보내기 (Broadcast 가 한 번 만든 것을 같이 씀)</summary>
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

        // ═══════════════════════════════════════
        // 연결 종료
        // ═══════════════════════════════════════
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

            if (LoggedIn)
            {
                GameServer.Instance.Broadcast(new NoticePacket
                {
                    Type    = PacketType.PLAYER_OUT,
                    Message = $"{Nickname}님이 나갔습니다."
                });
                GameServer.Instance.Loop.MarkLobbyDirty();
            }
        }
    }
}
