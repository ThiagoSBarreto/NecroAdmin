namespace NecroPanel.Pages;

public partial class SettingsPage : ContentPage
{
    public SettingsPage()
    {
        InitializeComponent();
        HostEntry.Text = Preferences.Get("SSH_HOST", "");
        PortEntry.Text = Preferences.Get("SSH_PORT", 22).ToString();
        UserEntry.Text = Preferences.Get("SSH_USER", "");
        SambaHostEntry.Text = Preferences.Get("SAMBA_HOST", "");
        SambaUserEntry.Text = Preferences.Get("SAMBA_USER", "");
        MacEntry.Text = Preferences.Get("MAC_ADDRESS", "");
        BroadcastEntry1.Text = Preferences.Get("BROADCAST_IP_01", "");
        BroadcastEntry2.Text = Preferences.Get("BROADCAST_IP_02", "");
    }

    private async void SaveClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(HostEntry.Text) ||
            string.IsNullOrWhiteSpace(UserEntry.Text) ||
            !int.TryParse(PortEntry.Text, out int port) || port is < 1 or > 65535)
        {
            await DisplayAlertAsync("Configuração inválida", "Informe host, usuário e uma porta entre 1 e 65535.", "OK");
            return;
        }

        Preferences.Set("SSH_HOST", HostEntry.Text.Trim());
        Preferences.Set("SSH_PORT", port);
        Preferences.Set("SSH_USER", UserEntry.Text.Trim());
        Preferences.Set("SAMBA_HOST", SambaHostEntry.Text?.Trim() ?? "");
        Preferences.Set("SAMBA_USER", SambaUserEntry.Text?.Trim() ?? "");
        Preferences.Set("MAC_ADDRESS", MacEntry.Text?.Trim() ?? "");
        Preferences.Set("BROADCAST_IP_01", BroadcastEntry1.Text?.Trim() ?? "");
        Preferences.Set("BROADCAST_IP_02", BroadcastEntry2.Text?.Trim() ?? "");

        if (!string.IsNullOrEmpty(PasswordEntry.Text))
        {
            await SecureStorage.SetAsync("SSH_PASSWORD", PasswordEntry.Text);
            PasswordEntry.Text = string.Empty;
        }

        if (!string.IsNullOrEmpty(SambaPasswordEntry.Text))
        {
            await SecureStorage.SetAsync("SAMBA_PASSWORD", SambaPasswordEntry.Text);
            SambaPasswordEntry.Text = string.Empty;
        }

        await DisplayAlertAsync("Configurações", "Dados salvos neste dispositivo.", "OK");
    }
}
