using ColorPrint;
using ClientMessageHandler;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Network.XOXServer
{
    public class Client
    {
        public bool InMatch { get; set; }
        public char Character { get; set; }
        public string MatchID { get; set; }
        public string SessionID { get; set; }
        public string IP { get; set; }
        public TcpClient TCP { get; set; }
    }

    public class Match
    {
        public string MatchID { get; set; }
        public char[] board { get; set; } = Enumerable.Repeat('-', 9).ToArray();
        public char currentturn { get; set; }


        public Client X { get; set; }
        public Client O { get; set; }
    }

    public class Packet
    {
        public string action { get; set; }
        public string msg { get; set; }
    }

    public class Server
    {
        Printer print = new();
        Handler handler = new();

        private readonly object _lock = new object();

        ConcurrentDictionary<string, Client> MatchQueue = new();
        ConcurrentDictionary<string, Client> Clients = new();
        ConcurrentDictionary<string, Match> Matches = new();

        char[] characters = { 'X', 'O' };

        private void PlayPosition(Client client, Match match, int position)
        {
            string json;

            if (client.InMatch == false || Matches[client.MatchID] == null)
            {
                json = JsonSerializer.Serialize(new { success = false, Error = "NOT_ON_GAME", Position = position });
                handler.SendString(client, json + "\n");
                return;
            }

            if (match.currentturn != client.Character)
            {
                json = JsonSerializer.Serialize(new { success = false, Error = "NOT_YOUR_TURN", Position = position, board = match.board});
                handler.SendString(client, json + "\n");
                return;
            }

            if (match.board[position] != '-')
            {
                json = JsonSerializer.Serialize(new {success = false, Error = "ALREADY_PLAYED", Position = position, board = match.board});
                handler.SendString(client, json+"\n");
                return;
            }

            match.board[position] = client.Character;
            char turn = match.currentturn == 'X' ? 'O' : 'X';
            match.currentturn = turn;
            json = JsonSerializer.Serialize(new {success = true, Position = position, board = match.board});
            handler.SendString(client, json+"\n");
            // TODO: ADD POSSIBILITIES FOR WINNING / LOSING
        }

        private void StartMatch(Client p1, Client p2)
        {
            p1.InMatch = true;
            p2.InMatch = true;

            Random rnd = new();
            char choice = characters[rnd.Next(characters.Length)];

            p1.Character = choice;
            p2.Character = choice == 'X' ? 'O' : 'X';

            string matchID = Guid.NewGuid().ToString();
            p1.MatchID = matchID;
            p2.MatchID = matchID;

            print.ColorPrint("A new match started. Symbols are assigned.", ConsoleColor.Green);

            Matches[matchID] = new Match
            {
                MatchID = matchID,
                currentturn = 'X',
                X = p1.Character == 'X' ? p1 : p2,
                O = p1.Character == 'O' ? p1 : p2
            };

            handler.SendString(p1, JsonSerializer.Serialize(new { success = true, msg = "MATCH_STARTED" }) + "\n");
            handler.SendString(p2, JsonSerializer.Serialize(new { success = true, msg = "MATCH_STARTED" }) + "\n");
        }
        private void JoinMatch(Client client)
        {
            if (MatchQueue.ContainsKey(client.SessionID))
                return;

            MatchQueue.TryAdd(client.SessionID, client);

            if (MatchQueue.Count >= 2)
            {
                var players = MatchQueue.Values.Take(2).ToList();

                if (players.Count < 2)
                    return;

                MatchQueue.TryRemove(players[0].SessionID, out _);
                MatchQueue.TryRemove(players[1].SessionID, out _);

                StartMatch(players[0], players[1]);
            }
        }

        private void EndMatch(Match match)
        {
            match.X.MatchID = "";
            match.X.InMatch = false;
            match.X.Character = ' ';

            match.O.MatchID = "";
            match.O.InMatch = false;
            match.O.Character = ' ';

            foreach (var pair in Matches)
            {
                if (pair.Value == match)
                {
                    Matches.TryRemove(pair.Key, out _);
                }
            }

            print.ColorPrint($"Match with ID {match.MatchID} ended successfully.", ConsoleColor.DarkBlue);
        }

        private void HandleClient(Client client)
        {
            NetworkStream stream = client.TCP.GetStream();
            Task.Run(() =>
            {
                while (true)
                {
                    string data = handler.ReadString(client);

                    if (string.IsNullOrWhiteSpace(data))
                    {
                        print.ColorPrint($"{client.IP} disconnected", ConsoleColor.DarkRed);
                        Clients.TryRemove(client.SessionID, out Client _);
                        
                        if (MatchQueue.TryGetValue(client.SessionID, out _))
                        {
                            MatchQueue.TryRemove(client.SessionID, out _);
                        }

                        if (client.InMatch == true)
                        {
                            if (Matches.TryGetValue(client.MatchID, out Match currentmatch)) {
                                Client whichclient = currentmatch.X == client ? currentmatch.O : currentmatch.X;

                                handler.SendString(whichclient, JsonSerializer.Serialize(new {success = true, msg = "OTHERPLR_LEFT_GAME"}) + "\n");
                                EndMatch(currentmatch);
                            }
                        }
                        break;
                    }

                    Packet decoded = JsonSerializer.Deserialize<Packet>(data);
                    
                    if (decoded.action == "join")
                    {
                        JoinMatch(client);
                    }
                    else if (int.TryParse(decoded.action, out int value))
                    {
                        if (!client.InMatch || !Matches.TryGetValue(client.MatchID, out var match))
                        {
                            string json = JsonSerializer.Serialize(new
                            {
                                success = false,
                                Error = "NOT_ON_GAME",
                                Position = value
                            });

                            handler.SendString(client, json + "\n");
                            continue;
                        }

                        PlayPosition(client, match, value);
                    }
                }
            });
        }

        public void Start()
        {
            TcpListener listener = new TcpListener(IPAddress.Parse("0.0.0.0"), 9339);
            listener.Start();
            print.ColorPrint("Server started on 0.0.0.0:9339", ConsoleColor.DarkGreen);

            while (true)
            {
                TcpClient client = listener.AcceptTcpClient();
                string clientip = client.Client.RemoteEndPoint.ToString();
                string sessionid = Guid.NewGuid().ToString();

                Clients[sessionid] = new Client
                {
                    InMatch = false,
                    Character = ' ',
                    MatchID = "",
                    SessionID = sessionid,
                    IP = clientip,
                    TCP = client
                };

                print.ColorPrint($"{clientip} connected", ConsoleColor.DarkGreen);

                HandleClient(Clients[sessionid]);
            }
        }
    }
}
