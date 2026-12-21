using NecroPanel.ApplicationN.Interfaces;
using NecroPanel.ApplicationN.Models;
using NecroPanel.Pages;
using System.Collections.ObjectModel;
using System.Globalization;

namespace NecroPanel;

public partial class MainPage : ContentPage
{
    private readonly ISshService _sshService;
    private readonly IWakeOnLanService _wakeOnLanService;
    private readonly ISambaFileService _sambaFileService;

    private PeriodicTimer? _timer;
    private CancellationTokenSource? _cts;
    private Task? _monitorTask;

    public ObservableCollection<Servico> Servicos { get; set; }

    public MainPage(
        ISshService sshService,
        IWakeOnLanService wakeOnLanService,
        ISambaFileService sambaFileService
        )
    {
        InitializeComponent();

        _sshService = sshService;
        _wakeOnLanService = wakeOnLanService;
        _sambaFileService = sambaFileService;

        Servicos = new ObservableCollection<Servico>
        {
            new()
            {
                Nome = "Arquivos",
                Icone = "folder.png",
                IsService = false,
                Status = StatusServico.NotUsed,
                Callback = FileExplorer
            },

            new()
            {
                Nome = "Docker",
                Icone = "docker.png",
                IsService = false,
                Status = StatusServico.NotUsed,
                Callback = DockerManager
            },

            new()
            {
                Nome = "Games",
                Icone = "folder.png",
                IsService = false,
                Status = StatusServico.NotUsed,
                Callback = () => OpenSambaShare("games")
            },

            new()
            {
                Nome = "Services",
                Icone = "folder.png",
                IsService = false,
                Status = StatusServico.NotUsed,
                Callback = () => OpenSambaShare("services")
            },

            new()
            {
                Nome = "Media",
                Icone = "folder.png",
                IsService = false,
                Status = StatusServico.NotUsed,
                Callback = () => OpenSambaShare("media")
            },

            new()
            {
                Nome = "VirtualJames",
                Icone = "virtual_james.png",
                IsService = false,
                Status = StatusServico.NotUsed,
                Callback = StartVirtualJames
            },

            new()
            {
                Nome = "Sunshine",
                Icone = "sunshine.png",
                IsService = false,
                Status = StatusServico.NotUsed,
                Callback = StartSunshine
            }
        };

        BindingContext = this;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();

        if (_monitorTask is { IsCompleted: false })
            return;

        _cts = new CancellationTokenSource();
        _monitorTask = IniciarMonitoramento(_cts.Token);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;

        _timer?.Dispose();
        _timer = null;
        _monitorTask = null;
    }

