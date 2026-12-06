using ARealmRepopulated.Core.ArrpGui.Components;
using ARealmRepopulated.Core.ArrpGui.Style;
using ARealmRepopulated.Core.Services.Scenarios;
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
            ArrpGuiLayout.HeaderRow("##arrpActionModifierHeader", () => {
                ImGui.AlignTextToFramePadding();
                ImGui.TextDisabled(_actionModifierUiRegistry[modifier].ShortName);
            }, () => {
                if (ImGuiComponents.IconButton("##arrpActionModifierRemove", FontAwesomeIcon.Trash))
                    modifierToRemove = modifier;
                ArrpGuiLayout.Tooltip(loc["ScenarioEditor_Inspector_Action_RemoveModifier"]);
            });

            _actionModifierUiRegistry.Draw(modifier);
        }

        if (modifierToRemove != null)
            action.Modifiers.Remove(modifierToRemove);
    }

    private void DrawActionBehavior(ScenarioNpcActionBehavior behavior) {
        ArrpGuiForm.Draw("##arrpActionBehaviorForm", form => {
            form.StretchedRow(loc["ScenarioEditor_Inspector_Action_LookAt"],
                () => DrawTargetCombo(behavior.LookAt, loc["ScenarioEditor_Inspector_Action_LookAt_Default"], lookAt => behavior.LookAt = lookAt, offersNobody: true),
                loc["ScenarioEditor_Inspector_Action_LookAt_Desc", ScenarioNpc.ProximityLookDistance]);

            form.CheckboxRow(loc["ScenarioEditor_Inspector_Action_KeepBehavior"], behavior.KeepForRestOfRun,
                keep => behavior.KeepForRestOfRun = keep, loc["ScenarioEditor_Inspector_Action_KeepBehavior_Desc"]);
        });
    }

    private void RegisterActionModifierUi() {
        _actionModifierUiRegistry.Register(
            new ActionModifierTypeDisplay {
                Icon = FontAwesomeIcon.ArrowsTurnToDots,
                ShortName = loc["ScenarioEditor_Inspector_Action_Behavior"],
                Help = loc["ScenarioEditor_Inspector_Action_AddBehavior_Desc"],
            },
            create: () => new ScenarioNpcActionBehavior(),
            summary: (b) => b.KeepForRestOfRun ? loc["ScenarioEditor_Outline_KeepsBehavior"] : string.Empty,
            draw: DrawActionBehavior);
    }
}

public sealed class ActionModifierTypeDisplay {
    public required FontAwesomeIcon Icon { get; init; }
    public required string ShortName { get; init; }
    public required string Help { get; init; }
}
