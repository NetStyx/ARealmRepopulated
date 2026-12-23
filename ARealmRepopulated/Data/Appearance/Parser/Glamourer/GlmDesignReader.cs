using ARealmRepopulated.Core.Json;
using ARealmRepopulated.Infrastructure;
using FFXIVClientStructs.FFXIV.Common.Math;
using System.Text.Json.Nodes;

namespace ARealmRepopulated.Data.Appearance.Parser.Glamourer;

/// <summary>
/// Applies a Glamourer design onto the current appearance.
/// </summary>
public static class GlmDesignReader {

    private const int CustomizeByteCount = 26;

    private static readonly Dictionary<string, Action<NpcAppearanceData, byte>> CustomizeOptions = new() {
        ["Race"] = (data, value) => data.SetOption(CustomizeIndex.Race, value),
        ["Gender"] = (data, value) => data.SetOption(CustomizeIndex.Sex, value),
        ["BodyType"] = (data, value) => data.SetOption(CustomizeIndex.BodyType, value),
        ["Height"] = (data, value) => data.SetOption(CustomizeIndex.Height, value),
        ["Clan"] = (data, value) => data.SetOption(CustomizeIndex.Tribe, value),
        ["Face"] = (data, value) => data.SetOption(CustomizeIndex.Face, value),
        ["Hairstyle"] = (data, value) => data.SetOption(CustomizeIndex.HairStyle, value),
        ["Highlights"] = (data, value) => data.SetOptionEnabled(CustomizeIndex.Highlights, value != 0),
        ["SkinColor"] = (data, value) => data.SetOption(CustomizeIndex.SkinColor, value),
        ["EyeColorRight"] = (data, value) => data.SetOption(CustomizeIndex.EyeColorRight, value),
        ["HairColor"] = (data, value) => data.SetOption(CustomizeIndex.HairColor, value),
        ["HighlightsColor"] = (data, value) => data.SetOption(CustomizeIndex.HighlightsColor, value),
        ["FacialFeature1"] = (data, value) => data.SetFacialFeature(0, value != 0),
        ["FacialFeature2"] = (data, value) => data.SetFacialFeature(1, value != 0),
        ["FacialFeature3"] = (data, value) => data.SetFacialFeature(2, value != 0),
        ["FacialFeature4"] = (data, value) => data.SetFacialFeature(3, value != 0),
        ["FacialFeature5"] = (data, value) => data.SetFacialFeature(4, value != 0),
        ["FacialFeature6"] = (data, value) => data.SetFacialFeature(5, value != 0),
        ["FacialFeature7"] = (data, value) => data.SetFacialFeature(6, value != 0),
        ["LegacyTattoo"] = (data, value) => data.SetFacialFeature(7, value != 0),
        ["TattooColor"] = (data, value) => data.SetOption(CustomizeIndex.FacialFeaturesColor, value),
        ["Eyebrows"] = (data, value) => data.SetOption(CustomizeIndex.Eyebrows, value),
        ["EyeColorLeft"] = (data, value) => data.SetOption(CustomizeIndex.EyeColorLeft, value),
        ["EyeShape"] = (data, value) => data.SetOption(CustomizeIndex.EyeShape, value),
        ["SmallIris"] = (data, value) => data.SetOptionEnabled(CustomizeIndex.EyeShape, value != 0),
        ["Nose"] = (data, value) => data.SetOption(CustomizeIndex.Nose, value),
        ["Jaw"] = (data, value) => data.SetOption(CustomizeIndex.Jaw, value),
        ["Mouth"] = (data, value) => data.SetOption(CustomizeIndex.Mouth, value),
        ["Lipstick"] = (data, value) => data.SetOptionEnabled(CustomizeIndex.Mouth, value != 0),
        ["LipColor"] = (data, value) => data.SetOption(CustomizeIndex.LipColorFurPattern, value),
        ["MuscleMass"] = (data, value) => data.SetOption(CustomizeIndex.MuscleMass, value),
        ["TailShape"] = (data, value) => data.SetOption(CustomizeIndex.TailShape, value),
        ["BustSize"] = (data, value) => data.SetOption(CustomizeIndex.BustSize, value),
        ["FacePaint"] = (data, value) => data.SetOption(CustomizeIndex.FacePaint, value),
        ["FacePaintReversed"] = (data, value) => data.SetOptionEnabled(CustomizeIndex.FacePaint, value != 0),
        ["FacePaintColor"] = (data, value) => data.SetOption(CustomizeIndex.FacePaintColor, value),
    };

