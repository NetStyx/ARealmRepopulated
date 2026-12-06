using ARealmRepopulated.Core.ArrpGui.Components;
using ARealmRepopulated.Core.ArrpGui.Style;
using ARealmRepopulated.Core.Services.Npcs;
using ARealmRepopulated.Core.SpatialMath;
using ARealmRepopulated.Data.Scenarios;
using ARealmRepopulated.Infrastructure;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using System.Numerics;
using CsMaths = FFXIVClientStructs.FFXIV.Common.Math;

namespace ARealmRepopulated.Windows;

public partial class ScenarioEditorWindow {

    private const int PathPointListRows = 8;

    private void DrawActionSelection() {

        ImGui.TextDisabled(loc["ScenarioEditor_ActorData_Actions_Group_Timing"]);
        DrawActionSelectionEntry(new ScenarioNpcWaitingAction());
        DrawActionSelectionEntry(new ScenarioNpcSyncAction());

        ImGui.Separator();
        ImGui.TextDisabled(loc["ScenarioEditor_ActorData_Actions_Group_Pose"]);
        DrawActionSelectionEntry(new ScenarioNpcIdleAction());
        DrawActionSelectionEntry(new ScenarioNpcEmoteAction());
        DrawActionSelectionEntry(new ScenarioNpcTimelineAction());

        ImGui.Separator();
        ImGui.TextDisabled(loc["ScenarioEditor_ActorData_Actions_Group_Movement"]);
        DrawActionSelectionEntry(new ScenarioNpcMovementAction { TargetPosition = objectTable.LocalPlayer?.Position ?? new CsMaths.Vector3() });
        DrawActionSelectionEntry(new ScenarioNpcPathAction { Points = [new() { Point = objectTable.LocalPlayer?.Position.AsCsVector() ?? new CsMaths.Vector3(), Speed = NpcSpeed.Running }] });
        DrawActionSelectionEntry(new ScenarioNpcRotationAction { TargetRotation = objectTable.LocalPlayer?.Rotation ?? 0f });

        ImGui.Separator();
        ImGui.TextDisabled(loc["ScenarioEditor_ActorData_Actions_Group_Lifecycle"]);
        DrawActionSelectionEntry(new ScenarioNpcSpawnAction());
        DrawActionSelectionEntry(new ScenarioNpcDespawnAction());
    }

    private void DrawActionSelectionEntry(ScenarioNpcAction action) {
        if (ImGui.Selectable(_actionUiRegistry[action].ShortName())) {
            AddAction(action);
        }
        ArrpGuiLayout.Tooltip(_actionUiRegistry[action].Help());
    }

    private void DrawWaitingAction(ScenarioNpcWaitingAction waitingAction) {
        if (waitingAction.Duration > 0f)
            return;

        using (ImRaii.Disabled())
            ImGui.TextWrapped(loc["ScenarioEditor_ActorData_Actions_AWaiting_EndlessHint"]);
    }

    private void DrawIdleAction(ScenarioNpcIdleAction idleAction) {
        ArrpGuiForm.Draw("##arrpIdleActionForm", form
            => DrawPoseStateRow(form, PoseType.Idle,
                loc["ScenarioEditor_ActorData_Actions_AIdle_PoseState"],
                loc["ScenarioEditor_ActorData_Actions_AIdle_PoseStateHint"],
                idleAction.PoseState, poseState => idleAction.PoseState = poseState));

        if (idleAction.PoseState != 0 || idleAction.Duration != 0f)
            return;

        using (ImRaii.Disabled())
            ImGui.TextWrapped(loc["ScenarioEditor_ActorData_Actions_AIdle_ResetHint"]);
    }

    private void DrawRotationAction(ScenarioNpcRotationAction rotationAction) {
        ArrpGuiForm.Draw("##arrpRotationActionForm", form => form.Row(loc["ScenarioEditor_ActorData_Actions_ARotation_Caption"], () => {
            using (ImRaii.ItemWidth(ArrpGuiSpacing.NumericInputWidth)) {
                var rotation = rotationAction.TargetRotation;
                if (ImGui.InputFloat("##value", ref rotation)) {
                    rotationAction.TargetRotation = rotation;
                }
            }

            ImGui.SameLine(0, ArrpGuiSpacing.InlineIconSpacing);
            if (ImGui.SmallButton(loc["ScenarioEditor_ActorData_Actions_ARotation_SetCurrent"])) {
                rotationAction.TargetRotation = objectTable.LocalPlayer?.Rotation ?? 0f;
            }
        }));
    }

