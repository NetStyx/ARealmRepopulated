using ARealmRepopulated.Core.ArrpGui.Style;
using ARealmRepopulated.Core.l10n;
using ARealmRepopulated.Data.Appearance;
using ARealmRepopulated.Infrastructure;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using System.Numerics;
using Glasses = Lumina.Excel.Sheets.Glasses;
using Item = Lumina.Excel.Sheets.Item;

namespace ARealmRepopulated.Core.ArrpGui.Components;

public readonly record struct ArrpGuiGearPick(ulong ModelKey, Item? Item);

public class ArrpGuiItemPicker(ArrpItemData itemData, ArrpGuiGameIcon gameIcon, ArrpTranslation loc) {

    private const string PopupName = "##ArrpItemPicker";

    private enum SourceFilter {
        All,
        Items,
        NpcGear
    }

    private readonly record struct PickerEntry<T>(string Name, SourceFilter? Source, uint Icon, T Value);

    private string _search = string.Empty;
    private int _source = (int)SourceFilter.All;

    private List<PickerEntry<ArrpGuiGearPick>>? _gear;
    private List<PickerEntry<Glasses>>? _glasses;

    /// <summary>
    /// The name of an item. A model without an item is described by its numbers.
    /// </summary>
    public static string Describe(ItemSlots slot, Item? item, ulong modelKey) {
        if (item is { } known)
            return known.Name.ToString();

        var parts = ItemModelData.DecodeModel(slot, modelKey);
        return slot.IsWeapon()
            ? $"(?) {parts.ModelSet} / {parts.ModelBase} / {parts.ModelVariant}"
            : $"(?) {parts.ModelBase} / {parts.ModelVariant}";
    }

    public void OpenPopup() {
        _search = string.Empty;
        _gear = null;
        _glasses = null;
        ImGui.OpenPopup(PopupName);
    }

    public bool DrawItems(ItemSlots slot, ulong currentModelKey, out ArrpGuiGearPick? pick) {

        pick = null;

        using var popup = ArrpGuiLayout.Popup(PopupName);
        if (!popup.Success)
            return false;

        ImGui.SetNextItemWidth(ImGui.GetFrameHeight() * 6);
        if (ImGui.Combo("##ArrpItemPickerSource", ref _source, [loc["ArrpGuiPicker_Filter_All"], loc["ArrpGuiPicker_Item_Source_Items"], loc["ArrpGuiPicker_Item_Source_NpcGear"]], 3))
            _gear = null;

        ImGui.SameLine();
        if (DrawSearch())
            _gear = null;

        _gear ??= [.. GetGear(slot).Where(r => r.Name.Contains(_search, StringComparison.OrdinalIgnoreCase))];

        var current = _gear.FindIndex(r => r.Value.ModelKey == currentModelKey);
        return DrawTable(_gear, current, isNothingSelected: currentModelKey == 0, out pick);
    }

    public bool DrawGlasses(ushort currentRowId, out Glasses? glasses) {

        glasses = null;

        using var popup = ArrpGuiLayout.Popup(PopupName);
        if (!popup.Success)
            return false;

        if (DrawSearch())
            _glasses = null;

        _glasses ??= [.. itemData.GetNamedGlasses()
            .Select(g => new PickerEntry<Glasses>(g.Name.ToString(), Source: null, (uint)g.Icon, g))
            .Where(r => r.Name.Contains(_search, StringComparison.OrdinalIgnoreCase))];

        var current = _glasses.FindIndex(r => r.Value.RowId == currentRowId);
        return DrawTable(_glasses, current, isNothingSelected: currentRowId == 0, out glasses);
    }

