using Microsoft.Extensions.Logging;
using NecroPanel.ApplicationN.Interfaces;
using NecroPanel.ApplicationN.Services;

namespace NecroPanel
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder.Services.AddSingleton<ISshService, SshService>();
            builder.Services.AddSingleton<IWakeOnLanService, WakeOnLanService>();
            builder.Services.AddSingleton<ISambaFileService, SambaFileService>();

            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

            Routing.RegisterRoute(nameof(Pages.SettingsPage), typeof(Pages.SettingsPage));

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}