    private async Task IniciarMonitoramento(
        CancellationToken token)
    {
        try
        {
            await CheckAlive();
            if (token.IsCancellationRequested)
                return;

            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
            _timer = timer;
            while (await timer.WaitForNextTickAsync(token))
            {
                await CheckAlive();
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (_timer is not null && token == _cts?.Token)
                _timer = null;
        }
    }

    private async Task CheckAlive()
    {
        try
        {
            bool servidorOnline =
                await _sshService.VerificarSSH();

            if (servidorOnline)
            {
                semaforoServidor.Background = Colors.LimeGreen;
                lblStatusServidor.Text = "ONLINE";
                btnPowerServidor.Source = "shutdown.png";
            } 
            else
            {
                semaforoServidor.Background = Colors.Red;
                lblStatusServidor.Text = "OFFLINE";
                btnPowerServidor.Source = "poweron.png";
                DefinirTexto(lblCPU, "0%");
                DefinirProgresso(pbCPU, 0);
                DefinirTexto(lblRAM, "0%");
                DefinirProgresso(pbRAM, 0);
                DefinirTexto(lblTEMP, "0°C");
                DefinirProgresso(pbTEMP, 0);
                ResetGpuMetrics();
                DefinirTexto(lblCpuSummary, "CPU: indisponível");
                AtualizarLinhasDiscos(new Dictionary<string, string>());
            }

            if (!servidorOnline)
            {
                foreach (Servico s in Servicos)
                {
                    AtualizarServico(s.NomeServico,StatusServico.Offline);
                }

                return;
            }

            await AtualizarMetricasServidor();
        }
        catch (Exception ex)
        {
            
        }
    }

    private async Task AtualizarMetricasServidor()
    {
        string stats =
            await _sshService.EnviarMensagemSSH(
                "echo CPU=$(top -bn1 | grep 'Cpu(s)' | awk '{print 100 - $8}');" +
                "echo RAM=$(free | awk '/Mem:/ {printf \"%.0f\", $3/$2 * 100}');" +
                "echo TEMP=$(cat /sys/class/thermal/thermal_zone0/temp);" +
                "printf 'CPUINFO=%s|%s\\n' \"$(awk -F: '/model name/ {sub(/^[ \\t]+/,\"\",$2); print $2; exit}' /proc/cpuinfo)\" \"$(awk -F: '/cpu MHz/ {printf \"%.0f\",$2; exit}' /proc/cpuinfo)\";" +
                "if command -v nvidia-smi >/dev/null 2>&1; then " +
                "nvidia-smi --query-gpu=name,clocks.gr,utilization.gpu,memory.used,memory.total,temperature.gpu --format=csv,noheader,nounits | head -n1 | sed 's/, */|/g' | sed 's/^/GPU=/'; " +
                "else echo GPU=NA; fi; " +
                "for spec in 'HD SO:/' 'HD1:/mnt/hd1' 'HD2:/mnt/hd2' 'HD3:/mnt/hd3'; do " +
                "label=${spec%%:*}; path=${spec#*:}; " +
                "if awk -v path=\"$path\" '$2 == path {found=1} END {exit !found}' /proc/mounts; then df -P \"$path\" 2>/dev/null | awk -v label=\"$label\" 'NR==2 {print \"DISK=\" label \"|\" $5}'; fi; " +
                "done");

        var linhas = stats.Split('\n');
        var discos = new Dictionary<string, string>();

        foreach (var linha in linhas)
        {
            if (linha.StartsWith("CPU="))
            {
                string raw =
                    linha.Replace("CPU=", "").Trim();

                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double cpu))
                {
                    cpu = Math.Clamp(cpu, 0, 100);

                    DefinirTexto(lblCPU, $"{cpu:0}%");
                    DefinirProgresso(pbCPU, cpu / 100);
                }
            }

            if (linha.StartsWith("RAM="))
            {
                string raw =
                    linha.Replace("RAM=", "").Trim();

                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double ram))
                {
                    ram = Math.Clamp(ram, 0, 100);

                    DefinirTexto(lblRAM, $"{ram:0}%");
                    DefinirProgresso(pbRAM, ram / 100);
                }
            }

            if (linha.StartsWith("TEMP="))
            {
                string raw =
                    linha.Replace("TEMP=", "").Trim();

                if (double.TryParse(raw, out double temp))
                {
                    temp /= 1000;

                    DefinirTexto(lblTEMP, $"{temp:0}°C");

                    double normalized =
                        Math.Clamp(temp / 100, 0, 1);

                    DefinirProgresso(pbTEMP, normalized);
                }
            }

            if (linha.StartsWith("GPU="))
            {
                AtualizarMetricasGpu(linha[4..].Trim());
            }

            if (linha.StartsWith("CPUINFO="))
            {
                string[] info = linha[8..].Split('|', 2);
                if (info.Length == 2 && !string.IsNullOrWhiteSpace(info[0]))
                {
                    string frequencia = string.IsNullOrWhiteSpace(info[1]) ? "" : $" · {info[1]} MHz";
                    DefinirTexto(lblCpuSummary, $"{info[0]}{frequencia}");
                }
            }

            if (linha.StartsWith("DISK="))
            {
                string[] info = linha[5..].Trim().Split('|', 2);
                if (info.Length == 2 && info[1].EndsWith('%'))
                    discos[info[0]] = info[1];
            }
        }

        AtualizarLinhasDiscos(discos);
    }

    private void AtualizarMetricasGpu(string raw)
    {
        string[] valores = raw.Split('|');
        if (valores.Length != 6 ||
            !double.TryParse(valores[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double clock) ||
            !double.TryParse(valores[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double uso) ||
            !double.TryParse(valores[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double memoriaUsada) ||
            !double.TryParse(valores[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double memoriaTotal) ||
            !double.TryParse(valores[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double temperatura) ||
            memoriaTotal <= 0)
        {
            ResetGpuMetrics();
            return;
        }

        uso = Math.Clamp(uso, 0, 100);
        double memoriaPercentual = Math.Clamp(memoriaUsada / memoriaTotal * 100, 0, 100);
        temperatura = Math.Max(0, temperatura);

        DefinirTexto(lblGPUUsage, $"{uso:0}%");
        DefinirTexto(lblGPUMemory, $"{memoriaUsada / memoriaTotal * 100:0}%");
        DefinirTexto(lblGPUTemperature, $"{temperatura:0}°C");
        DefinirTexto(lblGpuSummary, $"{valores[0].Trim()} · {clock:0} MHz");
        DefinirProgresso(pbGPUUsage, uso / 100);
        DefinirProgresso(pbGPUMemory, memoriaPercentual / 100);
        DefinirProgresso(pbGPUTemperature, Math.Clamp(temperatura / 100, 0, 1));
    }

    private void ResetGpuMetrics()
    {
        DefinirTexto(lblGPUUsage, "N/D");
        DefinirTexto(lblGPUMemory, "N/D");
        DefinirTexto(lblGPUTemperature, "N/D");
        DefinirTexto(lblGpuSummary, "GPU: indisponível");
        DefinirProgresso(pbGPUUsage, 0);
        DefinirProgresso(pbGPUMemory, 0);
        DefinirProgresso(pbGPUTemperature, 0);
    }

    private void AtualizarLinhasDiscos(IReadOnlyDictionary<string, string> discos)
    {
        DefinirLinhaDisco(lblDiskOS, "HD SO", "SO ", discos);
        DefinirLinhaDisco(lblDisk1, "HD1", "HD1", discos);
        DefinirLinhaDisco(lblDisk2, "HD2", "HD2", discos);
        DefinirLinhaDisco(lblDisk3, "HD3", "HD3", discos);
    }

    private static void DefinirLinhaDisco(Label label, string chave, string nome, IReadOnlyDictionary<string, string> discos)
    {
        string percentual = discos.TryGetValue(chave, out string? valor) ? valor : "--";
        DefinirTexto(label, $"{nome}: {percentual}");
    }

    private static void DefinirTexto(Label label, string valor)
    {
        if (label.Text != valor)
            label.Text = valor;
    }

    private static void DefinirProgresso(ProgressBar progressBar, double valor)
    {
        if (Math.Abs(progressBar.Progress - valor) > 0.001)
            progressBar.Progress = valor;
    }

    private void AtualizarServico(
        string nomeServico,
        StatusServico status)
    {
        var servico = Servicos.FirstOrDefault(x => x.NomeServico == nomeServico);

        if (servico == null)
        {
            return;
        }

        servico.Status = status;
    }

    private async void ToggleServer(object sender, EventArgs e)
    {
        try
        {
            if (lblStatusServidor.Text == "ONLINE")
            {
                bool confirmar = await DisplayAlertAsync("Desligar Servidor", "Realmente deseja desligar o servidor?", "Desligar Servidor", "Cancelar");
                if (!confirmar)
                {
                    return;
                }

                await _sshService.EnviarMensagemSSH("sudo -n /usr/bin/systemctl poweroff");
                await DisplayAlertAsync("Shutdown", "Comando desligar enviado ao servidor.", "OK");
            }
            else
            {
                await _wakeOnLanService.EnviarMagicPacket();
                await DisplayAlertAsync("Poweron", "Pacote Mágico enviado, aguarde a inicialização do servidor.", "OK");

                semaforoServidor.BackgroundColor = Colors.Yellow;
                lblStatusServidor.Text = "INICIANDO";
            }
        }
        catch (Exception ex)
        {
            semaforoServidor.BackgroundColor = Colors.Orange;
            lblStatusServidor.Text = "DESCONHECIDO";
            await DisplayAlertAsync("Erro", ex.Message, "OK");
        }
    }

    private async void OnServicoClicked(object sender, EventArgs e)
    {
        if (sender is not ImageButton button)
        {
            return;
        }

        if (button.CommandParameter is not Servico servico)
        {
            return;
        }

        if (servico.Callback == null)
        {
            return;
        }

        try
        {
            if (servico.Nome != "Servidor" && servico.IsService == true)
            {
                servico.Status = StatusServico.Loading;
            }

            Task actionTask = servico.Callback();

            Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(10));

            Task completed = await Task.WhenAny(actionTask, timeoutTask);

            if (completed == timeoutTask)
            {
                servico.Status = StatusServico.Error;
                await DisplayAlertAsync("Erro", "O Serviço não foi inicializado dentro do tempo esperado.", "OK");
                return;
            }

            await actionTask;
        }
        catch (Exception ex)
        {
            servico.Status = StatusServico.Error;

            await DisplayAlertAsync("Erro", $"Ocorreu um erro ao executar a ação: {ex.Message}", "OK");
        }
    }

    private async Task FileExplorer()
    {
        await Navigation.PushAsync(new FileExplorerPage(_sshService, "/home"));
    }

    private async Task DockerManager()
    {
        await Navigation.PushAsync(new DockerPage(_sshService));
    }

    private async Task OpenSambaShare(string share)
    {
        await Navigation.PushAsync(new SambaExplorerPage(_sambaFileService, _sshService, share));
    }

    private async Task StartVirtualJames()
    {
        await _sshService.EnviarMensagemSSH("cd /home/necro && ./start-windows.sh");
        await DisplayAlertAsync("VirtualJames", "Comando iniciar VirtualJames enviado ao servidor.", "OK");
    }

    private async Task StartSunshine()
    {
        await _sshService.EnviarMensagemSSH("cd /home/necro && ./start-sunshine.sh");
        await DisplayAlertAsync("Sunshine", "Comando iniciar Sunshine enviado ao servidor.", "OK");
    }

    private async void OpenSettingsClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(SettingsPage));
    }
}
