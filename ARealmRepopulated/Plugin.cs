using ARealmRepopulated.Configuration;
using ARealmRepopulated.Core.ArrpGui.Components;
using ARealmRepopulated.Core.IPC;
using ARealmRepopulated.Core.l10n;
using ARealmRepopulated.Core.Services;
using ARealmRepopulated.Core.Services.Changelog;
using ARealmRepopulated.Core.Services.Characters;
using ARealmRepopulated.Core.Services.Chat;
using ARealmRepopulated.Core.Services.LayoutWorld;
using ARealmRepopulated.Core.Services.Nameplates;
using ARealmRepopulated.Core.Services.Npcs;
using ARealmRepopulated.Core.Services.Scenarios;
using ARealmRepopulated.Core.Services.Scenarios.Conditions;
using ARealmRepopulated.Core.Services.Windows;
using ARealmRepopulated.Data.Appearance;
using ARealmRepopulated.Data.Location;
using ARealmRepopulated.Infrastructure;
using ARealmRepopulated.Windows;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace ARealmRepopulated;

public sealed class Plugin(IDalamudPluginInterface pluginInterface, IFramework framework) : IAsyncDalamudPlugin {
    private ServiceProvider? _services;
    private ConfigWindow? _configWindow;
    private OnboardingWindow? _onboardingWindow;
    private Action? _drawAction;

    public async Task LoadAsync(CancellationToken cancellationToken) {
        var diWrapper = await pluginInterface.CreateAsync<DalamudDiWrapper>()
            ?? throw new InvalidOperationException("Could not create dalamud service wrapper");

        var serviceDescriptors = diWrapper.CreateServiceCollection()
            .AddSingleton(this)
            .AddSingleton(new WindowSystem("ARealmRepopulated"))
            .AddSingleton<ChatCommands>()
            .AddSingleton<ChatBubbleService>()
            .AddSingleton<LayoutWorldService>()
            .AddSingleton<NpcServices>()
            .AddSingleton<NpcNamePlateService>()
            .AddSingleton<NpcAppearanceService>()
            .AddSingleton<NpcAppearanceRandomizer>()
            .AddSingleton<NpcAppearanceDataParser>()
            .AddSingleton<ScenarioOrchestrator>()
            .AddSingleton<ScenarioFileManager>()
            .AddSingleton<CharacterFileManager>()
            .AddSingleton<CharacterLinkService>()
            .AddSingleton<ScenarioConditionService>()
            .AddSingleton<ScenarioMigrator>()
            .AddSingleton<PluginConfigMigration>()
            .AddSingleton<DebugOverlay>()
            .AddSingleton<FileDialogManager>()
            .AddSingleton<ChangelogService>()
            .AddWindow<ConfigWindow>()
            .AddWindow<OnboardingWindow>()
            .AddTransientWindow<ScenarioEditorWindow>()
            .AddTransientWindow<CharacterEditorWindow>()
            .AddTransient<ArrpGuiCharacterEditor>()
            .AddTransient<NpcActor>()
            .AddTransient<NpcActorPreview>()
            .AddTransient<Scenario>()
            .AddTransient<ScenarioNpc>()
            .AddGameData()
            .AddGuiComponents()
            .AddIntegrations();

        var services = serviceDescriptors.BuildServiceProvider();
        _services = services;

        services.GetRequiredService<PluginConfigMigration>().Migrate();
        services.GetRequiredService<ArrpAnimationData>().Populate();
        services.GetRequiredService<ArrpModelData>().Populate();
        services.GetRequiredService<ArrpCharacterCreationData>().Populate();
        services.GetRequiredService<ChangelogService>().Initialize();
        services.GetRequiredService<ScenarioMigrator>().Initialize();
        services.GetRequiredService<NpcAppearanceDataParser>().Initialize();

        cancellationToken.ThrowIfCancellationRequested();

        await framework.RunOnFrameworkThread(() => {
            var windows = services.GetRequiredService<WindowSystem>();
            var fileDialogManager = services.GetRequiredService<FileDialogManager>();
            _onboardingWindow = services.GetRequiredService<OnboardingWindow>();
            _configWindow = services.GetRequiredService<ConfigWindow>();

            services.GetRequiredService<ArrpDtrControl>().Initialize();
            services.GetRequiredService<ChatCommands>().Initialize();
            services.GetRequiredService<ScenarioOrchestrator>().Initialize();
            services.GetRequiredService<NpcServices>().Initialize();
            services.GetRequiredService<NpcNamePlateService>().Initialize();
            services.GetRequiredService<ChatBubbleService>();
            services.GetRequiredService<ArrpTranslation>().SetLocale(CultureInfo.GetCultureInfo("en-us"));
            services.EnableIntegrations();

            // set the event service to do a territory check cycle
            var eventService = services.GetRequiredService<ArrpEventService>();
            if (!services.GetRequiredService<PluginConfig>().OnboardingCompleted) {
                eventService.OnTerritoryLoadFinished += RunOnboarding;
            }
            eventService.Arm();

            _drawAction = () => {
                windows.Draw();
                fileDialogManager.Draw();
            };
            pluginInterface.UiBuilder.Draw += _drawAction;
            pluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUI;
        });

        // the file scans raise their events on the next tick, so the orchestrator has to be subscribed first
        await Task.Run(() => {
            services.GetRequiredService<CharacterFileManager>().StartMonitoring();
            services.GetRequiredService<ScenarioFileManager>().StartMonitoring();
        }, cancellationToken);
    }

    public async ValueTask DisposeAsync() {
        await framework.RunOnFrameworkThread(() => {
            pluginInterface.UiBuilder.Draw -= _drawAction;
            pluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUI;

            _services?.GetRequiredService<WindowSystem>().RemoveAllWindows();
            _services?.Dispose();
        });
    }

    private void RunOnboarding(LocationData _) {
        _services?.GetRequiredService<ArrpEventService>().OnTerritoryLoadFinished -= RunOnboarding;
        _onboardingWindow?.Toggle();
    }

    public void ToggleConfigUI()
        => _configWindow?.Toggle();
}
