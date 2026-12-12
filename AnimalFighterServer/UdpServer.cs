using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace AnimalFighterServer
{
    /// <summary>[애니멀 파이터] 조작 종류</summary>
    public enum InputKind
    {
        Move  = 0,   // 이쪽으로 갈래
        Fire  = 1,   // 이쪽으로 쏠래
        Skill = 2,   // 스킬 쓸래
        Hello = 3,   // UDP 주소 등록 (Seq 자리에 토큰)
    }

    /// <summary>
    /// 클라이언트가 보낸 조작 하나
    ///
    /// 좌표가 아니라 방향입니다.
    /// 좌표 · 총알 · 맞았는지는 전부 서버가 계산합니다. (GameLoop)
    /// </summary>
    public struct InputCommand
    {
        public InputKind Kind;
        public int       PlayerId;
        public int       Seq;       // HELLO 일 때는 UDP 토큰
        public int       Dx;
        public int       Dy;
        public EndPoint  From;      // 실제로 패킷이 날아온 주소
    }

    /// <summary>
    /// ═══════════════════════════════════════════════
    ///  UDP 입출력 담당
    ///
    ///  ★ 5주차와 달라진 점
    ///
    ///    5주차 : 받자마자 그 자리에서 위치를 바꿨습니다
    ///    6주차 : 받으면 큐에 넣기만 합니다
    ///
    ///    판정은 전부 GameLoop 의 틱 안에서 합니다.
    ///    받는 쪽과 판정하는 쪽을 떼어놓으면
    ///    "여러 패킷이 동시에 들어와서 꼬이는" 문제가 없어집니다.
    ///
    ///  ★ 속도핵을 막는 코드가 여기 없다는 점을 봐두세요
    ///
    ///    받는 쪽에서 "너무 빨리 보내네" 를 세는 방법도 있습니다.
    ///    그런데 네트워크가 잠깐 끊겼다 돌아온 사람은
    ///    그동안의 입력이 한꺼번에 도착합니다. 정상인데 차단됩니다.
    ///
    ///    그래서 받는 쪽을 조이지 않습니다.
    ///    쓰는 쪽이 자기 속도로 꺼내 씁니다.
    ///    → GameLoop.StepPlayers()
    /// ═══════════════════════════════════════════════
    /// </summary>
    public class UdpServer
    {
        public const int UDP_PORT = 7778;

        private Socket _socket = null!;

        /// <summary>수신 루프가 넣고, 틱 루프가 꺼내 갑니다</summary>
        public readonly ConcurrentQueue<InputCommand> Inputs = new ConcurrentQueue<InputCommand>();

        public Task StartAsync()
        {
            _socket = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Dgram,
                ProtocolType.Udp);

            _socket.Bind(new IPEndPoint(IPAddress.Any, UDP_PORT));

            // 클라이언트가 꺼졌을 때 Windows 가 돌려주는 ICMP 를 무시합니다
            try
            {
                _socket.IOControl((IOControlCode)(-1744830452),
                                  new byte[] { 0, 0, 0, 0 }, null);
            }
            catch { }

            Console.WriteLine($"[UDP] 포트 {UDP_PORT}번에서 조작을 기다립니다");

            _ = ReceiveLoopAsync();
            return Task.CompletedTask;
        }

        // ═══════════════════════════════════════
        // 수신 — 큐에 넣기만 합니다
        // ═══════════════════════════════════════
        private async Task ReceiveLoopAsync()
        {
            byte[] buffer = new byte[2048];
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);

            while (true)
            {
                try
                {
                    var r = await _socket.ReceiveFromAsync(
                        new ArraySegment<byte>(buffer), SocketFlags.None, from);

                    string msg = Encoding.UTF8.GetString(buffer, 0, r.ReceivedBytes);

                    Enqueue(msg, r.RemoteEndPoint);
                }
                catch (SocketException se)
                    when (se.SocketErrorCode == SocketError.ConnectionReset)
                {
                    // 클라이언트 하나가 꺼진 것일 뿐입니다
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[UDP 수신 에러] {ex.Message}");
                    await Task.Delay(100);
                }
            }
        }

        /// <summary>
        /// MOVE|플레이어ID|시퀀스|DX|DY
        /// FIRE|플레이어ID|시퀀스|DX|DY       [애니멀 파이터]
        /// SKILL|플레이어ID|시퀀스|DX|DY      [애니멀 파이터] 스킬 방향 (0|0 이면 마지막으로 걸은 쪽)
        /// HELLO|플레이어ID|토큰              [애니멀 파이터]
        /// </summary>
        private void Enqueue(string msg, EndPoint from)
        {
            string[] parts = msg.Split('|');
            if (parts.Length < 3) return;

            InputKind kind;
            switch (parts[0])
            {
                case UdpPacket.MOVE:  kind = InputKind.Move;  break;
                case UdpPacket.FIRE:  kind = InputKind.Fire;  break;
                case UdpPacket.SKILL: kind = InputKind.Skill; break;
                case UdpPacket.HELLO: kind = InputKind.Hello; break;
                default: return;
            }

            if (!int.TryParse(parts[1], out int playerId)) return;
            if (!int.TryParse(parts[2], out int seq))      return;

            int dx = 0, dy = 0;
            if (kind != InputKind.Hello)
            {
                if (parts.Length < 5) return;
                if (!int.TryParse(parts[3], out dx)) return;
                if (!int.TryParse(parts[4], out dy)) return;
            }

            // 여기서는 아무것도 판단하지 않습니다.
            // 보낸 주소를 같이 담아서 틱 루프로 넘길 뿐입니다.
            Inputs.Enqueue(new InputCommand
            {
                Kind     = kind,
                PlayerId = playerId,
                Seq      = seq,
                Dx       = dx,
                Dy       = dy,
                From     = from,
            });
        }

        // ═══════════════════════════════════════
        // 송신
        // ═══════════════════════════════════════
        public async Task SendToAsync(EndPoint to, string msg)
        {
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(msg);
                await _socket.SendToAsync(new ArraySegment<byte>(data), SocketFlags.None, to);
            }
            catch
            {
                // UDP 는 실패해도 넘어갑니다. 다음 틱에 또 보냅니다.
            }
        }
    }
}
