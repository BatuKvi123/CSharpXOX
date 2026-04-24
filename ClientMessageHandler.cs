using ColorPrint;
using Network.XOXServer;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ClientMessageHandler
{
    public class Handler
    {
        public void SendString(Client client, string text)
        {
            NetworkStream stream = client.TCP.GetStream();

            byte[] data = Encoding.UTF8.GetBytes(text + "\n");
            stream.Write(data, 0, data.Length);
        }

        public string ReadString(Client client)
        {
            try
            {
                NetworkStream stream = client.TCP.GetStream();

                byte[] buffer = new byte[1024];
                int readed = stream.Read(buffer, 0, buffer.Length);

                if (readed == 0)
                    return null;

                return Encoding.UTF8.GetString(buffer, 0, readed);
            }
            catch (IOException)
            {
                return null;
            }
            catch (SocketException)
            {
                return null;
            }
        }
    }
}
