using ARealmRepopulated.Core.ArrpGui.Components;
using ARealmRepopulated.Core.ArrpGui.Style;
using ARealmRepopulated.Data.Scenarios;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using System.Numerics;

namespace ARealmRepopulated.Windows;

public partial class ScenarioEditorWindow {

    private const string AddConditionPopupId = "##arrpScenarioEditorAddCondition";
    private const int WeatherPickerRows = 6;

    private void DrawScenarioConditionsTab() {
        ImGui.Dummy(ArrpGuiSpacing.VerticalHeaderSpacing);

        using (ImRaii.Disabled())
            ImGui.TextWrapped(loc["ScenarioEditor_Conditions_Desc"]);

        ImGui.Dummy(ArrpGuiSpacing.VerticalComponentSpacing);

        var hasEveryType = _conditionUiRegistry.Types.All(HasConditionOfType);
        using (ImRaii.Disabled(hasEveryType)) {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, loc["ScenarioEditor_Conditions_Add"])) {
                ImGui.OpenPopup(AddConditionPopupId);
            }
        }
        if (hasEveryType)
            ArrpGuiLayout.Tooltip(loc["ScenarioEditor_Conditions_AllAdded"]);

        using (var popup = ArrpGuiLayout.Popup(AddConditionPopupId)) {
            if (popup.Success)
                DrawConditionSelection();
        }

        ImGui.Dummy(ArrpGuiSpacing.VerticalSectionSpacing);

        var bodyPadding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, ArrpGuiSpacing.ScrollBodyPadding);
        using var list = ImRaii.Child("##arrpScenarioTabConditionsBody", new Vector2(0, 0), false, ImGuiWindowFlags.AlwaysVerticalScrollbar | ImGuiWindowFlags.AlwaysUseWindowPadding);
        bodyPadding.Dispose();

        if (!list.Success)
            return;

        if (ScenarioObject.Conditions.Count == 0) {
            using (ImRaii.Disabled())
                ImGui.TextWrapped(loc["ScenarioEditor_Conditions_Empty"]);
            return;
        }

        ScenarioCondition? conditionToRemove = null;
        for (var i = 0; i < ScenarioObject.Conditions.Count; i++) {
            using var id = ImRaii.PushId(i);

            if (DrawCondition(ScenarioObject.Conditions[i]))
                conditionToRemove = ScenarioObject.Conditions[i];
        }

        if (conditionToRemove != null)
            ScenarioObject.Conditions.Remove(conditionToRemove);
    }

    private void DrawConditionSelection() {
        foreach (var type in _conditionUiRegistry.Types) {
            DrawConditionSelectionEntry(type);
        }
    }

    private void DrawConditionSelectionEntry(ConditionTypeDisplay type) {
        var isAdded = HasConditionOfType(type);
        using (ImRaii.Disabled(isAdded)) {
            if (ImGui.Selectable(type.ShortName())) {
                ScenarioObject.Conditions.Add(type.Create());
            }
        }
        ArrpGuiLayout.Tooltip(isAdded ? loc["ScenarioEditor_Conditions_AlreadyAdded"] : type.Help());
    }

    private bool HasConditionOfType(ConditionTypeDisplay type)
        => ScenarioObject.Conditions.Any(c => _conditionUiRegistry[c] == type);

    private bool DrawCondition(ScenarioCondition condition) {
        var remove = false;

        ArrpGuiLayout.PanelHeader("##arrpConditionHeader",
            _conditionUiRegistry[condition].Icon,
            _conditionUiRegistry[condition].ShortName(),
            _conditionUiRegistry.Summary(condition),
            trailing: () => {
                DrawConditionNegateToggle(condition);
                ImGui.SameLine(0, ArrpGuiSpacing.ButtonGroupSpacing);
                remove = DrawConditionDeleteAction();
            });

        using (ImRaii.Disabled())
            ImGui.TextWrapped(_conditionUiRegistry[condition].Help());

        ImGui.Dummy(ArrpGuiSpacing.VerticalComponentSpacing);

        _conditionUiRegistry.Draw(condition);

        if (!condition.IsConfigured) {
            ImGui.Dummy(ArrpGuiSpacing.VerticalComponentSpacing);
            ArrpGuiLayout.IconNote(FontAwesomeIcon.ExclamationTriangle, ArrpGuiColors.ArrpYellow, loc["ScenarioEditor_Conditions_Unconfigured"]);
        }

        ImGui.Dummy(ArrpGuiSpacing.VerticalSectionSpacing);
        return remove;
    }

    private bool DrawConditionDeleteAction() {
        var remove = ImGuiComponents.IconButton("##arrpConditionDelete", FontAwesomeIcon.Trash);
        ArrpGuiLayout.Tooltip(loc["ScenarioEditor_Conditions_Delete"]);
        return remove;
    }

    private void DrawEorzeaTimeCondition(ScenarioEorzeaTimeCondition condition) {
        ArrpGuiForm.Draw("##arrpConditionTimeForm", form => {

            form.Row(loc["ScenarioEditor_Conditions_CTime_Input_From"],
                () => DrawTimeOfDayInput(condition.Start, time => condition.Start = time),
                help: loc["ScenarioEditor_Conditions_CTime_Input_FromHint"]);

            form.Row(loc["ScenarioEditor_Conditions_CTime_Input_Until"],
                () => DrawTimeOfDayInput(condition.End, time => condition.End = time),
                help: loc["ScenarioEditor_Conditions_CTime_Input_UntilHint"]);
        });
    }

    private static void DrawTimeOfDayInput(TimeOnly time, Action<TimeOnly> onChange) {
        var hour = time.Hour;
        var minute = time.Minute;
        using var width = ImRaii.ItemWidth((ImGui.CalcTextSize("00").X + ImGui.GetStyle().FramePadding.X * 2) * 2);

        if (ImGui.DragInt("##hour", ref hour, 0.1f, 0, 0, "%02d")) {
            onChange(time.AddHours(hour - time.Hour));
        }

        ImGui.SameLine();
        ImGui.Text(":");
        ImGui.SameLine();

        if (ImGui.DragInt("##minute", ref minute, 0.25f, 0, 0, "%02d")) {
            onChange(time.AddMinutes(minute - time.Minute));
        }
    }

    private static string FormatTimeOfDay(TimeOnly time)
        => $"{time.Hour:00}:{time.Minute:00}";

    private void DrawWeatherCondition(ScenarioWeatherCondition condition) {
        var weathers = territoryData.GetWeathersForTerritory(ScenarioObject.Location.Territory);

        using (var list = ImRaii.Child("##arrpConditionWeatherList", new Vector2(0, ImGui.GetFrameHeightWithSpacing() * WeatherPickerRows), true)) {
            if (list.Success) {
                foreach (var weather in weathers) {
                    var weatherId = (byte)weather.RowId;
                    var selected = condition.WeatherIds.Contains(weatherId);

                    if (!ImGui.Checkbox($"{weather.Name}##arrpConditionWeather{weatherId}", ref selected))
                        continue;

                    if (selected) {
                        condition.WeatherIds.Add(weatherId);
                    } else {
                        condition.WeatherIds.Remove(weatherId);
                    }
                }
            }
        }
    }

    private void DrawChanceCondition(ScenarioChanceCondition condition) {
        ArrpGuiForm.Draw("##arrpConditionChanceForm", form => {

            form.Row(loc["ScenarioEditor_Conditions_CChance_Input_Percent"], () => {
                using var width = ImRaii.ItemWidth(ArrpGuiSpacing.NumericInputWidth);
                var percent = condition.Percent;
                if (ImGui.SliderFloat("##value", ref percent, 0f, 100f, "%.0f %%")) {
                    condition.Percent = Math.Clamp(percent, 0f, 100f);
                }
            });

            form.Row(loc["ScenarioEditor_Conditions_CChance_Input_RollInterval"], () => {
                using var width = ImRaii.ItemWidth(ArrpGuiSpacing.NumericInputWidth);
                var interval = condition.RollInterval;
                if (ImGui.InputFloat("s.##value", ref interval, step: 1f, format: "%.0f")) {
                    condition.RollInterval = Math.Max(MathF.Round(interval), 1f);
                }
            }, loc["ScenarioEditor_Conditions_CChance_Input_RollIntervalHint"]);
        });
    }

    private void DrawConditionNegateToggle(ScenarioCondition condition) {
        var negate = condition.Negate;
        if (ImGui.Checkbox(loc["ScenarioEditor_Conditions_Input_Negate"], ref negate)) {
            condition.Negate = negate;
        }
        ArrpGuiLayout.Tooltip(loc["ScenarioEditor_Conditions_Input_NegateHint"]);
    }

    private void RegisterConditionUi() {
        _conditionUiRegistry.Register(
            create: () => new ScenarioEorzeaTimeCondition(),
            icon: FontAwesomeIcon.Clock,
            shortName: () => loc["ScenarioEditor_Conditions_CTime_Short"],
            help: () => loc["ScenarioEditor_Conditions_CTime_Desc"],
            summary: DescribeTimeWindow,
            draw: DrawEorzeaTimeCondition
        );
        _conditionUiRegistry.Register(
            create: () => new ScenarioWeatherCondition(),
            icon: FontAwesomeIcon.CloudSun,
            shortName: () => loc["ScenarioEditor_Conditions_CWeather_Short"],
            help: () => loc["ScenarioEditor_Conditions_CWeather_Desc"],
            summary: DescribeWeathers,
            draw: DrawWeatherCondition
        );
        _conditionUiRegistry.Register(
            create: () => new ScenarioChanceCondition(),
            icon: FontAwesomeIcon.Dice,
            shortName: () => loc["ScenarioEditor_Conditions_CChance_Short"],
            help: () => loc["ScenarioEditor_Conditions_CChance_Desc"],
            summary: (c) => $"{(c.Negate ? 100f - c.Percent : c.Percent):0} %",
            draw: DrawChanceCondition
        );
    }

    private string DescribeTimeWindow(ScenarioEorzeaTimeCondition condition) {
        var window = $"{FormatTimeOfDay(condition.Start)} - {FormatTimeOfDay(condition.End)}";
        return condition.Negate ? loc["ScenarioEditor_Conditions_CTime_SummaryNegated", window] : window;
    }

    private List<ScenarioCondition> ConfiguredConditions()
        => [.. ScenarioObject.Conditions.Where(c => c.IsConfigured)];

    private string DescribeConditions(List<ScenarioCondition> conditions)
        => string.Join(", ", conditions.Select(_conditionUiRegistry.Summary));

    private string DescribeWeathers(ScenarioWeatherCondition condition) {
        if (condition.WeatherIds.Count == 0)
            return string.Empty;

        var weathers = string.Join(", ", condition.WeatherIds
            .Select(territoryData.GetWeather)
            .Where(w => w != null)
            .Select(w => w!.Value.Name.ToString()));

        return condition.Negate ? loc["ScenarioEditor_Conditions_CWeather_SummaryNegated", weathers] : weathers;
    }
}

public sealed record ConditionTypeDisplay(FontAwesomeIcon Icon, Func<ScenarioCondition> Create, Func<string> ShortName, Func<string> Help);

public sealed class ConditionUiRegistry : TypeDisplayRegistry<ScenarioCondition, ConditionTypeDisplay> {
    public void Register<T>(Func<T> create, FontAwesomeIcon icon, Func<string> shortName, Func<string> help, Func<T, string> summary, Action<T> draw) where T : ScenarioCondition
        => Add<T>(new(icon, create, shortName, help), c => summary((T)c), c => draw((T)c));
}
