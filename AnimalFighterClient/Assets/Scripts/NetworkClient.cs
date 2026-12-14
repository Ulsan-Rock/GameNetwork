using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AnimalFighter
{
    /// <summary>
    /// 서버 접속 담당
    ///
    /// ═══════════════════════════════════════════════
    /// [3주차]
    /// 서버에 접속해서 닉네임을 보내고,
    /// 환영 메시지와 입장/퇴장 알림을 받습니다.
    ///
    /// 패킷 구조는 서버와 동일합니다.
    ///   [ 길이(4바이트) ][ JSON 데이터 ]
    /// ═══════════════════════════════════════════════
    /// </summary>
    public class NetworkClient
    {
        // ── 연결 정보 ──
        private static string SERVER_IP   => GameConfig.ServerIp;
        private const  int    SERVER_PORT = GameConfig.TCP_PORT;

        private TcpClient _client;
        private NetworkStream _stream;
        private volatile bool _isConnected;     // 수신 쓰레드와 메인 쓰레드가 같이 봄

        /// <summary>서버 주소가 틀렸을 때 기다리는 최대 시간 — 없으면 Windows 가 20초 넘게 붙잡고 있음</summary>
        private const int CONNECT_TIMEOUT_MS = 3000;

        public bool IsConnected => _isConnected;

        // 수신한 메시지를 메인 쓰레드로 전달하는 큐
        // (Unity는 다른 쓰레드에서 UI를 건드릴 수 없기 때문)
        private readonly ConcurrentQueue<string> _receiveQueue = new ConcurrentQueue<string>();

        /// <summary>
        /// [애니멀 파이터] 보내기는 한 번에 하나씩
        ///   채팅 · 준비 · 캐릭터 선택을 연달아 누르면 WriteAsync 가 겹칠 수 있습니다.
        ///   겹치면 길이 머리말과 본문이 섞여서 서버가 패킷을 못 읽습니다.
        /// </summary>
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

        // ═══════════════════════════════════════
        // 접속
        // ═══════════════════════════════════════
        public async Task<bool> ConnectAsync(string nickname, int character)
        {
            try
            {
                _client = new TcpClient { NoDelay = true };      // 채팅 · 준비를 모으지 말고 바로 보냄 (Nagle 끔)
                Task connect = _client.ConnectAsync(SERVER_IP, SERVER_PORT);
                if (await Task.WhenAny(connect, Task.Delay(CONNECT_TIMEOUT_MS)).ConfigureAwait(false) != connect)
                {
                    _client.Close();
                    throw new TimeoutException($"{CONNECT_TIMEOUT_MS / 1000}초 안에 서버가 답하지 않습니다");
                }
                await connect.ConfigureAwait(false);              // 실패했으면 여기서 예외
                _stream = _client.GetStream();
                _isConnected = true;

                Debug.Log($"[네트워크] 서버 접속 성공 ({SERVER_IP}:{SERVER_PORT})");

                // 수신 루프 시작 — 진짜 백그라운드 쓰레드에서 (UdpNetworkClient 설명 참고)
                _ = Task.Run(ReceiveLoopAsync);

                // 로그인 패킷 전송
                await SendAsync(new LoginMessage { Nickname = nickname, Character = character }).ConfigureAwait(false);

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[네트워크] 접속 실패: {ex.Message}");
                _isConnected = false;
                return false;
            }
        }

        // ═══════════════════════════════════════
        // 전송
        // ═══════════════════════════════════════
        public async Task SendAsync(object packet)
        {
            if (!_isConnected || _stream == null) return;

            try
            {
                string json = JsonUtilityWrapper.ToJson(packet);

                // 1. 문자열 → 바이트
                byte[] body = Encoding.UTF8.GetBytes(json);

                // 2. 길이를 4바이트로
                byte[] header = BitConverter.GetBytes(body.Length);

                // 3. [길이][데이터] 합치기
                byte[] full = new byte[header.Length + body.Length];
                Buffer.BlockCopy(header, 0, full, 0, header.Length);
                Buffer.BlockCopy(body, 0, full, header.Length, body.Length);

                // 4. 전송
                await _sendLock.WaitAsync().ConfigureAwait(false);
                try { await _stream.WriteAsync(full, 0, full.Length).ConfigureAwait(false); }
                finally { _sendLock.Release(); }

                Debug.Log($"[송신] {json}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[네트워크] 전송 실패: {ex.Message}");
                Disconnect();
            }
        }

        // ═══════════════════════════════════════
        // 수신 루프
        // ═══════════════════════════════════════
        private async Task ReceiveLoopAsync()
        {
            try
            {
                while (_isConnected)
                {
                    // 1. 길이 헤더 4바이트 읽기
                    byte[] header = await ReadExactAsync(4).ConfigureAwait(false);
                    if (header == null) break;

                    int bodyLength = BitConverter.ToInt32(header, 0);
                    if (bodyLength <= 0 || bodyLength > 65535) break;

                    // 2. 본문 읽기
                    byte[] body = await ReadExactAsync(bodyLength).ConfigureAwait(false);
                    if (body == null) break;

                    // 3. 문자열로 변환해서 큐에 넣기
                    string json = Encoding.UTF8.GetString(body);
                    _receiveQueue.Enqueue(json);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[네트워크] 수신 종료: {ex.Message}");
            }
            finally
            {
                Disconnect();
            }
        }

        /// <summary>정확히 count 바이트를 읽을 때까지 반복</summary>
        private async Task<byte[]> ReadExactAsync(int count)
        {
            byte[] buffer = new byte[count];
            int received = 0;

            while (received < count)
            {
                int n = await _stream.ReadAsync(buffer, received, count - received).ConfigureAwait(false);
                if (n == 0) return null;   // 연결 끊김
                received += n;
            }

            return buffer;
        }

        // ═══════════════════════════════════════
        // 메인 쓰레드에서 호출 — 받은 메시지 꺼내기
        // ═══════════════════════════════════════
        public bool TryGetMessage(out string json)
        {
            return _receiveQueue.TryDequeue(out json);
        }

        // ═══════════════════════════════════════
        // 연결 종료
        // ═══════════════════════════════════════
        public void Disconnect()
        {
            if (!_isConnected) return;
            _isConnected = false;

            try
            {
                _stream?.Close();
                _client?.Close();
            }
            catch { }

            Debug.Log("[네트워크] 연결 종료");
        }
    }

    /// <summary>
    /// 익명 객체를 JSON으로 만들기 위한 도우미
    /// (Unity의 JsonUtility는 익명 객체를 지원하지 않아서 직접 작성)
    /// </summary>
    public static class JsonUtilityWrapper
    {
        public static string ToJson(object obj)
        {
            if (obj == null) return "{}";

            var type = obj.GetType();
            var props = type.GetProperties();
            var sb = new StringBuilder();

            sb.Append("{");
            bool first = true;

            foreach (var p in props)
            {
                if (!first) sb.Append(",");
                first = false;

                object value = p.GetValue(obj);
                sb.Append("\"").Append(p.Name).Append("\":");

                if (value is string s)
                    sb.Append("\"").Append(EscapeJson(s)).Append("\"");
                else if (value is bool b)
                    sb.Append(b ? "true" : "false");
                else if (value == null)
                    sb.Append("null");
                else
                    sb.Append(value.ToString());
            }

            sb.Append("}");
            return sb.ToString();
        }

        /// <summary>JSON 문자열 안에 그대로 넣으면 안 되는 글자 처리 (\ " 줄바꿈 · 탭 · 제어 문자)</summary>
        private static string EscapeJson(string s)
        {
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"':  sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>JSON에서 특정 필드 값 꺼내기 (간단 파서)</summary>
        public static string GetString(string json, string key)
        {
            string pattern = "\"" + key + "\"";
            int idx = json.IndexOf(pattern, StringComparison.Ordinal);
            if (idx < 0) return "";

            idx = json.IndexOf(':', idx);
            if (idx < 0) return "";
            idx++;

            // 공백 건너뛰기
            while (idx < json.Length && json[idx] == ' ') idx++;

            if (idx >= json.Length) return "";

            // 문자열이면 따옴표 사이
            if (json[idx] == '"')
            {
                idx++;
                int end = idx;
                while (end < json.Length && json[end] != '"')
                {
                    if (json[end] == '\\') end++;
                    end++;
                }
                return Unescape(json.Substring(idx, end - idx));
            }
            else
            {
                // 숫자면 쉼표나 중괄호 전까지
                int end = idx;
                while (end < json.Length && json[end] != ',' && json[end] != '}') end++;
                return json.Substring(idx, end - idx).Trim();
            }
        }

        /// <summary>JSON 문자열 안의 \" \\ \n \uXXXX 를 원래 글자로</summary>
        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
                char n = s[++i];
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': break;
                    case 'u':
                        if (i + 4 < s.Length && int.TryParse(s.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out int code))
                        { sb.Append((char)code); i += 4; }
                        break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }

        public static int GetInt(string json, string key)
        {
            string v = GetString(json, key);
            return int.TryParse(v, out int result) ? result : 0;
        }
    }

    // ═══════════════════════════════════════
    // [애니멀 파이터] 보내는 패킷 (TCP)
    //
    //   JsonUtilityWrapper 가 "속성" 만 읽으므로 { get; set; } 으로 만듭니다.
    // ═══════════════════════════════════════
    public class LoginMessage  { public int Type { get; set; } = 1; public string Nickname { get; set; } = ""; public int Character { get; set; } }
    public class ChatMessage   { public int Type { get; set; } = 2; public string Message  { get; set; } = ""; }
    public class SelectMessage { public int Type { get; set; } = 3; public int Character { get; set; } }
    public class ReadyMessage  { public int Type { get; set; } = 4; public int Ready { get; set; } }
}
