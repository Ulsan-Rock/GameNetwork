using System;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace AnimalFighterServer
{
    public static class PacketHelper
    {
        public static byte[] Frame(object packet) => Frame(JsonConvert.SerializeObject(packet));

        public static byte[] Frame(string json)
        {
            byte[] body = Encoding.UTF8.GetBytes(json);

            byte[] header = BitConverter.GetBytes(body.Length);

            byte[] packet = new byte[header.Length + body.Length];
            Array.Copy(header, 0, packet, 0, header.Length);
            Array.Copy(body, 0, packet, header.Length, body.Length);
            return packet;
        }

        public static async Task SendFrameAsync(Socket socket, byte[] frame)
        {
            int sent = 0;
            while (sent < frame.Length)
            {
                int n = await socket.SendAsync(new ArraySegment<byte>(frame, sent, frame.Length - sent), SocketFlags.None);
                if (n <= 0) throw new SocketException((int)SocketError.ConnectionReset);
                sent += n;
            }
        }

        public static async Task<string?> ReceiveAsync(Socket socket)
        {
            byte[]? headerBytes = await ReceiveExactAsync(socket, 4);
            if (headerBytes == null) return null;

            int bodyLength = BitConverter.ToInt32(headerBytes, 0);

            if (bodyLength <= 0 || bodyLength > 65535)
            {
                Console.WriteLine($"[경고] 비정상 패킷 길이: {bodyLength}");
                return null;
            }

            byte[]? bodyBytes = await ReceiveExactAsync(socket, bodyLength);
            if (bodyBytes == null) return null;

            return Encoding.UTF8.GetString(bodyBytes);
        }

        private static async Task<byte[]?> ReceiveExactAsync(Socket socket, int count)
        {
            byte[] buffer = new byte[count];
            int received = 0;

            while (received < count)
            {
                int n = await socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer, received, count - received),
                    SocketFlags.None);

                if (n == 0) return null;

                received += n;
            }

            return buffer;
        }
    }
}
