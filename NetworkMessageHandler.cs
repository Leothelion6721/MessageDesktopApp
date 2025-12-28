using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace MessengerClient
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
        public JsonElement? Data { get; set; }
        public List<Message>? Messages { get; set; }
        public List<string>? Users { get; set; }
    }

    public class NetworkMessageHandler
    {
        private const int BufferSize = 4096;
        private const int TimeoutSeconds = 10;

        public async Task<ServerResponse> SendRequestAsync(string serverHost, int serverPort, Dictionary<string, object> requestData)
        {
            try
            {
                using TcpClient client = new();
                await client.ConnectAsync(serverHost, serverPort);
                client.ReceiveTimeout = TimeoutSeconds * 1000;
                client.SendTimeout = TimeoutSeconds * 1000;

                using NetworkStream stream = client.GetStream();

                // Send request
                string json = JsonSerializer.Serialize(requestData);
                byte[] data = Encoding.UTF8.GetBytes(json);
                await stream.WriteAsync(data.AsMemory(0, data.Length));

                // Receive response
                byte[] buffer = new byte[BufferSize];
                StringBuilder responseBuilder = new();

                int bytesRead;
                while ((bytesRead = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length))) > 0)
                {
                    responseBuilder.Append(Encoding.UTF8.GetString(buffer, 0, bytesRead));

                    try
                    {
                        JsonDocument.Parse(responseBuilder.ToString());
                        break;
                    }
                    catch (JsonException)
                    {
                        continue;
                    }
                }

                if (responseBuilder.Length > 0)
                {
                    return JsonSerializer.Deserialize<ServerResponse>(responseBuilder.ToString())
                           ?? new ServerResponse { Status = "error", Message = "Invalid response" };
                }
                else
                {
                    return new ServerResponse { Status = "error", Message = "No response from server" };
                }
            }
            catch (SocketException)
            {
                return new ServerResponse { Status = "error", Message = "Could not connect to server. Make sure the server is running." };
            }
            catch (Exception ex)
            {
                return new ServerResponse { Status = "error", Message = $"Error: {ex.Message}" };
            }
        }

        public async Task<ServerResponse> LoginAsync(string serverHost, int serverPort, string username)
        {
            var request = new Dictionary<string, object>
            {
                { "action", "login" },
                { "username", username }
            };
            return await SendRequestAsync(serverHost, serverPort, request);
        }

        public async Task<ServerResponse> GetUsersAsync(string serverHost, int serverPort)
        {
            var request = new Dictionary<string, object>
            {
                { "action", "get_users" }
            };
            return await SendRequestAsync(serverHost, serverPort, request);
        }

        public async Task<ServerResponse> SendMessageAsync(string serverHost, int serverPort, string sender, string recipient, string message)
        {
            var request = new Dictionary<string, object>
            {
                { "action", "send" },
                { "sender", sender },
                { "recipient", recipient },
                { "message", message }
            };
            return await SendRequestAsync(serverHost, serverPort, request);
        }

        public async Task<ServerResponse> ListMessagesAsync(string serverHost, int serverPort, string? user = null, bool unreadOnly = false)
        {
            var request = new Dictionary<string, object>
            {
                { "action", "list" },
                { "user", user ?? string.Empty },
                { "unread_only", unreadOnly }
            };
            return await SendRequestAsync(serverHost, serverPort, request);
        }

        public async Task<ServerResponse> ReadMessageAsync(string serverHost, int serverPort, int msgId)
        {
            var request = new Dictionary<string, object>
            {
                { "action", "read" },
                { "msg_id", msgId }
            };
            return await SendRequestAsync(serverHost, serverPort, request);
        }

        public async Task<ServerResponse> DeleteMessageAsync(string serverHost, int serverPort, int msgId)
        {
            var request = new Dictionary<string, object>
            {
                { "action", "delete" },
                { "msg_id", msgId }
            };
            return await SendRequestAsync(serverHost, serverPort, request);
        }
    }
}
