using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AnimalFighter
{
    public class NetworkClient
    {
        private static string SERVER_IP   => GameConfig.ServerIp;
        private const  int    SERVER_PORT = GameConfig.TCP_PORT;

        private TcpClient _client;
        private NetworkStream _stream;
        private volatile bool _isConnected;

        private const int CONNECT_TIMEOUT_MS = 3000;

        public bool IsConnected => _isConnected;

        public System.Net.IPAddress ServerAddress { get; private set; }

        private readonly ConcurrentQueue<string> _receiveQueue = new ConcurrentQueue<string>();

        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

        public async Task<bool> ConnectAsync(string nickname, int character, string room = "")
        {
            try
            {
                _client = new TcpClient { NoDelay = true };
                Task connect = _client.ConnectAsync(SERVER_IP, SERVER_PORT);
                if (await Task.WhenAny(connect, Task.Delay(CONNECT_TIMEOUT_MS)).ConfigureAwait(false) != connect)
                {
                    _client.Close();
                    throw new TimeoutException($"{CONNECT_TIMEOUT_MS / 1000}초 안에 서버가 답하지 않습니다");
                }
                await connect.ConfigureAwait(false);
                ServerAddress = ((System.Net.IPEndPoint)_client.Client.RemoteEndPoint).Address;
                if (ServerAddress.IsIPv4MappedToIPv6) ServerAddress = ServerAddress.MapToIPv4();
                _stream = _client.GetStream();
                _isConnected = true;

                Debug.Log($"[네트워크] 서버 접속 성공 ({SERVER_IP}:{SERVER_PORT})");

                _ = Task.Run(ReceiveLoopAsync);

                await SendAsync(new LoginMessage { Nickname = nickname, Character = character, Room = room ?? "" }).ConfigureAwait(false);

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[네트워크] 접속 실패: {ex.Message}");
                _isConnected = false;
                return false;
            }
        }

        public async Task SendAsync(object packet)
        {
            if (!_isConnected || _stream == null) return;

            try
            {
                string json = JsonUtilityWrapper.ToJson(packet);

                byte[] body = Encoding.UTF8.GetBytes(json);

                byte[] header = BitConverter.GetBytes(body.Length);

                byte[] full = new byte[header.Length + body.Length];
                Buffer.BlockCopy(header, 0, full, 0, header.Length);
                Buffer.BlockCopy(body, 0, full, header.Length, body.Length);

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

        private async Task ReceiveLoopAsync()
        {
            try
            {
                while (_isConnected)
                {
                    byte[] header = await ReadExactAsync(4).ConfigureAwait(false);
                    if (header == null) break;

                    int bodyLength = BitConverter.ToInt32(header, 0);
                    if (bodyLength <= 0 || bodyLength > 65535) break;

                    byte[] body = await ReadExactAsync(bodyLength).ConfigureAwait(false);
                    if (body == null) break;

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

        private async Task<byte[]> ReadExactAsync(int count)
        {
            byte[] buffer = new byte[count];
            int received = 0;

            while (received < count)
            {
                int n = await _stream.ReadAsync(buffer, received, count - received).ConfigureAwait(false);
                if (n == 0) return null;
                received += n;
            }

            return buffer;
        }

        public bool TryGetMessage(out string json)
        {
            return _receiveQueue.TryDequeue(out json);
        }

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

        public static string GetString(string json, string key)
        {
            string pattern = "\"" + key + "\"";
            int idx = json.IndexOf(pattern, StringComparison.Ordinal);
            if (idx < 0) return "";

            idx = json.IndexOf(':', idx);
            if (idx < 0) return "";
            idx++;

            while (idx < json.Length && json[idx] == ' ') idx++;

            if (idx >= json.Length) return "";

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
                int end = idx;
                while (end < json.Length && json[end] != ',' && json[end] != '}') end++;
                return json.Substring(idx, end - idx).Trim();
            }
        }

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

    public class LoginMessage  { public int Type { get; set; } = 1; public string Nickname { get; set; } = ""; public int Character { get; set; } public string Room { get; set; } = ""; }
    public class RoomMessage   { public int Type { get; set; } = 5; public int Action { get; set; } public string Code { get; set; } = ""; }
    public class ChatMessage   { public int Type { get; set; } = 2; public string Message  { get; set; } = ""; }
    public class SelectMessage { public int Type { get; set; } = 3; public int Character { get; set; } }
    public class ReadyMessage  { public int Type { get; set; } = 4; public int Ready { get; set; } }
}
