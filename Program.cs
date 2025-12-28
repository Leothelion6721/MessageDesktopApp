using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace MessengerServer
{
    public class Message
    {
        public int Id { get; set; }
        public string Sender { get; set; } = string.Empty;
        public string Recipient { get; set; } = string.Empty;
        public string MessageText { get; set; } = string.Empty;
        public string Timestamp { get; set; } = string.Empty;
        public bool Read { get; set; }
    }

    public class ServerResponse
    {
        public string Status { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public object? Data { get; set; }
        public List<Message>? Messages { get; set; }
        public List<string>? Users { get; set; }
    }

    public class MessageServer
    {
        private string host;
        private int port;
        private string storageFile;
        private string usersFile;
        private List<Message> messages;
        private List<string> users;
        private object lockObj = new object();
        private TcpListener? listener;

        public MessageServer(string host = "0.0.0.0", int port = 5555,
            string storageFile = "server_messages.json", string usersFile = "users.json")
        {
            this.host = host;
            this.port = port;
            this.storageFile = storageFile;
            this.usersFile = usersFile;
            this.messages = new List<Message>();
            this.users = new List<string>();

            LoadMessages();
            LoadUsers();
        }

        private void LoadMessages()
        {
            if (File.Exists(storageFile))
            {
                try
                {
                    string json = File.ReadAllText(storageFile);
                    messages = JsonSerializer.Deserialize<List<Message>>(json) ?? new List<Message>();
                }
                catch
                {
                    messages = new List<Message>();
                }
            }
        }

        private void SaveMessages()
        {
            string json = JsonSerializer.Serialize(messages, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(storageFile, json);
        }

        private void LoadUsers()
        {
            if (File.Exists(usersFile))
            {
                try
                {
                    string json = File.ReadAllText(usersFile);
                    users = JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
                }
                catch
                {
                    users = new List<string>();
                }
            }
        }

        private void SaveUsers()
        {
            string json = JsonSerializer.Serialize(users, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(usersFile, json);
        }

        private ServerResponse HandleLogin(JsonElement data)
        {
            lock (lockObj)
            {
                if (!data.TryGetProperty("username", out JsonElement usernameElement))
                {
                    return new ServerResponse { Status = "error", Message = "Username required" };
                }

                string? username = usernameElement.GetString();

                if (string.IsNullOrEmpty(username))
                {
                    return new ServerResponse { Status = "error", Message = "Username required" };
                }

                if (!users.Contains(username))
                {
                    users.Add(username);
                    SaveUsers();
                }

                return new ServerResponse { Status = "success", Message = "Login successful" };
            }
        }

        private ServerResponse HandleGetUsers(JsonElement data)
        {
            lock (lockObj)
            {
                return new ServerResponse { Status = "success", Users = users };
            }
        }

        private ServerResponse HandleSend(JsonElement data)
        {
            lock (lockObj)
            {
                string? sender = data.GetProperty("sender").GetString();
                string? recipient = data.GetProperty("recipient").GetString();
                string? messageText = data.GetProperty("message").GetString();

                if (string.IsNullOrEmpty(recipient) || !users.Contains(recipient))
                {
                    return new ServerResponse { Status = "error", Message = $"User '{recipient}' does not exist" };
                }

                var msg = new Message
                {
                    Id = messages.Count + 1,
                    Sender = sender ?? string.Empty,
                    Recipient = recipient,
                    MessageText = messageText ?? string.Empty,
                    Timestamp = DateTime.Now.ToString("o"),
                    Read = false
                };

                messages.Add(msg);
                SaveMessages();

                return new ServerResponse { Status = "success", Message = "Message sent", Data = msg };
            }
        }

        private ServerResponse HandleList(JsonElement data)
        {
            lock (lockObj)
            {
                var filteredMessages = messages.ToList();

                if (data.TryGetProperty("user", out JsonElement userElement))
                {
                    string? user = userElement.GetString();
                    if (!string.IsNullOrEmpty(user))
                    {
                        filteredMessages = filteredMessages.Where(m => m.Recipient == user).ToList();
                    }
                }

                if (data.TryGetProperty("unread_only", out JsonElement unreadElement))
                {
                    bool unreadOnly = unreadElement.GetBoolean();
                    if (unreadOnly)
                    {
                        filteredMessages = filteredMessages.Where(m => !m.Read).ToList();
                    }
                }

                return new ServerResponse { Status = "success", Messages = filteredMessages };
            }
        }

        private ServerResponse HandleRead(JsonElement data)
        {
            lock (lockObj)
            {
                int msgId = data.GetProperty("msg_id").GetInt32();
                var msg = messages.FirstOrDefault(m => m.Id == msgId);

                if (msg != null)
                {
                    msg.Read = true;
                    SaveMessages();
                    return new ServerResponse { Status = "success", Data = msg };
                }

                return new ServerResponse { Status = "error", Message = "Message not found" };
            }
        }

        private ServerResponse HandleDelete(JsonElement data)
        {
            lock (lockObj)
            {
                int msgId = data.GetProperty("msg_id").GetInt32();
                int initialCount = messages.Count;
                messages.RemoveAll(m => m.Id == msgId);

                if (messages.Count < initialCount)
                {
                    SaveMessages();
                    return new ServerResponse { Status = "success", Message = "Message deleted" };
                }

                return new ServerResponse { Status = "error", Message = "Message not found" };
            }
        }

        private void HandleClient(TcpClient client)
        {
            string clientAddress = ((IPEndPoint?)client.Client.RemoteEndPoint)?.Address.ToString() ?? "Unknown";
            Console.WriteLine($"[+] Connection from {clientAddress}");

            try
            {
                using (NetworkStream stream = client.GetStream())
                {
                    byte[] buffer = new byte[4096];
                    StringBuilder dataBuilder = new StringBuilder();

                    int bytesRead;
                    while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        dataBuilder.Append(Encoding.UTF8.GetString(buffer, 0, bytesRead));

                        try
                        {
                            JsonDocument.Parse(dataBuilder.ToString());
                            break;
                        }
                        catch (JsonException)
                        {
                            continue;
                        }
                    }

                    JsonDocument request = JsonDocument.Parse(dataBuilder.ToString());
                    string? action = request.RootElement.GetProperty("action").GetString();

                    Console.WriteLine($"[*] Request from {clientAddress}: {action}");

                    ServerResponse response = action switch
                    {
                        "login" => HandleLogin(request.RootElement),
                        "get_users" => HandleGetUsers(request.RootElement),
                        "send" => HandleSend(request.RootElement),
                        "list" => HandleList(request.RootElement),
                        "read" => HandleRead(request.RootElement),
                        "delete" => HandleDelete(request.RootElement),
                        _ => new ServerResponse { Status = "error", Message = "Unknown action" }
                    };

                    string responseJson = JsonSerializer.Serialize(response);
                    byte[] responseBytes = Encoding.UTF8.GetBytes(responseJson);
                    stream.Write(responseBytes, 0, responseBytes.Length);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[!] Error handling client {clientAddress}: {ex.Message}");
            }
            finally
            {
                client.Close();
                Console.WriteLine($"[-] Connection closed: {clientAddress}");
            }
        }

        public void Start()
        {
            listener = new TcpListener(IPAddress.Parse(host), port);
            listener.Start();

            Console.WriteLine($"[*] Message Server started on {host}:{port}");
            Console.WriteLine("[*] Waiting for connections...");

            while (true)
            {
                TcpClient client = listener.AcceptTcpClient();
                Thread clientThread = new Thread(() => HandleClient(client));
                clientThread.IsBackground = true;
                clientThread.Start();
            }
        }

        public void Stop()
        {
            listener?.Stop();
        }
    }

    class Program
    {
        static void Main(string[] args)
        {
            string host = "0.0.0.0";
            int port = 5555;

            if (args.Length >= 2)
            {
                host = args[0];
                port = int.Parse(args[1]);
            }

            MessageServer server = new MessageServer(host, port);

            Console.WriteLine("Press Ctrl+C to stop the server");

            try
            {
                server.Start();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Server error: {ex.Message}");
            }
        }
    }
}
