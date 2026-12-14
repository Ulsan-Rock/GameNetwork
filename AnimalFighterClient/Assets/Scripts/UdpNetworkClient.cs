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
        public int Kind;
    }

    public class RemoteBullet
    {
        public int BulletId;
        public int X, Y;
        public int OwnerId;
        public int Dx, Dy;
    }

    public class UdpNetworkClient
    {
        private Socket _socket;
        private IPEndPoint _serverEndPoint;
        private volatile bool _isRunning;
        private int _playerId;
        private int _token;
        private int _seq;

        private readonly ConcurrentQueue<string> _stateQueue  = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _itemQueue   = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _bulletQueue = new ConcurrentQueue<string>();

        private long _stateTick = -1, _bulletTick = -1, _itemTick = -1;

        public int StaleDropped { get; private set; }

        public int ForeignDropped { get; private set; }

        public bool IsRunning => _isRunning;

        public void Start(int playerId, int token, IPAddress server)
        {
            _playerId = playerId;
            _token    = token;

            try
            {
                _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                _socket.Bind(new IPEndPoint(IPAddress.Any, 0));
                IgnoreServerDownError();

                if (server == null || server.AddressFamily != AddressFamily.InterNetwork) server = ResolveIPv4(GameConfig.ServerIp);
                _serverEndPoint = new IPEndPoint(server, GameConfig.UDP_PORT);
                _isRunning = true;

                _ = Task.Run(ReceiveLoopAsync);
                SendHello();

                Debug.Log($"[UDP] 시작 (PlayerId {playerId})");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UDP] 시작 실패 : {ex.Message}");
                _isRunning = false;
            }
        }

        private static IPAddress ResolveIPv4(string host)
        {
            if (IPAddress.TryParse(host, out IPAddress ip)) return ip;
            foreach (IPAddress a in Dns.GetHostAddresses(host))
                if (a.AddressFamily == AddressFamily.InterNetwork) return a;
            throw new SocketException((int)SocketError.HostNotFound);
        }

        private void IgnoreServerDownError()
        {
            if (_socket == null) return;
            try
            {
                const int SIO_UDP_CONNRESET = -1744830452;
                _socket.IOControl((IOControlCode)SIO_UDP_CONNRESET, new byte[] { 0, 0, 0, 0 }, null);
            }
            catch
            {
            }
        }

        public void SendHello()
        {
            if (!_isRunning) return;
            SendRawAsync($"HELLO|{_playerId}|{_token}");
        }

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
                await _socket.SendToAsync(new ArraySegment<byte>(data), SocketFlags.None, _serverEndPoint).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        private async Task ReceiveLoopAsync()
        {
            byte[] buffer = new byte[8192];
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);

            while (_isRunning)
            {
                try
                {
                    var result = await _socket.ReceiveFromAsync(new ArraySegment<byte>(buffer), SocketFlags.None, from).ConfigureAwait(false);

                    if (result.RemoteEndPoint is IPEndPoint ep &&
                        (!ep.Address.Equals(_serverEndPoint.Address) || ep.Port != _serverEndPoint.Port))
                    {
                        ForeignDropped++;
                        continue;
                    }

                    string msg = Encoding.UTF8.GetString(buffer, 0, result.ReceivedBytes);

                    if      (msg.StartsWith("STATE"))   _stateQueue.Enqueue(msg);
                    else if (msg.StartsWith("BULLETS")) _bulletQueue.Enqueue(msg);
                    else if (msg.StartsWith("ITEMS"))   _itemQueue.Enqueue(msg);
                }
                catch (SocketException se) when (se.SocketErrorCode == SocketError.ConnectionReset ||
                                                 se.SocketErrorCode == SocketError.MessageSize)
                {
                    continue;
                }
                catch (Exception ex)
                {
                    if (!_isRunning) break;
                    Debug.LogWarning($"[UDP] 수신 오류 : {ex.Message}");
                    await Task.Delay(100).ConfigureAwait(false);
                }
            }
        }

        private string TakeNewest(ConcurrentQueue<string> queue, ref long lastTick)
        {
            string best = null;
            long before = lastTick, bestTick = lastTick;

            while (queue.TryDequeue(out string msg))
            {
                long tick = ReadTick(msg);
                if (tick <= before) { StaleDropped++; continue; }
                if (tick > bestTick) { bestTick = tick; best = msg; }
            }

            if (best != null) lastTick = bestTick;
            return best;
        }

        private static long ReadTick(string msg)
        {
            int a = msg.IndexOf('|');
            if (a < 0) return -1;
            int b = msg.IndexOf('|', a + 1);
            string t = b < 0 ? msg.Substring(a + 1) : msg.Substring(a + 1, b - a - 1);
            return long.TryParse(t, out long tick) ? tick : -1;
        }

        public bool TryGetLatestState(out List<RemotePlayer> players, out int ackSeq)
        {
            players = null;
            ackSeq  = 0;

            string latest = TakeNewest(_stateQueue, ref _stateTick);
            if (latest == null) return false;

            string[] head = latest.Split('|');
            if (head.Length >= 3) int.TryParse(head[2], out ackSeq);

            players = new List<RemotePlayer>();
            foreach (string[] f in Rows(latest, 3))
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

        public bool TryGetLatestItems(out List<RemoteItem> items)
        {
            items = null;
            string latest = TakeNewest(_itemQueue, ref _itemTick);
            if (latest == null) return false;

            items = new List<RemoteItem>();
            foreach (string[] f in Rows(latest, 2))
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

        public bool TryGetLatestBullets(out List<RemoteBullet> bullets)
        {
            bullets = null;
            string latest = TakeNewest(_bulletQueue, ref _bulletTick);
            if (latest == null) return false;

            bullets = new List<RemoteBullet>();
            foreach (string[] f in Rows(latest, 2))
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

        private static IEnumerable<string[]> Rows(string packet, int skip)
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
