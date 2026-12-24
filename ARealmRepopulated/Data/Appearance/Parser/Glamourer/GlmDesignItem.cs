using ARealmRepopulated.Infrastructure;

namespace ARealmRepopulated.Data.Appearance.Parser.Glamourer;

// Glamourer stores an item as a single ulong, which is one of these:
// - A row in the item sheet
// - A row in the glasses sheet, with bit 49 set on top (missing in early designs)
// - A model without an item when bit 48 is set. Model, weapon type, variant and item type are packed (CustomItemId):
//   https://github.com/Ottermandias/Penumbra.GameData/blob/a636d1d9c6a6f6a53a0024a45c84cd85674337a3/Structs/IdTypes.cs#L218-L254
// - A placeholder a little below uint.MaxValue, for an empty slot (NothingId) or the npc smallclothes (SmallclothesId):
//   https://github.com/Ottermandias/Glamourer/blob/2a0fb8f1fa66efe0fde307a08a4b3d485437f745/Glamourer/Services/ItemManager.cs#L47-L54
public readonly record struct GlmDesignItem(ulong Value) {

    private bool CarriesModel => (Value & (1ul << 48)) != 0;

    public WeaponModel? ToWeapon(ArrpItemData itemData, ItemSlots slot) {
        if (CarriesModel) {
            var model = new WeaponModel { ModelSetId = (ushort)Value, Base = (ushort)(Value >> 16), Variant = (byte)(Value >> 32) };
            return model.ModelSetId == 0 ? null : model;
        }

        var modelKey = GetGlamourerModelKey(itemData, slot);
        return modelKey == 0 ? null : new WeaponModel(modelKey);
    }

    public EquipmentModel? ToEquipment(ArrpItemData itemData, ItemSlots slot) {
        if (CarriesModel) {
            var model = new EquipmentModel { ModelId = (ushort)Value, Variant = (byte)(Value >> 32) };
            return model.ModelId == 0 ? null : model;
        }

        if (IsSmallclothes)
            return new EquipmentModel { ModelId = 9903, Variant = 1 };

        var modelKey = GetGlamourerModelKey(itemData, slot);
        return modelKey == 0 ? null : new EquipmentModel(modelKey);
    }

    public ushort? ToGlassesRow()
        => CarriesModel || (ushort)Value == 0 ? null : (ushort)Value;

    private ulong GetGlamourerModelKey(ArrpItemData itemData, ItemSlots slot)
        => Value <= uint.MaxValue ? (itemData.GetItem((uint)Value)?.GetModelKey(slot) ?? 0) : 0;

    private bool IsSmallclothes => Value is > uint.MaxValue - 384 and <= uint.MaxValue - 256;
}