    private IEnumerable<PickerEntry<ArrpGuiGearPick>> GetGear(ItemSlots slot) {
        var source = (SourceFilter)_source;

        if (source != SourceFilter.NpcGear) {
            foreach (var item in itemData.GetEquippableItems(slot)) {
                var modelKey = item.GetModelKey(slot);
                yield return new PickerEntry<ArrpGuiGearPick>(Describe(slot, item, modelKey), SourceFilter.Items, item.Icon, new ArrpGuiGearPick(modelKey, item));
            }
        }

        if (source != SourceFilter.Items) {
            foreach (var modelKey in itemData.GetNpcOnlyModels(slot)) {
                yield return new PickerEntry<ArrpGuiGearPick>(Describe(slot, item: null, modelKey), SourceFilter.NpcGear, Icon: 0, new ArrpGuiGearPick(modelKey, Item: null));
            }
        }
    }

    private bool DrawSearch() {
        ImGui.SetNextItemWidth(-1);
        return ImGui.InputTextWithHint("##ArrpItemPickerSearch", loc["ArrpGuiPicker_Search"], ref _search, 64);
    }

    private bool DrawTable<T>(List<PickerEntry<T>> rows, int current, bool isNothingSelected, out T? picked) where T : struct {
        picked = null;

        var iconSize = new Vector2(ImGui.GetFrameHeight() * 2);
        var rowHeight = iconSize.Y + (ImGui.GetStyle().CellPadding.Y * 2);
        var opening = ImGui.IsWindowAppearing();

        var isPicked = false;

        using (var table = ImRaii.Table("##ArrpItemPickerTable", 2, ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.ScrollY, new Vector2(ImGui.GetFrameHeight() * 24, rowHeight * 8))) {
            if (!table.Success)
                return false;

            ImGui.TableSetupColumn("##itemPickerNameCol", ImGuiTableColumnFlags.WidthStretch, -1);
            ImGui.TableSetupColumn("##itemPickerSourceCol", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight() * 4);
            ImGui.TableSetupScrollFreeze(0, 1);

            if (DrawRow("##ArrpItemPickerNone", loc["ArrpGuiPicker_Item_None"], source: null, icon: 0, isNothingSelected, iconSize, hasNoneMark: true)) {
                ImGui.CloseCurrentPopup();
                isPicked = true;
            }

            if (opening && current >= 0) {
                ImGui.SetScrollY(current * rowHeight);
            }

            var clipper = new ImGuiListClipper();
            clipper.Begin(rows.Count, rowHeight);
            while (clipper.Step()) {
                for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++) {
                    if (DrawRow($"##ArrpItemPickerEntry{i}", rows[i].Name, rows[i].Source, rows[i].Icon, i == current, iconSize)) {
                        ImGui.CloseCurrentPopup();
                        picked = rows[i].Value;
                        isPicked = true;
                    }
                }
            }
            clipper.End();
        }

        using (ImRaii.PushColor(ImGuiCol.Text, ArrpGuiColors.NoteColor)) {
            ImGui.TextWrapped(loc["ArrpGuiPicker_Item_ModelDisclaimer"]);
        }

        return isPicked;
    }

    private bool DrawRow(string id, string name, SourceFilter? source, uint icon, bool selected, Vector2 iconSize, bool hasNoneMark = false) {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();

        var start = ImGui.GetCursorPos();
        var clicked = ImGui.Selectable(id, selected, ImGuiSelectableFlags.SpanAllColumns, new Vector2(0, iconSize.Y));

        var textY = start.Y + ((iconSize.Y - ImGui.GetTextLineHeight()) / 2);
        ImGui.SetCursorPos(start);
        gameIcon.Draw(icon, iconSize);
        if (hasNoneMark)
            gameIcon.DrawNoneMark(iconSize);
        ImGui.SameLine();
        ImGui.SetCursorPosY(textY);
        ImGui.TextUnformatted(name);

        ImGui.TableNextColumn();
        ImGui.SetCursorPosY(textY);
        ImGui.TextDisabled(source switch {
            SourceFilter.Items => loc["ArrpGuiPicker_Item_Source_Items"],
            SourceFilter.NpcGear => loc["ArrpGuiPicker_Item_Source_NpcGear"],
            _ => string.Empty
        });

        return clicked;
    }
}
