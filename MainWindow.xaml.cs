using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace MessengerClient
{
    public class MessageViewModel
    {
        public int Id { get; set; }
        public string Sender { get; set; } = string.Empty;
        public string Recipient { get; set; } = string.Empty;
        public string MessageText { get; set; } = string.Empty;
        public string Timestamp { get; set; } = string.Empty;
        public bool Read { get; set; }

        public string StatusText => Read ? "Read" : "Unread";
        public string FormattedDate => DateTime.TryParse(Timestamp, out DateTime dt)
            ? dt.ToString("yyyy-MM-dd HH:mm:ss")
            : Timestamp;
    }

    public partial class MainWindow : Window
    {
        private readonly NetworkMessageHandler handler;
        private string serverHost = string.Empty;
        private int serverPort;
        private string username = string.Empty;
        private bool viewingUnread = false;

        public MainWindow()
        {
            InitializeComponent();
            handler = new NetworkMessageHandler();
        }

        private async void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            serverHost = ServerAddressTextBox.Text.Trim();

            if (!int.TryParse(PortTextBox.Text.Trim(), out serverPort))
            {
                ShowLoginError("Invalid port number");
                return;
            }

            username = UsernameTextBox.Text.Trim();

            if (string.IsNullOrEmpty(username))
            {
                ShowLoginError("Username cannot be empty");
                return;
            }

            LoginButton.IsEnabled = false;
            LoginButton.Content = "Connecting...";

            var result = await handler.LoginAsync(serverHost, serverPort, username);

            if (result.Status == "success")
            {
                HeaderText.Text = $"MAIN MENU - Logged in as: {username}";
                LoginPanel.Visibility = Visibility.Collapsed;
                MainPanel.Visibility = Visibility.Visible;
                ShowMenu();
            }
            else
            {
                ShowLoginError(result.Message);
                LoginButton.IsEnabled = true;
                LoginButton.Content = "Login";
            }
        }

        private void ShowLoginError(string message)
        {
            LoginErrorText.Text = message;
            LoginErrorText.Visibility = Visibility.Visible;
        }

        private void ShowMenu()
        {
            MenuPanel.Visibility = Visibility.Visible;
            SendMessagePanel.Visibility = Visibility.Collapsed;
            ViewMessagesPanel.Visibility = Visibility.Collapsed;
            ReadMessagePanel.Visibility = Visibility.Collapsed;
            DeleteMessagePanel.Visibility = Visibility.Collapsed;
        }

        private async void SendMessageButton_Click(object sender, RoutedEventArgs e)
        {
            MenuPanel.Visibility = Visibility.Collapsed;
            SendMessagePanel.Visibility = Visibility.Visible;

            var result = await handler.GetUsersAsync(serverHost, serverPort);

            if (result.Status == "success" && result.Users != null)
            {
                var otherUsers = result.Users.Where(u => u != username).ToList();
                RecipientComboBox.ItemsSource = otherUsers;

                if (otherUsers.Count > 0)
                {
                    RecipientComboBox.SelectedIndex = 0;
                }
            }
            else
            {
                MessageBox.Show($"Error loading users: {result.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ConfirmSendButton_Click(object sender, RoutedEventArgs e)
        {
            if (RecipientComboBox.SelectedItem == null)
            {
                MessageBox.Show("Please select a recipient", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string recipient = RecipientComboBox.SelectedItem.ToString() ?? string.Empty;
            string message = MessageTextBox.Text.Trim();

            if (string.IsNullOrEmpty(message))
            {
                MessageBox.Show("Message cannot be empty", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrEmpty(recipient))
            {
                MessageBox.Show("Invalid recipient", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirmation = MessageBox.Show(
                $"Send message to {recipient}?\n\nMessage: {message}",
                "Confirm Send",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirmation == MessageBoxResult.Yes)
            {
                var result = await handler.SendMessageAsync(serverHost, serverPort, username, recipient, message);

                if (result.Status == "success")
                {
                    MessageBox.Show("Message sent successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    MessageTextBox.Clear();
                    ShowMenu();
                }
                else
                {
                    MessageBox.Show($"Error: {result.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private async void ViewMessagesButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadMessages(false);
        }

        private async void ViewUnreadButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadMessages(true);
        }

        private async System.Threading.Tasks.Task LoadMessages(bool unreadOnly)
        {
            viewingUnread = unreadOnly;
            MenuPanel.Visibility = Visibility.Collapsed;
            ViewMessagesPanel.Visibility = Visibility.Visible;

            MessagesHeaderText.Text = unreadOnly ? "UNREAD MESSAGES" : "MY MESSAGES";

            var result = await handler.ListMessagesAsync(serverHost, serverPort, username, unreadOnly);

            if (result.Status == "success" && result.Messages != null)
            {
                var viewModels = result.Messages.Select(m => new MessageViewModel
                {
                    Id = m.Id,
                    Sender = m.Sender,
                    Recipient = m.Recipient,
                    MessageText = m.MessageText,
                    Timestamp = m.Timestamp,
                    Read = m.Read
                }).ToList();

                MessagesDataGrid.ItemsSource = viewModels;

                if (viewModels.Count == 0)
                {
                    MessageBox.Show("No messages found", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            else
            {
                MessageBox.Show($"Error: {result.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void MessagesDataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (MessagesDataGrid.SelectedItem is MessageViewModel selected)
            {
                await ReadMessage(selected.Id);
            }
        }

        private async System.Threading.Tasks.Task ReadMessage(int messageId)
        {
            var result = await handler.ReadMessageAsync(serverHost, serverPort, messageId);

            if (result.Status == "success" && result.Data.HasValue)
            {
                var msg = System.Text.Json.JsonSerializer.Deserialize<Message>(result.Data.Value.GetRawText());

                if (msg != null)
                {
                    ViewMessagesPanel.Visibility = Visibility.Collapsed;
                    ReadMessagePanel.Visibility = Visibility.Visible;

                    MessageFromText.Text = $"From: {msg.Sender}";
                    MessageToText.Text = $"To: {msg.Recipient}";
                    MessageDateText.Text = $"Date: {(DateTime.TryParse(msg.Timestamp, out DateTime dt) ? dt.ToString("yyyy-MM-dd HH:mm:ss") : msg.Timestamp)}";
                    MessageContentText.Text = msg.MessageText;
                }
            }
            else
            {
                MessageBox.Show($"Error: {result.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BackToMessagesButton_Click(object sender, RoutedEventArgs e)
        {
            ReadMessagePanel.Visibility = Visibility.Collapsed;
            ViewMessagesPanel.Visibility = Visibility.Visible;
            await LoadMessages(viewingUnread);
        }

        private async void DeleteMessageButton_Click(object sender, RoutedEventArgs e)
        {
            MenuPanel.Visibility = Visibility.Collapsed;
            DeleteMessagePanel.Visibility = Visibility.Visible;

            var result = await handler.ListMessagesAsync(serverHost, serverPort, username, false);

            if (result.Status == "success" && result.Messages != null)
            {
                var viewModels = result.Messages.Select(m => new MessageViewModel
                {
                    Id = m.Id,
                    Sender = m.Sender,
                    Recipient = m.Recipient,
                    MessageText = m.MessageText,
                    Timestamp = m.Timestamp,
                    Read = m.Read
                }).ToList();

                DeleteMessagesDataGrid.ItemsSource = viewModels;

                if (viewModels.Count == 0)
                {
                    MessageBox.Show("No messages found", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            else
            {
                MessageBox.Show($"Error: {result.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ConfirmDeleteButton_Click(object sender, RoutedEventArgs e)
        {
            if (DeleteMessagesDataGrid.SelectedItem is MessageViewModel selected)
            {
                var confirmation = MessageBox.Show(
                    $"Are you sure you want to delete message {selected.Id}?",
                    "Confirm Delete",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (confirmation == MessageBoxResult.Yes)
                {
                    var result = await handler.DeleteMessageAsync(serverHost, serverPort, selected.Id);

                    if (result.Status == "success")
                    {
                        MessageBox.Show("Message deleted successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                        // Reload the delete message list
                        var reloadResult = await handler.ListMessagesAsync(serverHost, serverPort, username, false);
                        if (reloadResult.Status == "success" && reloadResult.Messages != null)
                        {
                            var viewModels = reloadResult.Messages.Select(m => new MessageViewModel
                            {
                                Id = m.Id,
                                Sender = m.Sender,
                                Recipient = m.Recipient,
                                MessageText = m.MessageText,
                                Timestamp = m.Timestamp,
                                Read = m.Read
                            }).ToList();
                            DeleteMessagesDataGrid.ItemsSource = viewModels;
                        }
                    }
                    else
                    {
                        MessageBox.Show($"Error: {result.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            else
            {
                MessageBox.Show("Please select a message to delete", "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BackToMenuButton_Click(object sender, RoutedEventArgs e)
        {
            ShowMenu();
        }

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            var confirmation = MessageBox.Show(
                "Are you sure you want to logout?",
                "Confirm Logout",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirmation == MessageBoxResult.Yes)
            {
                MainPanel.Visibility = Visibility.Collapsed;
                LoginPanel.Visibility = Visibility.Visible;
                UsernameTextBox.Clear();
                LoginErrorText.Visibility = Visibility.Collapsed;
            }
        }
    }
}
