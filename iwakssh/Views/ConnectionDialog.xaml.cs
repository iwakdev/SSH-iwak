using System.Windows;
using System.Windows.Input;
using iwakssh.Models;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace iwakssh.Views;

public partial class ConnectionDialog : FluentWindow
{
    private readonly string? _editingId;

    public SshProfile? ResultProfile { get; private set; }
    public bool ConnectImmediately { get; private set; }

    public ConnectionDialog(int defaultPort = 22, SshProfile? existingProfile = null)
    {
        InitializeComponent();

        if (existingProfile != null)
        {
            _editingId = existingProfile.Id;
            DialogHeadingText.Text = "Edit Linux VPS Profile";
            NameBox.Text = existingProfile.Name;
            HostBox.Text = existingProfile.Host;
            PortBox.Text = existingProfile.Port.ToString();
            UsernameBox.Text = existingProfile.Username;
            IconCombo.SelectedIndex = existingProfile.IconKind == SessionIconKind.ServerStack ? 1 : 0;

            if (existingProfile.AuthMethod == SshAuthMethod.PrivateKey)
            {
                PrivateKeyAuthRadio.IsChecked = true;
                PrivateKeyPathBox.Text = existingProfile.PrivateKeyPath;
                PassphraseBox.Password = existingProfile.KeyPassphrase;
            }
            else
            {
                PasswordAuthRadio.IsChecked = true;
                PasswordBox.Password = existingProfile.Password;
            }
        }
        else
        {
            PortBox.Text = defaultPort.ToString();
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void AuthMethod_Changed(object sender, RoutedEventArgs e)
    {
        if (PasswordPanel == null || PrivateKeyPanel == null)
            return;

        bool useKey = PrivateKeyAuthRadio.IsChecked == true;
        PasswordPanel.Visibility = useKey ? Visibility.Collapsed : Visibility.Visible;
        PrivateKeyPanel.Visibility = useKey ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BrowseKey_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select SSH Private Key",
            Filter = "Private Keys (*.pem;*.key;id_rsa;id_ed25519)|*.pem;*.key;id_rsa;id_ed25519|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true)
        {
            PrivateKeyPathBox.Text = dialog.FileName;
        }
    }

    private void SaveOnly_Click(object sender, RoutedEventArgs e) => TryAccept(connectImmediately: false);

    private void ConnectNow_Click(object sender, RoutedEventArgs e) => TryAccept(connectImmediately: true);

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void TryAccept(bool connectImmediately)
    {
        string name = NameBox.Text.Trim();
        string host = HostBox.Text.Trim();
        string username = UsernameBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username))
        {
            ShowError("Session Name, Host/IP, and Username are required.");
            return;
        }

        if (!int.TryParse(PortBox.Text.Trim(), out int port) || port is < 1 or > 65535)
        {
            ShowError("Port must be a valid number between 1 and 65535.");
            return;
        }

        bool useKey = PrivateKeyAuthRadio.IsChecked == true;
        if (useKey && string.IsNullOrWhiteSpace(PrivateKeyPathBox.Text))
        {
            ShowError("Please select an SSH private key file.");
            return;
        }

        ResultProfile = new SshProfile
        {
            Id = _editingId ?? Guid.NewGuid().ToString("N"),
            Name = name,
            Host = host,
            Port = port,
            Username = username,
            AuthMethod = useKey ? SshAuthMethod.PrivateKey : SshAuthMethod.Password,
            Password = PasswordBox.Password,
            PrivateKeyPath = PrivateKeyPathBox.Text.Trim(),
            KeyPassphrase = PassphraseBox.Password,
            IconKind = IconCombo.SelectedIndex == 1 ? SessionIconKind.ServerStack : SessionIconKind.LinuxTux
        };

        ConnectImmediately = connectImmediately;
        DialogResult = true;
        Close();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