    private void DrawMovementAction(ScenarioNpcMovementAction moveAction) {
        ArrpGuiForm.Draw("##arrpMovementActionForm", form => {
            DrawPositionRow(form, moveAction.TargetPosition, position => moveAction.TargetPosition = position,
                loc["ScenarioEditor_ActorData_Actions_AMove_Position_CurrentLocationHint"]);
            DrawSpeedRow(form, moveAction);
        });
    }

    private void DrawEmoteAction(ScenarioNpcEmoteAction emoteAction) {
        var emoteRow = animationData.GetEmote(emoteAction.Emote);

        ArrpGuiForm.Draw("##arrpEmoteActionForm", form => {

            form.Row(loc["ScenarioEditor_ActorData_Actions_AEmote_Select"], () => {
                var emoteName = $"{emoteAction.Emote} - {emoteRow.Name}";
                using (ImRaii.Disabled())
                using (ImRaii.ItemWidth(-(ImGui.GetFrameHeight() + ImGui.GetTextLineHeight())))
                    ImGui.InputText("##value", ref emoteName);

                ImGui.SameLine();
                if (ImGuiComponents.IconButton(FontAwesomeIcon.WandMagicSparkles)) {
                    emotePicker.OpenPopup();
                }
                ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_AEmote_SelectHint"]);

                if (emotePicker.Popup(out var emoteId)) {
                    emoteAction.Emote = emoteId;
                }
            });

            form.StretchedRow(loc["ScenarioEditor_ActorData_Actions_AEmote_Target"],
                () => DrawTargetCombo(emoteAction.Target, loc["ScenarioEditor_Target_Nobody"], target => emoteAction.Target = target),
                loc["ScenarioEditor_ActorData_Actions_AEmote_Target_Desc"]);

            if (emoteRow.TryGetPoseType(out var emotePoseType)) {
                DrawPoseStateRow(form, emotePoseType,
                    loc["ScenarioEditor_ActorData_Actions_AEmote_PoseState"],
                    loc["ScenarioEditor_ActorData_Actions_AEmote_PoseStateHint"],
                    emoteAction.PoseState, poseState => emoteAction.PoseState = poseState);
            }

            if (emoteAction.Emote == 0 || !emoteRow.EmoteMode.IsValid)
                return;

            var emoteCondition = (CharacterModes)emoteRow.EmoteMode.Value.ConditionMode;

            if (emoteCondition != CharacterModes.EmoteLoop && emoteCondition != CharacterModes.InPositionLoop) {
                form.CheckboxRow(loc["ScenarioEditor_ActorData_Actions_AEmote_Loop"], emoteAction.Loop, value => emoteAction.Loop = value);
            }

            if (emoteCondition == CharacterModes.InPositionLoop) {
                form.CheckboxRow(loc["ScenarioEditor_ActorData_Actions_AEmote_StayInPos"], emoteAction.StayInEmotePose, value => emoteAction.StayInEmotePose = value);
            }

            if (emoteRow.InteractsWithLayout()) {
                form.CheckboxRow(loc["ScenarioEditor_ActorData_Actions_AEmote_InteractWithLayout"], emoteAction.InteractWithLayout, value => emoteAction.InteractWithLayout = value);
            }
        });
    }

