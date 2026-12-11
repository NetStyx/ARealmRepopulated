using ARealmRepopulated.Core.ArrpGui.Components;
using ARealmRepopulated.Core.ArrpGui.Style;
using ARealmRepopulated.Data.Scenarios;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;

namespace ARealmRepopulated.Windows;

public partial class ScenarioEditorWindow {

    private const string AddActionModifierPopupId = "##arrpScenarioEditorAddActionModifier";

    private void DrawActionAddModifier(ScenarioNpcAction action) {
        if (!action.CanHaveModifiers)
            return;

        var hasEveryType = _actionModifierUiRegistry.Types.All(type => HasModifierOfType(action, type));
        using (ImRaii.Disabled(hasEveryType)) {
            if (ImGuiComponents.IconButton("##arrpActionAddModifier", FontAwesomeIcon.Plus)) {
                ImGui.OpenPopup(AddActionModifierPopupId);
            }
        }
        ArrpGuiLayout.Tooltip(loc[hasEveryType ? "ScenarioEditor_Inspector_Action_AllModifiersAdded" : "ScenarioEditor_Inspector_Action_AddModifier"]);

        using (var popup = ArrpGuiLayout.Popup(AddActionModifierPopupId)) {
            if (popup.Success) {
                foreach (var type in _actionModifierUiRegistry.Types) {
                    var isAdded = HasModifierOfType(action, type);
                    using (ImRaii.Disabled(isAdded)) {
                        if (ImGui.Selectable(type.ShortName)) {
                            action.Modifiers.Add(_actionModifierUiRegistry.Create(type));
                        }
                    }
                    ArrpGuiLayout.Tooltip(isAdded ? loc["ScenarioEditor_Inspector_Action_ModifierAlreadyAdded"] : type.Help);
                }
            }
        }

        ImGui.SameLine(0, ArrpGuiSpacing.ButtonSpacing);
    }

    private bool HasModifierOfType(ScenarioNpcAction action, ActionModifierTypeDisplay type)
        => action.Modifiers.Any(b => _actionModifierUiRegistry[b] == type);

    private void DrawActionModifiers(ScenarioNpcAction action) {
        ScenarioNpcActionModifier? modifierToRemove = null;
        for (var i = 0; i < action.Modifiers.Count; i++) {
            var modifier = action.Modifiers[i];
            using var id = ImRaii.PushId(i);

            ImGui.Dummy(ArrpGuiSpacing.VerticalSectionSpacing);

            ArrpGuiLayout.HeaderRow("##arrpActionModifierHeader",
                content: () => {
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextDisabled(_actionModifierUiRegistry[modifier].ShortName);
                },
                trailing: () => {
                    if (ImGuiComponents.IconButton("##arrpActionModifierRemove", FontAwesomeIcon.Trash))
                        modifierToRemove = modifier;
                    ArrpGuiLayout.Tooltip(loc["ScenarioEditor_Inspector_Action_RemoveModifier"]);
                }
            );

            _actionModifierUiRegistry.Draw(modifier);
        }

        if (modifierToRemove != null)
            action.Modifiers.Remove(modifierToRemove);
    }

    private void DrawActionBehavior(ScenarioNpcActionBehavior behavior) {
        ArrpGuiForm.Draw("##arrpActionBehaviorForm", form => {
            form.StretchedRow(loc["ScenarioEditor_Inspector_Action_LookAt"], () => DrawScenarioTargetCombo(behavior.LookAt, lookAt => behavior.LookAt = lookAt));

            form.CheckboxRow(loc["ScenarioEditor_Inspector_Action_KeepBehavior"], behavior.OverrideDefault,
                set => behavior.OverrideDefault = set, loc["ScenarioEditor_Inspector_Action_KeepBehavior_Desc"]);
        });
    }

