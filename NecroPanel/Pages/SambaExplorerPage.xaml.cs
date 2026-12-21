using NecroPanel.ApplicationN.Interfaces;
using NecroPanel.ApplicationN.Models;
using System.Collections.ObjectModel;

namespace NecroPanel.Pages;

public partial class SambaExplorerPage : ContentPage
{
    private readonly ISambaFileService _fileService;
    private readonly ISshService _sshService;
    private readonly string _share;
    private string _relativePath;
    private bool _isLoading;
    private bool _diretorioAtualTemCompose;
    private bool _diretorioAtualEhGit;

    public ObservableCollection<ArquivoItemModel> Arquivos { get; } = [];
    public string PageTitle => string.IsNullOrEmpty(_relativePath) ? _share : $"{_share}/{_relativePath.Replace('\\', '/')}";
    public bool CanGoUp => !string.IsNullOrEmpty(_relativePath);
    public bool IsLoading { get => _isLoading; private set { _isLoading = value; OnPropertyChanged(); } }
    public bool DiretorioAtualTemCompose { get => _diretorioAtualTemCompose; private set { _diretorioAtualTemCompose = value; OnPropertyChanged(); } }
    public bool DiretorioAtualEhGit { get => _diretorioAtualEhGit; private set { _diretorioAtualEhGit = value; OnPropertyChanged(); } }

    public SambaExplorerPage(ISambaFileService fileService, ISshService sshService, string share, string relativePath = "")
    {
        InitializeComponent();
        _fileService = fileService;
        _sshService = sshService;
        _share = share;
        _relativePath = relativePath;
        BindingContext = this;
        _ = LoadDirectoryAsync();
    }

    private async Task LoadDirectoryAsync()
    {
        if (IsLoading)
            return;

        try
        {
            IsLoading = true;
            IReadOnlyList<ArquivoItemModel> items = await _fileService.ListDirectoryAsync(_share, _relativePath);
            Arquivos.Clear();
            foreach (ArquivoItemModel item in items)
                Arquivos.Add(item);
            OnPropertyChanged(nameof(PageTitle));
            OnPropertyChanged(nameof(CanGoUp));
            DiretorioAtualEhGit = items.Any(x => x.Nome == ".git" && x.IsDiretorio);
            DiretorioAtualTemCompose = items.Any(x => x.Nome is "compose.yml" or "compose.yaml" or "docker-compose.yml" or "docker-compose.yaml");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Erro ao abrir compartilhamento", ex.Message, "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async void ItemTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is not ArquivoItemModel item)
            return;

        if (item.IsDiretorio)
        {
            await Navigation.PushAsync(new SambaExplorerPage(_fileService, _sshService, _share, item.Caminho));
            return;
        }

        if (!item.PodeLerTexto)
        {
            await DisplayAlertAsync("Leitura indisponível", "O leitor abre arquivos de texto e configuração.", "OK");
            return;
        }

        await Navigation.PushAsync(new TextFileReaderPage(_fileService, _share, item.Caminho, item.Nome));
    }

    private async void GoUpClicked(object sender, EventArgs e) => await Navigation.PopAsync();
    private async void RefreshClicked(object sender, EventArgs e) => await LoadDirectoryAsync();

    private async void GitPullClicked(object sender, EventArgs e)
    {
        await RunRemoteCommandAsync("Git Pull", "git pull");
    }

    private async void GitCheckoutClicked(object sender, EventArgs e)
    {
        string? branch = await DisplayPromptAsync("Git Checkout", "Nome da branch para trocar:", "Checkout", "Cancelar", "Branch");
        if (string.IsNullOrWhiteSpace(branch))
            return;

        await RunRemoteCommandAsync("Git Checkout", $"git checkout {QuoteShell(branch.Trim())}");
        await LoadDirectoryAsync();
    }

    private async void DockerPullClicked(object sender, EventArgs e)
    {
        await RunRemoteCommandAsync("Docker Compose Pull", "docker compose pull");
    }

    private async void DockerUpClicked(object sender, EventArgs e)
    {
        await RunRemoteCommandAsync("Docker Compose Up", "docker compose up -d --build");
    }

    private async void DockerDownClicked(object sender, EventArgs e)
    {
        if (!await DisplayAlertAsync("Parar containers", "Deseja parar os containers deste compose?", "Parar", "Cancelar"))
            return;

        await RunRemoteCommandAsync("Docker Compose Down", "docker compose down");
    }

    private async Task RunRemoteCommandAsync(string title, string command)
    {
        try
        {
            IsLoading = true;
            string remotePath = $"/opt/{_share}";
            if (!string.IsNullOrEmpty(_relativePath))
                remotePath += "/" + _relativePath.Replace('\\', '/');

            string result = await _sshService.EnviarMensagemSSH($"cd {QuoteShell(remotePath)} && {command}");
            result = string.IsNullOrWhiteSpace(result) ? "Comando concluído." : result.Trim();
            if (result.Length > 1200)
                result = result[..1200] + "...";

            await DisplayAlertAsync(title, result, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync($"Erro: {title}", ex.Message, "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static string QuoteShell(string value) => "'" + value.Replace("'", "'\\''") + "'";
}
