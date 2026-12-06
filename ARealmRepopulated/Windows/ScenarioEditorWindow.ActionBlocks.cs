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

    private const string AddActionBlockPopupId = "##arrpScenarioEditorAddActionBlock";

    private void DrawActionAddBlock(ScenarioNpcAction action) {
        if (!action.CanHaveBlocks)
            return;

        var hasEveryType = _actionBlockUiRegistry.Types.All(type => HasBlockOfType(action, type));
        using (ImRaii.Disabled(hasEveryType)) {
            if (ImGuiComponents.IconButton("##arrpActionAddBlock", FontAwesomeIcon.Plus)) {
                ImGui.OpenPopup(AddActionBlockPopupId);
            }
        }
        ArrpGuiLayout.Tooltip(loc[hasEveryType ? "ScenarioEditor_Inspector_Action_AllBlocksAdded" : "ScenarioEditor_Inspector_Action_AddBlock"]);

        using (var popup = ArrpGuiLayout.Popup(AddActionBlockPopupId)) {
            if (popup.Success) {
                foreach (var type in _actionBlockUiRegistry.Types) {
                    var isAdded = HasBlockOfType(action, type);
                    using (ImRaii.Disabled(isAdded)) {
                        if (ImGui.Selectable(type.ShortName())) {
                            action.Blocks.Add(type.Create());
                        }
                    }
                    ArrpGuiLayout.Tooltip(isAdded ? loc["ScenarioEditor_Inspector_Action_BlockAlreadyAdded"] : type.Help());
                }
            }
        }

        ImGui.SameLine(0, ArrpGuiSpacing.ButtonSpacing);
    }

    private bool HasBlockOfType(ScenarioNpcAction action, ActionBlockTypeDisplay type)
        => action.Blocks.Any(b => _actionBlockUiRegistry[b] == type);

    private void DrawActionBlocks(ScenarioNpcAction action) {
        ScenarioNpcActionBlock? blockToRemove = null;
        for (var i = 0; i < action.Blocks.Count; i++) {
            var block = action.Blocks[i];
            using var id = ImRaii.PushId(i);

            ImGui.Dummy(ArrpGuiSpacing.VerticalSectionSpacing);
            ArrpGuiLayout.HeaderRow("##arrpActionBlockHeader", () => {
                ImGui.AlignTextToFramePadding();
                ImGui.TextDisabled(_actionBlockUiRegistry[block].ShortName());
            }, () => {
                if (ImGuiComponents.IconButton("##arrpActionBlockRemove", FontAwesomeIcon.Trash))
                    blockToRemove = block;
                ArrpGuiLayout.Tooltip(loc["ScenarioEditor_Inspector_Action_RemoveBlock"]);
            });

            _actionBlockUiRegistry.Draw(block);
        }

        if (blockToRemove != null)
            action.Blocks.Remove(blockToRemove);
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

    private void RegisterActionBlockUi() {
        _actionBlockUiRegistry.Register(
            create: () => new ScenarioNpcActionBehavior(),
            icon: FontAwesomeIcon.ArrowsTurnToDots,
            shortName: () => loc["ScenarioEditor_Inspector_Action_Behavior"],
            help: () => loc["ScenarioEditor_Inspector_Action_AddBehavior_Desc"],
            summary: (b) => b.KeepForRestOfRun ? loc["ScenarioEditor_Outline_KeepsBehavior"] : string.Empty,
            draw: DrawActionBehavior
        );
    }
}

public sealed record ActionBlockTypeDisplay(FontAwesomeIcon Icon, Func<ScenarioNpcActionBlock> Create, Func<string> ShortName, Func<string> Help);

public sealed class ActionBlockUiRegistry : TypeDisplayRegistry<ScenarioNpcActionBlock, ActionBlockTypeDisplay> {
    public void Register<T>(Func<T> create, FontAwesomeIcon icon, Func<string> shortName, Func<string> help, Func<T, string> summary, Action<T> draw) where T : ScenarioNpcActionBlock
        => Add<T>(new(icon, create, shortName, help), b => summary((T)b), b => draw((T)b));
}
