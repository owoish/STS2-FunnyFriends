using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Localization;

namespace FunnyFriends;

public sealed class GoldenCirclet : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;
    protected override string Art => "golden-circlet";
    public override bool HasUponPickupEffect => true;
    public override List<(string, string)> Localization => new RelicLoc("黄金头环", "这是一个头环。", "这是一个头环。");

    // Kept in the save schema so runs created before disguises can be restored.
    [SavedProperty] public string? HiddenRelicSave { get; set; }

    internal static RelicModel[] EligibleEffects(IRunState run)
        => ModelDb.AllRelics.Where(relic => relic is not GoldenCirclet
            && relic.Rarity is RelicRarity.Common or RelicRarity.Uncommon or RelicRarity.Rare or RelicRarity.Shop
            && relic.IsAllowed(run)).OrderBy(relic => relic.Id.Entry, StringComparer.Ordinal).ToArray();
}

internal static class CircletAppearance
{
    private static readonly SavedSpireField<RelicModel, string?> Skin = new(() => null, "FunnyFriends_CircletAppearance");
    private static readonly JsonSerializerOptions LegacySaveOptions = new() { IncludeFields = true };

    internal static void RegisterSaveField() => GC.KeepAlive(Skin);
    internal static bool IsDisguised(RelicModel relic) => Skin.Get(relic) is not null;

    private static void Disguise(RelicModel relic) => Skin.Set(relic, "golden-circlet");

    [HarmonyPatch(typeof(RelicCmd), nameof(RelicCmd.Obtain), [typeof(RelicModel), typeof(Player), typeof(int)])]
    private static class ObtainPatch
    {
        private static void Prefix(ref RelicModel relic, Player player)
        {
            if (relic is not GoldenCirclet) return;

            var run = player.RunState;
            var pool = GoldenCirclet.EligibleEffects(run)
                .Where(candidate => candidate.IsStackable || player.GetRelicById(candidate.Id) is null)
                .ToArray();
            if (pool.Length == 0) return;

            var selected = pool[player.PlayerRng.NonCombatGeneration.NextInt(pool.Length)].ToMutable();
            selected.IsWax = relic.IsWax;
            Disguise(selected);
            player.RelicGrabBag.Remove(relic);
            run.SharedRelicGrabBag.Remove(relic);
            relic = selected;
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.FromSerializable))]
    private static class LegacySavePatch
    {
        private static void Postfix(ref RelicModel __result)
        {
            if (__result is not GoldenCirclet { HiddenRelicSave: { } legacy }) return;

            var save = JsonSerializer.Deserialize<SerializableRelic>(legacy, LegacySaveOptions);
            if (save?.Id is not { } id || id == __result.Id || ModelDb.GetByIdOrNull<RelicModel>(id) is null) return;

            var restored = RelicModel.FromSerializable(save);
            restored.IsWax |= __result.IsWax;
            restored.IsMelted |= __result.IsMelted;
            Disguise(restored);
            __result = restored;
        }
    }

    [HarmonyPatch(typeof(RelicCmd), nameof(RelicCmd.Replace))]
    private static class ReplacePatch
    {
        private static void Prefix(RelicModel original, RelicModel replace)
        {
            if (replace is not GoldenCirclet && IsDisguised(original)) Disguise(replace);
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.Icon), MethodType.Getter)]
    private static class IconPatch
    {
        private static bool Prefix(RelicModel __instance, ref Texture2D __result)
        {
            if (!IsDisguised(__instance)) return true;
            __result = ModelDb.Relic<GoldenCirclet>().Icon;
            return false;
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.IconOutline), MethodType.Getter)]
    private static class OutlinePatch
    {
        private static bool Prefix(RelicModel __instance, ref Texture2D __result)
        {
            if (!IsDisguised(__instance)) return true;
            __result = ModelDb.Relic<GoldenCirclet>().IconOutline;
            return false;
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.BigIcon), MethodType.Getter)]
    private static class BigIconPatch
    {
        private static bool Prefix(RelicModel __instance, ref Texture2D __result)
        {
            if (!IsDisguised(__instance)) return true;
            __result = ModelDb.Relic<GoldenCirclet>().BigIcon;
            return false;
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.Title), MethodType.Getter)]
    private static class TitlePatch
    {
        private static bool Prefix(RelicModel __instance, ref LocString __result)
        {
            if (!IsDisguised(__instance)) return true;
            __result = ModelDb.Relic<GoldenCirclet>().Title;
            return false;
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.DynamicDescription), MethodType.Getter)]
    private static class DescriptionPatch
    {
        private static bool Prefix(RelicModel __instance, ref LocString __result)
        {
            if (!IsDisguised(__instance)) return true;
            __result = ModelDb.Relic<GoldenCirclet>().DynamicDescription;
            return false;
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.HoverTip), MethodType.Getter)]
    private static class HoverTipPatch
    {
        private static bool Prefix(RelicModel __instance, ref HoverTip __result)
        {
            if (!IsDisguised(__instance)) return true;

            var circlet = ModelDb.Relic<GoldenCirclet>();
            var description = circlet.DynamicDescription;
            var status = __instance.IsMelted ? "RELIC_IS_MELTED" : __instance.IsUsedUp ? "RELIC_USED_UP" : null;
            if (status is not null)
            {
                var statusDescription = new LocString("gameplay_ui", status);
                statusDescription.Add("description", description);
                description = statusDescription;
            }

            __result = new HoverTip(circlet.Title, description);
            __result.SetCanonicalModel(circlet);
            return false;
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.HoverTips), MethodType.Getter)]
    private static class HoverTipsPatch
    {
        private static bool Prefix(RelicModel __instance, ref IEnumerable<IHoverTip> __result)
        {
            if (!IsDisguised(__instance)) return true;
            __result = [__instance.HoverTip];
            return false;
        }
    }
}
