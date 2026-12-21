using NecroPanel.ApplicationN.Interfaces;

namespace NecroPanel.Pages;

public partial class TextFileReaderPage : ContentPage
{
    private readonly ISambaFileService _fileService;
    private readonly string _share;
    private readonly string _path;
    private bool _isLoading;

    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            _isLoading = value;
            OnPropertyChanged();
        }
    }

    public TextFileReaderPage(ISambaFileService fileService, string share, string path, string name)
    {
        InitializeComponent();
        _fileService = fileService;
        _share = share;
        _path = path;
        FileTitle.Text = name;
        BindingContext = this;
        _ = LoadFileAsync();
    }

    private async Task LoadFileAsync()
    {
        try
        {
            IsLoading = true;
            FileContent.Text = await _fileService.ReadTextFileAsync(_share, _path);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Não foi possível abrir o arquivo", ex.Message, "OK");
            await Navigation.PopAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }
}