    public static NpcAppearanceData Read(JsonObject design, NpcAppearanceData current, ArrpItemData itemData) {

        var customize = design["Customize"] as JsonObject
            ?? throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the design has no customize entry");

        var data = current.Copy();
        data.AppearanceId = Guid.NewGuid();

        ApplyCustomize(customize, data);

        var equipment = design["Equipment"] as JsonObject;
        data.MainHand = ReadWeapon(equipment, "MainHand", ItemSlots.MainHand, data.MainHand, itemData);
        data.OffHand = ReadWeapon(equipment, "OffHand", ItemSlots.OffHand, data.OffHand, itemData);
        data.HeadGear = ReadEquipment(equipment, "Head", ItemSlots.Head, data.HeadGear, itemData);
        data.Body = ReadEquipment(equipment, "Body", ItemSlots.Body, data.Body, itemData);
        data.Hands = ReadEquipment(equipment, "Hands", ItemSlots.Hands, data.Hands, itemData);
        data.Legs = ReadEquipment(equipment, "Legs", ItemSlots.Legs, data.Legs, itemData);
        data.Feet = ReadEquipment(equipment, "Feet", ItemSlots.Feet, data.Feet, itemData);
        data.Ears = ReadEquipment(equipment, "Ears", ItemSlots.Ears, data.Ears, itemData);
        data.Neck = ReadEquipment(equipment, "Neck", ItemSlots.Neck, data.Neck, itemData);
        data.Wrists = ReadEquipment(equipment, "Wrists", ItemSlots.Wrists, data.Wrists, itemData);
        data.RightRing = ReadEquipment(equipment, "RFinger", ItemSlots.RightRing, data.RightRing, itemData);
        data.LeftRing = ReadEquipment(equipment, "LFinger", ItemSlots.LeftRing, data.LeftRing, itemData);

        if (ReadSwitch(equipment, "Hat", "Show") is { } hatShown)
            data.HideHeadgear = !hatShown;
        if (ReadSwitch(equipment, "Weapon", "Show") is { } weaponShown)
            data.HideWeapons = !weaponShown;
        if (ReadSwitch(equipment, "Visor", "IsToggled") is { } visorClosed)
            data.CloseVisor = visorClosed;
        if (ReadSwitch(equipment, "VieraEars", "Show") is { } earsShown)
            data.HideVieraEars = !earsShown;

        if (ReadApplied(design["Bonus"] as JsonObject, "Glasses") is { } glasses)
            data.Glasses = new GlmDesignItem(glasses["BonusId"].GetULongOrNull() ?? 0).ToGlassesRow();

        var parameters = design["Parameters"] as JsonObject;
        var extendedAppearance = data.ExtendedAppearance ?? new NpcExtendedAppearance();
        extendedAppearance.SkinColor = ReadColor(parameters, "SkinDiffuse") ?? extendedAppearance.SkinColor;
        extendedAppearance.MuscleTone = ReadApplied(parameters, "MuscleTone")?["Percentage"].GetFloatOrNull() ?? extendedAppearance.MuscleTone;
        extendedAppearance.MouthColor = ReadColorWithOpacity(parameters, "LipDiffuse") ?? extendedAppearance.MouthColor;
        extendedAppearance.HairColor = ReadColor(parameters, "HairDiffuse") ?? extendedAppearance.HairColor;
        extendedAppearance.HairHighlight = ReadColor(parameters, "HairHighlight") ?? extendedAppearance.HairHighlight;
        extendedAppearance.LeftEyeColor = ReadColor(parameters, "LeftEye") ?? extendedAppearance.LeftEyeColor;
        extendedAppearance.RightEyeColor = ReadColor(parameters, "RightEye") ?? extendedAppearance.RightEyeColor;
        extendedAppearance.FeatureColor = ReadColor(parameters, "FeatureColor") ?? extendedAppearance.FeatureColor;
        data.ExtendedAppearance = extendedAppearance.HasAnyValue ? extendedAppearance : null;

        return data;
    }