    private void DrawActionProximityTrigger(ScenarioNpcActionProximityTrigger proximityTrigger) {
        ArrpGuiForm.Draw("##arrpActionProximityTriggerForm", form => {
            form.Row(loc["ScenarioEditor_Inspector_Action_ProximityTrigger_Mode"], () => {
                using var width = ImRaii.ItemWidth(ArrpGuiSpacing.NumericInputWidth * 2);
                using var combo = ImRaii.Combo("##value", DescribeProximityTriggerMode(proximityTrigger.Mode));
                if (!combo.Success)
                    return;

                foreach (var option in Enum.GetValues<ScenarioProximityTriggerMode>()) {
                    if (ImGui.Selectable(DescribeProximityTriggerMode(option), proximityTrigger.Mode == option)) {
                        proximityTrigger.Mode = option;
                    }
                }
            }, loc["ScenarioEditor_Inspector_Action_ProximityTrigger_Mode_Desc"]);

            form.Row(loc["ScenarioEditor_Inspector_Action_ProximityTrigger_Radius"], () => {
                using var width = ImRaii.ItemWidth(ArrpGuiSpacing.NumericInputWidth);
                var radius = proximityTrigger.Radius;
                if (ImGui.InputFloat("y.##value", ref radius, step: 0.5f, format: "%.1f")) {
                    proximityTrigger.Radius = Math.Max(radius, 0.5f);
                }
            });

            form.Row(loc["ScenarioEditor_Inspector_Action_ProximityTrigger_TimeLimit"], () => {
                using var disabled = ImRaii.Disabled(proximityTrigger.IsEndless);
                using var width = ImRaii.ItemWidth(ArrpGuiSpacing.NumericInputWidth);
                var timeLimit = proximityTrigger.TimeLimit;
                if (ImGui.InputFloat("s.##value", ref timeLimit, step: 0.5f, format: "%.1f")) {
                    proximityTrigger.TimeLimit = Math.Max(timeLimit, 0.5f);
                }
            });
        });
    }

    private string DescribeProximityTriggerMode(ScenarioProximityTriggerMode mode) => mode switch {
        ScenarioProximityTriggerMode.Endless => loc["ScenarioEditor_Inspector_Action_ProximityTrigger_Mode_Endless"],
        ScenarioProximityTriggerMode.SkipAfterTimeLimit => loc["ScenarioEditor_Inspector_Action_ProximityTrigger_Mode_SkipAfterTimeLimit"],
        _ => mode.ToString()
    };

    private void RegisterActionModifierUi() {
        _actionModifierUiRegistry.Register(
            new ActionModifierTypeDisplay {
                Icon = FontAwesomeIcon.ArrowsTurnToDots,
                ShortName = loc["ScenarioEditor_Inspector_Action_Behavior"],
                Help = loc["ScenarioEditor_Inspector_Action_AddBehavior_Desc"],
            },
            create: () => new ScenarioNpcActionBehavior(),
            summary: (b) => b.OverrideDefault ? loc["ScenarioEditor_Outline_KeepsBehavior"] : string.Empty,
            draw: DrawActionBehavior);
        _actionModifierUiRegistry.Register(
            new ActionModifierTypeDisplay {
                Icon = FontAwesomeIcon.UserClock,
                ShortName = loc["ScenarioEditor_Inspector_Action_ProximityTrigger"],
                Help = loc["ScenarioEditor_Inspector_Action_AddProximityTrigger_Desc"],
            },
            create: () => new ScenarioNpcActionProximityTrigger(),
            summary: (t) => t.IsEndless ? loc["ScenarioEditor_Outline_ProximityTrigger_Endless"] : loc["ScenarioEditor_Outline_ProximityTrigger_SkipAfterTimeLimit"],
            draw: DrawActionProximityTrigger);
    }
}

public sealed class ActionModifierTypeDisplay {
    public required FontAwesomeIcon Icon { get; init; }
    public required string ShortName { get; init; }
    public required string Help { get; init; }
}