    private void DrawPathAction(ScenarioNpcPathAction pathAction) {
        ArrpGuiForm.Draw("##arrpPathActionForm", form => form.Row(loc["ScenarioEditor_ActorData_Actions_APath_Tension"], () => {
            ImGui.SetNextItemWidth(-1);
            var tension = pathAction.Tension;
            if (ImGui.SliderFloat("##value", ref tension, 0f, 1f)) {
                pathAction.Tension = tension;
            }
        }, loc["ScenarioEditor_ActorData_Actions_APath_TensionHint"]));

        ArrpGuiLayout.SectionHeader(loc["ScenarioEditor_ActorData_Actions_APath_PointsTitle"]);

        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, loc["ScenarioEditor_ActorData_Actions_APath_AddPoint"])) {
            AddPathPoint(pathAction);
        }
        ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_APath_AddPointHint"]);

        ImGui.Dummy(ArrpGuiSpacing.VerticalHeaderSpacing);

        if (pathAction.Points.Count == 0)
            return;

        var style = ImGui.GetStyle();
        using (ImRaii.PushColor(ImGuiCol.ChildBg, style.Colors[(int)ImGuiCol.FrameBg]))
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, style.FrameRounding))
        using (var list = ImRaii.Child("##arrpPathActionPoints", new Vector2(0, ImGui.GetFrameHeightWithSpacing() * PathPointListRows), true, ImGuiWindowFlags.AlwaysVerticalScrollbar)) {
            if (list.Success) {
                DrawPathPointList(pathAction);
            }
        }

        ImGui.Dummy(ArrpGuiSpacing.VerticalSectionSpacing);

        var selectedIndex = SelectedPathMovementPoint == null ? -1 : pathAction.Points.IndexOf(SelectedPathMovementPoint);
        if (selectedIndex < 0) {
            using (ImRaii.Disabled())
                ImGui.TextWrapped(loc["ScenarioEditor_ActorData_Actions_APath_NoPointSelected"]);
        } else {
            DrawPathPointDetail(pathAction, selectedIndex);
        }
    }

    private void AddPathPoint(ScenarioNpcPathAction pathAction) {
        var point = new PathMovementPoint {
            Speed = SelectedPathMovementPoint?.Speed ?? NpcSpeed.Running,
            CustomSpeed = SelectedPathMovementPoint?.CustomSpeed ?? 0f,
            Point = objectTable.LocalPlayer?.Position.AsCsVector() ?? CsMaths.Vector3.Zero
        };

        var index = SelectedPathMovementPoint == null ? -1 : pathAction.Points.IndexOf(SelectedPathMovementPoint);
        if (index >= 0) {
            pathAction.Points.Insert(index + 1, point);
        } else {
            pathAction.Points.Add(point);
        }

        SelectedPathMovementPoint = point;
    }

    private void DrawPathPointList(ScenarioNpcPathAction pathAction) {
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, ArrpGuiSpacing.TableCellPadding);
        using var table = ImRaii.Table("##arrpPathActionPointsTable", 3, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.NoBordersInBody | ImGuiTableFlags.RowBg);
        if (!table.Success)
            return;

        ImGui.TableSetupColumn("##arrpPathPointIndex", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("##arrpPathPointSpeed", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("##arrpPathPointPosition", ImGuiTableColumnFlags.WidthStretch);

        for (var i = 0; i < pathAction.Points.Count; i++) {
            var point = pathAction.Points[i];
            var isSelected = SelectedPathMovementPoint == point;

            using var id = ImRaii.PushId($"arrpPathPoint{i}");

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (ImGui.Selectable($"{i + 1}", isSelected, ImGuiSelectableFlags.SpanAllColumns)) {
                SelectedPathMovementPoint = isSelected ? null : point;
            }
            ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_APath_SelectPointHint"]);

            ImGui.TableNextColumn();
            ImGui.Text(DescribeSpeed(point));

            ImGui.TableNextColumn();
            var position = $"{point.Point.X:0.0}  {point.Point.Y:0.0}  {point.Point.Z:0.0}";
            // keep the same gap to the scrollbar as between the columns
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(position).X - ArrpGuiSpacing.TableCellPadding.X);
            ImGui.TextDisabled(position);
        }
    }

    private void DrawPathPointDetail(ScenarioNpcPathAction pathAction, int index) {
        var point = pathAction.Points[index];

        ArrpGuiLayout.HeaderRow("##arrpPathPointHeader", () => {
            ImGui.AlignTextToFramePadding();
            ImGui.Text(loc["ScenarioEditor_ActorData_Actions_APath_PointTitle", index + 1]);
        }, () => {
            using (ImRaii.Disabled(index == 0)) {
                if (ImGuiComponents.IconButton("##moveUp", FontAwesomeIcon.ArrowUp)) {
                    (pathAction.Points[index - 1], pathAction.Points[index]) = (pathAction.Points[index], pathAction.Points[index - 1]);
                }
            }
            ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_APath_MoveUpHint"]);

            ImGui.SameLine(0, ArrpGuiSpacing.ButtonSpacing);
            using (ImRaii.Disabled(index == pathAction.Points.Count - 1)) {
                if (ImGuiComponents.IconButton("##moveDown", FontAwesomeIcon.ArrowDown)) {
                    (pathAction.Points[index + 1], pathAction.Points[index]) = (pathAction.Points[index], pathAction.Points[index + 1]);
                }
            }
            ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_APath_MoveDownHint"]);

            ImGui.SameLine(0, ArrpGuiSpacing.ButtonSpacing);
            if (ImGuiComponents.IconButton("##remove", FontAwesomeIcon.Trash)) {
                pathAction.Points.RemoveAt(index);
                SelectedPathMovementPoint = pathAction.Points.Count == 0 ? null : pathAction.Points[Math.Min(index, pathAction.Points.Count - 1)];
            }
            ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_APath_RemovePointHint"]);
        });

        ArrpGuiForm.Draw("##arrpPathPointForm", form => {
            DrawPositionRow(form, point.Point, position => point.Point = position,
                loc["ScenarioEditor_ActorData_Actions_APath_Position_CurrentLocationHint"]);
            DrawSpeedRow(form, point);
        });
    }

    private void DrawPositionRow(ArrpGuiForm form, CsMaths.Vector3 position, Action<CsMaths.Vector3> onChange, string currentLocationHint)
        => form.Row(loc["ScenarioEditor_ActorData_Actions_AMove_Position"], () => {
            var value = position.AsVector();
            if (ImGui.InputFloat3("##value", ref value)) {
                onChange(value.AsCsVector());
            }

            ImGui.SameLine();
            if (ImGuiComponents.IconButton(FontAwesomeIcon.LocationCrosshairs) && objectTable.LocalPlayer != null) {
                onChange(objectTable.LocalPlayer.Position.AsCsVector());
            }
            ArrpGuiLayout.Tooltip(currentLocationHint);
        });

    private void DrawSpeedRow(ArrpGuiForm form, INpcSpeedSelection selection)
        => form.Row(loc["ScenarioEditor_ActorData_Actions_AMove_Speed"], ()
            => DrawSpeedSelector("##value", selection, 180));

    private unsafe void DrawTimelineAction(ScenarioNpcTimelineAction timelineAction) {
        ArrpGuiLayout.SectionHeader(loc["ScenarioEditor_ActorData_Actions_ATimeline_SlotsTitle"]);

        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, loc["ScenarioEditor_ActorData_Actions_ATimeline_AddTimelineSlot"])) {
            timelineAction.ActionSlots.Add(new TimelineActionSlot());
        }
        ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_ATimeline_AddTimelineSlot_Desc"]);

        ImGui.SameLine(0, ArrpGuiSpacing.InlineIconSpacing);
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.WandMagicSparkles, loc["ScenarioEditor_ActorData_Actions_ATimeline_AddTimelineSlot_CopyNpc"])) {
            npcPicker.OpenPopup();
        }
        ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_ATimeline_AddTimelineSlot_CopyNpc_Desc"]);

        if (npcPicker.Popup(out var npc)) {
            timelineAction.ActionSlots.Clear();
            var timelineSequencer = npc->Timeline.TimelineSequencer;
            foreach (var timelineId in timelineSequencer.TimelineIds) {
                if (timelineId == 0)
                    continue;

                timelineAction.ActionSlots.Add(new TimelineActionSlot { TimelineId = timelineId });
            }
        }

        ImGui.Dummy(ArrpGuiSpacing.VerticalHeaderSpacing);

        using (ImRaii.Disabled())
            ImGui.TextWrapped(loc[timelineAction.Duration > 0f
                ? "ScenarioEditor_ActorData_Actions_ATimeline_WaitHintWithDuration"
                : "ScenarioEditor_ActorData_Actions_ATimeline_WaitHint"]);

        if (timelineAction.Duration == 0f && timelineAction.ActionSlots.Any(s => s.WaitUntilFinished && animationData.IsLoopingTimeline(s.TimelineId))) {
            ImGui.Dummy(ArrpGuiSpacing.VerticalComponentSpacing);
            ArrpGuiLayout.IconNote(FontAwesomeIcon.ExclamationTriangle, ArrpGuiColors.ArrpYellow, loc["ScenarioEditor_ActorData_Actions_ATimeline_EndlessHint"]);
        }

        ImGui.Dummy(ArrpGuiSpacing.VerticalSectionSpacing);

        using var padding = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, ArrpGuiSpacing.TableCellPadding);
        using var table = ImRaii.Table("##arrpTimelineActionSlotTable", 5, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.NoBordersInBody | ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX);
        if (!table.Success)
            return;

        ImGui.TableSetupColumn("##arrpTimelineSlotControls", ImGuiTableColumnFlags.WidthFixed, 20);
        ImGui.TableSetupColumn(loc["ScenarioEditor_ActorData_Actions_ATimeline_Table_TimelineId"], ImGuiTableColumnFlags.WidthFixed, 140);
        ImGui.TableSetupColumn(loc["ScenarioEditor_ActorData_Actions_ATimeline_Table_Wait"], ImGuiTableColumnFlags.WidthFixed, 60);
        ImGui.TableSetupColumn(loc["ScenarioEditor_ActorData_Actions_ATimeline_Table_Slot"], ImGuiTableColumnFlags.WidthFixed, 90);
        ImGui.TableSetupColumn(loc["ScenarioEditor_ActorData_Actions_ATimeline_Table_TimelineKey"], ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        TimelineActionSlot? slotToRemove = null;

        for (var i = 0; i < timelineAction.ActionSlots.Count; i++) {
            var slot = timelineAction.ActionSlots[i];
            var otherSlots = timelineAction.ActionSlots
                .Where(s => s != slot && s.TimelineId != 0)
                .Select(s => animationData.GetTimelineSlot(s.TimelineId))
                .ToHashSet();
            var timelineSlot = animationData.GetTimelineSlot(slot.TimelineId);

            using var id = ImRaii.PushId($"arrpTimelineSlot{i}");

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (ImGuiComponents.IconButton("##remove", FontAwesomeIcon.Trash)) {
                slotToRemove = slot;
            }
            ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_ATimeline_Hint_RemoveSlot"]);

            ImGui.TableNextColumn();
            using (ImRaii.ItemWidth(-(ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X))) {
                var slotTimeline = slot.TimelineId;
                if (ImGui.InputUShort("##timelineId", ref slotTimeline, 0, 0)) {
                    slot.TimelineId = slotTimeline;
                }
            }

            ImGui.SameLine();
            timelinePicker.SetPopupName($"TimelinePicker{i}");
            if (ImGuiComponents.IconButton("##pick", FontAwesomeIcon.List)) {
                timelinePicker.OpenPopup();
            }

            if (timelinePicker.Popup(out var pickedTimeline, takenSlots: otherSlots)) {
                slot.TimelineId = (ushort)pickedTimeline.Value.RowId;
            }

            ImGui.TableNextColumn();
            using (ImRaii.Disabled(timelineAction.Duration > 0f)) {
                var waitUntilFinished = slot.WaitUntilFinished;
                if (ImGui.Checkbox("##wait", ref waitUntilFinished)) {
                    slot.WaitUntilFinished = waitUntilFinished;
                }
            }

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            if (slot.TimelineId != 0) {
                ImGui.Text(timelinePicker.GetSlotName(timelineSlot));
            }

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            if (slot.TimelineId != 0 && otherSlots.Contains(timelineSlot)) {
                ArrpGuiLayout.Badge(FontAwesomeIcon.ExclamationTriangle, ArrpGuiColors.ArrpYellow, loc["ScenarioEditor_ActorData_Actions_ATimeline_Hint_SlotTaken"]);
                ImGui.SameLine(0, ArrpGuiSpacing.InlineIconSpacing);
            }
            if (animationData.IsLoopingTimeline(slot.TimelineId)) {
                ArrpGuiLayout.Badge(FontAwesomeIcon.Recycle, tooltip: loc["ScenarioEditor_ActorData_Actions_ATimeline_Hint_Looping"]);
                ImGui.SameLine(0, ArrpGuiSpacing.InlineIconSpacing);
            }
            ImGui.TextDisabled($"{animationData.GetActionTimeline(slot.TimelineId).Key}");
        }

        if (slotToRemove != null)
            timelineAction.ActionSlots.Remove(slotToRemove);
    }

    private void DrawSpeedSelector(string id, INpcSpeedSelection selection, float comboWidth) {
        using var pushedId = ImRaii.PushId(id);

        using (ImRaii.ItemWidth(comboWidth)) {
            DrawSpeedCombo("##speed", selection.Speed, speed => {
                if (speed == NpcSpeed.Custom && selection.CustomSpeed <= 0f)
                    selection.CustomSpeed = MovementMotion.DefaultCustomSpeed;

                selection.Speed = speed;
            });
        }

        if (selection.Speed != NpcSpeed.Custom)
            return;

        ImGui.SameLine(0, ArrpGuiSpacing.ButtonSpacing);
        using (ImRaii.ItemWidth(-1)) {
            var customSpeed = selection.CustomSpeed;
            if (ImGui.DragFloat("##customSpeed", ref customSpeed, 0.05f, MovementMotion.MinCustomSpeed, MovementMotion.MaxCustomSpeed,
                $"%.2f {loc["ScenarioEditor_ActorData_Actions_WalkSpeed_Unit"]}"))
                selection.CustomSpeed = MovementMotion.ClampSpeed(customSpeed);
        }
        ArrpGuiLayout.Tooltip(loc["ScenarioEditor_ActorData_Actions_WalkSpeed_CustomHint"]);
    }

    private void DrawSpeedCombo(string id, NpcSpeed speed, Action<NpcSpeed> onChange) {
        using var combo = ImRaii.Combo(id, DescribeSpeed(speed));
        if (!combo.Success)
            return;

        foreach (var option in Enum.GetValues<NpcSpeed>()) {
            if (ImGui.Selectable(DescribeSpeed(option), speed == option)) {
                onChange(option);
            }
        }
    }

    // Offers the player and the other actors of the scenario. A target that is not on offer, like a deleted actor, shows as missing.
    private void DrawTargetCombo(ScenarioTarget? target, string unsetLabel, Action<ScenarioTarget?> onChange, bool offersNobody = false) {
        List<(string Label, ScenarioTarget? Target)> options = [(unsetLabel, null)];
        if (offersNobody)
            options.Add((loc["ScenarioEditor_Target_Nobody"], new(ScenarioTargetKind.Nobody)));
        options.Add((loc["ScenarioEditor_Target_Player"], new(ScenarioTargetKind.Player)));

        var firstActor = options.Count;
        foreach (var other in ScenarioObject.Npcs.Where(n => n != SelectedScenarioNpc))
            options.Add((ActorLabel(other), new(ScenarioTargetKind.Actor, other.Identifier)));

        var selected = options.FindIndex(o => o.Target == target);
        var isMissing = selected < 0;

        var color = ImRaii.PushColor(ImGuiCol.Text, ArrpGuiColors.ArrpYellow, isMissing);
        using var combo = ImRaii.Combo("##value", isMissing ? loc["ScenarioEditor_Target_Missing"] : options[selected].Label);
        color.Dispose();

        if (isMissing)
            ArrpGuiLayout.Tooltip(loc["ScenarioEditor_Target_Missing_Desc"]);

        if (!combo.Success)
            return;

        for (var i = 0; i < options.Count; i++) {
            if (i == firstActor)
                ImGui.Separator();

            using var id = ImRaii.PushId(i);
            if (i >= firstActor) {
                ArrpGuiLayout.Badge(FontAwesomeIcon.User, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
                ImGui.SameLine(0, ArrpGuiSpacing.InlineIconSpacing);
            }

            if (ImGui.Selectable(options[i].Label, i == selected))
                onChange(options[i].Target);
        }
    }

    private void DrawPoseStateRow(ArrpGuiForm form, PoseType poseType, string label, string hint, byte value, Action<byte> onChange) {
        var poseStateCount = animationData.GetPoseStateCount(poseType);
        if (poseStateCount <= 1)
            return;

        form.Row(label, () => {
            ImGui.SetNextItemWidth(-1);
            var poseState = (int)value;
            if (ImGui.SliderInt("##value", ref poseState, 0, poseStateCount - 1)) {
                onChange((byte)poseState);
            }
        }, hint);
    }

}

public sealed record NpcActionTypeDisplay(Func<string> ShortName, Func<string> Help);

public sealed class NpcActionUiRegistry : TypeDisplayRegistry<ScenarioNpcAction, NpcActionTypeDisplay> {
    public void Register<T>(Func<string> shortName, Func<string> help, Func<T, string>? summary = null, Action<T>? draw = null) where T : ScenarioNpcAction
        => Add<T>(new(shortName, help), a => summary != null ? summary((T)a) : string.Empty, a => draw?.Invoke((T)a));
}