    private static void ApplyCustomize(JsonObject customize, NpcAppearanceData data) {

        // Non-human models keep the raw customize bytes without apply flags, humans have one entry per option.
        var rawBytes = customize["Array"].GetStringOrNull();
        var appliesClan = ReadApplied(customize, "Clan") != null;

        // No model id means human.
        if (rawBytes != null || appliesClan) {
            data.ModelCharaId = customize["ModelId"].GetIntOrNull() ?? 0;
            data.ModelSkeletonId = 0;
        }

        if (rawBytes != null) {
            data.SetCustomize(ReadCustomizeArray(rawBytes));
            return;
        }

        // Every option is written for a human, so a missing one means the design is laid out differently.
        foreach (var (name, setOption) in CustomizeOptions) {
            var entry = customize[name] as JsonObject;
            var value = entry?["Value"].GetByteOrNull()
                ?? throw new AppearanceImportException(AppearanceImportFailure.Damaged, $"the design has no readable value for the option {name}");

            // Glamourer has no checkbox for these two. They belong to the clan.
            var isApplied = name is "Race" or "BodyType" ? appliesClan : IsApplied(entry!);
            if (isApplied)
                setOption(data, value);
        }
    }

    private static byte[] ReadCustomizeArray(string rawBytes) {
        byte[] bytes;
        try {
            bytes = Convert.FromBase64String(rawBytes);
        } catch (FormatException ex) {
            throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the customize array is not base64 text", ex);
        }

        return bytes.Length == CustomizeByteCount ? bytes
            : throw new AppearanceImportException(AppearanceImportFailure.Damaged, $"the customize array has {bytes.Length} bytes instead of {CustomizeByteCount}");
    }

    private static WeaponModel? ReadWeapon(JsonObject? equipment, string slotName, ItemSlots itemSlot, WeaponModel? current, ArrpItemData itemData) {
        if (equipment?[slotName] is not JsonObject slot)
            return current;

        var weapon = IsApplied(slot)
            ? new GlmDesignItem(slot["ItemId"].GetULongOrNull() ?? 0).ToWeapon(itemData, itemSlot)
            : current;
        if (weapon == null)
            return null;

        var stains = ReadStains(slot, new GearStains(current?.Stain0 ?? 0, current?.Stain1 ?? 0));
        return weapon with { Stain0 = stains.Stain0, Stain1 = stains.Stain1 };
    }

    private static EquipmentModel? ReadEquipment(JsonObject? equipment, string slotName, ItemSlots itemSlot, EquipmentModel? current, ArrpItemData itemData) {
        if (equipment?[slotName] is not JsonObject slot)
            return current;

        var gear = IsApplied(slot)
            ? new GlmDesignItem(slot["ItemId"].GetULongOrNull() ?? 0).ToEquipment(itemData, itemSlot)
            : current;
        if (gear == null)
            return null;

        var stains = ReadStains(slot, new GearStains(current?.Stain0 ?? 0, current?.Stain1 ?? 0));
        return gear with { Stain0 = stains.Stain0, Stain1 = stains.Stain1 };
    }

    private readonly record struct GearStains(byte Stain0, byte Stain1);

    private static GearStains ReadStains(JsonObject slot, GearStains current)
        => IsApplied(slot, "ApplyStain")
            ? new GearStains(slot["Stain"].GetByteOrNull() ?? 0, slot["Stain2"].GetByteOrNull() ?? 0)
            : current;

    private static bool? ReadSwitch(JsonObject? equipment, string name, string valueName)
        => ReadApplied(equipment, name)?[valueName].GetBoolOrNull();

    private static Vector3? ReadColor(JsonObject? parameters, string name) {
        if (ReadApplied(parameters, name) is not { } color
            || color["Red"].GetFloatOrNull() is not { } red
            || color["Green"].GetFloatOrNull() is not { } green
            || color["Blue"].GetFloatOrNull() is not { } blue) {
            return null;
        }

        // Glamourer allows negative color values, the game shows them as zero.
        red = MathF.Max(red, 0f);
        green = MathF.Max(green, 0f);
        blue = MathF.Max(blue, 0f);

        // The design stores the square root of each color channel, the game uses the square.
        return new Vector3(red * red, green * green, blue * blue);
    }

    private static Vector4? ReadColorWithOpacity(JsonObject? parameters, string name) {
        if (ReadColor(parameters, name) is not { } color
            || parameters?[name]?["Alpha"].GetFloatOrNull() is not { } opacity) {
            return null;
        }

        return new Vector4(color.X, color.Y, color.Z, MathF.Max(opacity, 0f));
    }

    private static JsonObject? ReadApplied(JsonObject? parent, string name)
        => parent?[name] is JsonObject entry && IsApplied(entry) ? entry : null;

    // Glamourer writes an apply flag only when it is set, so a missing one means not applied.
    private static bool IsApplied(JsonObject entry, string flag = "Apply")
        => entry[flag].GetBoolOrNull() == true;
}
