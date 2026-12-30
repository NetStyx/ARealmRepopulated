using ARealmRepopulated.Configuration;
using ARealmRepopulated.Core.l10n;
using ARealmRepopulated.Core.Services.Scenarios;
using ARealmRepopulated.Windows;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Plugin.Services;

namespace ARealmRepopulated.Infrastructure;

public class ArrpDtrControl(PluginConfig config, ScenarioOrchestrator manager, ArrpTranslation loc, IClientState clientState, IDtrBar dalamudDtrBar, IServiceProvider serviceProvider) : IDisposable {

    private IDtrBarEntry? _dtrBarEntry = null;

    public void Initialize() {
        clientState.Logout += OnLogout;
        clientState.Login += OnLogin;
        manager.OnOrchestrationStateChanged += Manager_OrchestrationStateChanged;
        if (clientState.IsLoggedIn) {
            OnLogin();
        }

    }

    private void Manager_OrchestrationStateChanged()
        => UpdateDtrText();

    private void OnLogin() {
        if ((_dtrBarEntry = dalamudDtrBar.Get("ARealmRepopulated Scenario Entry")) != null) {
            _dtrBarEntry.OnClick = (e) => {
                var configWindow = serviceProvider.GetRequiredService<ConfigWindow>();
                if (!configWindow.IsOpen) {
                    configWindow.Toggle();
                }
            };
        }
        UpdateDtrText();
        UpdateVisibility();
    }

    public void UpdateVisibility() {
        _dtrBarEntry?.Shown = config.ShowInDtrBar;
    }

    private void UpdateDtrText() {
        if (_dtrBarEntry == null)
            return;

        var activeScenarios = manager.ActiveOrchestrations.Count();
        var waitingScenarios = manager.Orchestrations.Count(o => !o.IsActive && !o.HasPlayed);

        switch (manager.Orchestrations.Count) {
            case 0:
                _dtrBarEntry.Text = $"\uE083 \uE043";
                _dtrBarEntry.Tooltip = null;
                break;
            default:
                _dtrBarEntry.Text = $"\uE083 {activeScenarios}";
                _dtrBarEntry.Tooltip = $"{loc["DtrBar_LoadedScenarios"]} {activeScenarios}\n{loc["DtrBar_LoadedActors"]} {manager.ActiveOrchestrations.Sum(n => n.Scenario!.Npcs.Count)}"
                    + (waitingScenarios > 0 ? $"\n{loc["DtrBar_WaitingScenarios"]} {waitingScenarios}" : string.Empty);
                break;
        }
    }

    private void OnLogout(int type, int code) {
        _dtrBarEntry?.Remove();
        _dtrBarEntry = null;
    }

    public void Dispose() {
        manager.OnOrchestrationStateChanged -= Manager_OrchestrationStateChanged;
        clientState.Login -= OnLogin;
        clientState.Logout -= OnLogout;

        _dtrBarEntry?.Remove();
        _dtrBarEntry = null;

        GC.SuppressFinalize(this);
    }
}
