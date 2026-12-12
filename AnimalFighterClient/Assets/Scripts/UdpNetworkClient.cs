using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace AnimalFighter
{
    /// <summary>STATE 한 줄 — 플레이어 한 명</summary>
    public class RemotePlayer
    {
        public int    PlayerId;
        public string Nickname;
        public int    X, Y;
        public int    Hp, MaxHp;
        public int    Character;
        public int    Flags;
        public int    FacingDx, FacingDy;

        public bool Alive   => (Flags & GameConfig.FLAG_ALIVE) != 0;
        public bool InMatch => (Flags & GameConfig.FLAG_IN_MATCH) != 0;
    }

    public class RemoteItem
    {
        public int ItemId;
        public int X, Y;
        public int Kind;     // ItemType
    }

    public class RemoteBullet
    {
        public int BulletId;
        public int X, Y;
        public int OwnerId;  // 0 = 맵이 쏜 총알
        public int Dx, Dy;   // 날아가는 방향 (그림을 돌릴 때)
    }

    /// <summary>
    /// UDP 통신 (5주차 위치 동기화 → 6주차 "의도" 보내기)
    ///
    ///   보내기 (내 의도)
    ///     HELLO|id|토큰          주소 등록 — WELCOME 에서 받은 토큰을 같이 보냄
    ///     MOVE |id|seq|dx|dy     이쪽으로 갈래
    ///     FIRE |id|seq|dx|dy     이쪽으로 쏠래
    ///     SKILL|id|seq|dx|dy     스킬 쓸래 (보는 방향)
    ///
    ///   받기 (서버가 정한 결과, 초당 30번)
    ///     STATE · BULLETS · ITEMS — 큐에 넣어두고 메인 쓰레드가 최신 것만 꺼내 씁니다
    ///
    ///   ★ 좌표 · HP · 맞았는지는 보내지 않습니다. 서버가 정합니다.
    /// </summary>
    public class UdpNetworkClient
    {
        private Socket _socket;
        private IPEndPoint _serverEndPoint;
        private bool _isRunning;
        private int _playerId;
        private int _token;
        private int _seq;

        private readonly ConcurrentQueue<string> _stateQueue  = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _itemQueue   = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _bulletQueue = new ConcurrentQueue<string>();

        public bool IsRunning => _isRunning;

        public void Start(int playerId, int token)
        {
            _playerId = playerId;
            _token    = token;

            try
            {
                _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                _socket.Bind(new IPEndPoint(IPAddress.Any, 0));
                IgnoreServerDownError();

                _serverEndPoint = new IPEndPoint(IPAddress.Parse(GameConfig.ServerIp), GameConfig.UDP_PORT);
                _isRunning = true;

                _ = ReceiveLoopAsync();
                SendHello();

                Debug.Log($"[UDP] 시작 (PlayerId {playerId})");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UDP] 시작 실패 : {ex.Message}");
                _isRunning = false;
            }
        }

        /// <summary>서버가 꺼지면 Windows 가 돌려주는 ICMP 를 무시 (안 하면 수신 루프가 죽음)</summary>
        private void IgnoreServerDownError()
        {
            if (_socket == null) return;
            try
            {
                const int SIO_UDP_CONNRESET = -1744830452;   // 0x9800000C
                _socket.IOControl((IOControlCode)SIO_UDP_CONNRESET, new byte[] { 0, 0, 0, 0 }, null);
            }
            catch
            {
                // Windows 가 아니면 없는 기능입니다
            }
        }

        // ═══════════════════════════════════════
        // 보내기
        // ═══════════════════════════════════════

        /// <summary>주소 등록 — 처음 한 번 + 2초마다 (UDP 는 사라질 수 있으니 반복)</summary>
        public void SendHello()
        {
            if (!_isRunning) return;
            SendRawAsync($"HELLO|{_playerId}|{_token}");
        }

        /// <summary>이쪽으로 갈래 — 돌려주는 값 : 이 입력의 번호 (예측 맞추기용)</summary>
        public int SendDirection(int dx, int dy)
        {
            if (!_isRunning || _socket == null) return 0;
            _seq++;
            SendRawAsync($"MOVE|{_playerId}|{_seq}|{dx}|{dy}");
            return _seq;
        }

        public void SendFire(int dx, int dy)
        {
            if (!_isRunning || _socket == null) return;
            _seq++;
            SendRawAsync($"FIRE|{_playerId}|{_seq}|{dx}|{dy}");
        }

        /// <summary>스킬 — 지금 보고 있는 방향을 같이 보냄 (토끼 깡총 · 여우 부채꼴 방향)</summary>
        public void SendSkill(int dx, int dy)
        {
            if (!_isRunning || _socket == null) return;
            _seq++;
            SendRawAsync($"SKILL|{_playerId}|{_seq}|{Mathf.Clamp(dx, -1, 1)}|{Mathf.Clamp(dy, -1, 1)}");
        }

        private async void SendRawAsync(string msg)
        {
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(msg);
                await _socket.SendToAsync(new ArraySegment<byte>(data), SocketFlags.None, _serverEndPoint);
            }
            catch
            {
                // UDP 는 실패해도 넘어갑니다
            }
        }

        // ═══════════════════════════════════════
        // 받기
        // ═══════════════════════════════════════
        private async Task ReceiveLoopAsync()
        {
            byte[] buffer = new byte[8192];
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);

            while (_isRunning)
            {
                try
                {
                    var result = await _socket.ReceiveFromAsync(new ArraySegment<byte>(buffer), SocketFlags.None, from);
                    string msg = Encoding.UTF8.GetString(buffer, 0, result.ReceivedBytes);

                    if      (msg.StartsWith("STATE"))   _stateQueue.Enqueue(msg);
                    else if (msg.StartsWith("BULLETS")) _bulletQueue.Enqueue(msg);
                    else if (msg.StartsWith("ITEMS"))   _itemQueue.Enqueue(msg);
                }
                catch (SocketException se) when (se.SocketErrorCode == SocketError.ConnectionReset)
                {
                    continue;
                }
                catch (Exception ex)
                {
                    if (_isRunning) Debug.LogWarning($"[UDP] 수신 중단 : {ex.Message}");
                    break;
                }
            }
        }

        /// <summary>
        /// 가장 최신 STATE 하나만 꺼냅니다 (5주차 : 지난 위치는 필요 없음)
        ///
        /// STATE|AckSeq|id,닉,x,y,hp,maxHp,캐릭터,상태,방향x,방향y|...
        /// </summary>
        public bool TryGetLatestState(out List<RemotePlayer> players, out int ackSeq)
        {
            players = null;
            ackSeq  = 0;

            string latest = null;
            while (_stateQueue.TryDequeue(out string msg)) latest = msg;
            if (latest == null) return false;

            string[] head = latest.Split('|');
            if (head.Length >= 2) int.TryParse(head[1], out ackSeq);

            players = new List<RemotePlayer>();
            foreach (string[] f in Rows(latest, 2))
            {
                if (f.Length < 10) continue;
                if (!int.TryParse(f[0], out int id)) continue;

                var p = new RemotePlayer { PlayerId = id, Nickname = f[1] };
                int.TryParse(f[2], out p.X);
                int.TryParse(f[3], out p.Y);
                int.TryParse(f[4], out p.Hp);
                int.TryParse(f[5], out p.MaxHp);
                int.TryParse(f[6], out p.Character);
                int.TryParse(f[7], out p.Flags);
                int.TryParse(f[8], out p.FacingDx);
                int.TryParse(f[9], out p.FacingDy);
                players.Add(p);
            }
            return true;
        }

        /// <summary>ITEMS|id,x,y,종류|...</summary>
        public bool TryGetLatestItems(out List<RemoteItem> items)
        {
            items = null;
            string latest = null;
            while (_itemQueue.TryDequeue(out string msg)) latest = msg;
            if (latest == null) return false;

            items = new List<RemoteItem>();
            foreach (string[] f in Rows(latest))
            {
                if (f.Length < 4) continue;
                if (!int.TryParse(f[0], out int id)) continue;
                var it = new RemoteItem { ItemId = id };
                int.TryParse(f[1], out it.X);
                int.TryParse(f[2], out it.Y);
                int.TryParse(f[3], out it.Kind);
                items.Add(it);
            }
            return true;
        }

        /// <summary>BULLETS|id,x,y,쏜사람,방향x,방향y|...</summary>
        public bool TryGetLatestBullets(out List<RemoteBullet> bullets)
        {
            bullets = null;
            string latest = null;
            while (_bulletQueue.TryDequeue(out string msg)) latest = msg;
            if (latest == null) return false;

            bullets = new List<RemoteBullet>();
            foreach (string[] f in Rows(latest))
            {
                if (f.Length < 4) continue;
                if (!int.TryParse(f[0], out int id)) continue;
                var b = new RemoteBullet { BulletId = id };
                int.TryParse(f[1], out b.X);
                int.TryParse(f[2], out b.Y);
                int.TryParse(f[3], out b.OwnerId);
                if (f.Length >= 6) { int.TryParse(f[4], out b.Dx); int.TryParse(f[5], out b.Dy); }
                bullets.Add(b);
            }
            return true;
        }

        private static IEnumerable<string[]> Rows(string packet, int skip = 1)
        {
            string[] parts = packet.Split('|');
            for (int i = skip; i < parts.Length; i++)
                if (parts[i].Length > 0) yield return parts[i].Split(',');
        }

        public void Stop()
        {
            _isRunning = false;
            try { _socket?.Close(); } catch { }
            _socket = null;
            Debug.Log("[UDP] 종료");
        }
    }
}
