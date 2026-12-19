using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Events;

namespace FunnyFriends;

// Extend the actual vanilla pools, preserving vanilla option generation and its event synchronization.
[HarmonyPatch(typeof(Neow), "get_PositiveOptions")]
internal static class NeowOptionsPatch
{
    private static IEnumerable<EventOption> Postfix(IEnumerable<EventOption> __result, Neow __instance)
    {
        var result = __result.ToList();
        var owner = __instance.Owner;
        if (owner == null || owner.RunState.Players.Count > 1)
            result.Add(AncientOptions.Make(__instance, ModelDb.Relic<SweetFish>()));
        if (owner == null || owner.Character is Ironclad)
            result.Add(AncientOptions.Make(__instance, ModelDb.Relic<PerfectCard>()));
        result.Add(AncientOptions.Make(__instance, ModelDb.Relic<FxEasy>()));
        return result;
    }
}

[HarmonyPatch(typeof(Vakuu), "get_Pool3")]
internal static class VakuuOptionsPatch
{
    private static IEnumerable<EventOption> Postfix(IEnumerable<EventOption> __result, Vakuu __instance)
        => __result.Append(AncientOptions.Make(__instance, ModelDb.Relic<PondFish>()));
}

[HarmonyPatch(typeof(Orobas), "get_OptionPool2")]
internal static class OrobasOptionsPatch
{
    private static IEnumerable<EventOption> Postfix(IEnumerable<EventOption> __result, Orobas __instance)
        => __result.Append(AncientOptions.Make(__instance, ModelDb.Relic<LangLang>()));
}

[HarmonyPatch(typeof(Neow), "GenerateInitialOptions")]
internal static class NeowAnthonyReplacementPatch
{
    private const ulong AnthonyNeowMixin = 0x414E54484F4E59UL;

    private static IReadOnlyList<EventOption> Postfix(IReadOnlyList<EventOption> __result, Neow __instance)
    {
        var owner = __instance.Owner;
        if (owner == null || owner.RunState.Modifiers.Count > 0 || __result.Count != 3)
            return __result;

        // Deterministic per-run, per-player-slot seed so all multiplayer peers agree
        // without consuming Neow's own RNG stream.
        var rng = new Rng(owner, __instance.Id, AnthonyNeowMixin);
        if (rng.NextInt(100) >= 5)
            return __result;

        return
        [
            AncientOptions.Make(__instance, ModelDb.Relic<Anthony>()),
            AncientOptions.Make(__instance, ModelDb.Relic<SpiritAnthony>()),
            AncientOptions.Make(__instance, ModelDb.Relic<DivineAnthony>())
        ];
    }
}

[HarmonyPatch(typeof(Neow), "get_AllPossibleOptions")]
internal static class NeowAllPossibleOptionsPatch
{
    private static IEnumerable<EventOption> Postfix(IEnumerable<EventOption> __result, Neow __instance)
        => __result
            .Append(AncientOptions.Make(__instance, ModelDb.Relic<Anthony>()))
            .Append(AncientOptions.Make(__instance, ModelDb.Relic<SpiritAnthony>()))
            .Append(AncientOptions.Make(__instance, ModelDb.Relic<DivineAnthony>()));
}

internal static class AncientOptions
{
    private static readonly System.Reflection.MethodInfo RelicOption = AccessTools.GetDeclaredMethods(typeof(AncientEventModel))
        .Single(m => m.Name == "RelicOption" && !m.IsGenericMethod && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(string));
    public static EventOption Make(AncientEventModel ancient, RelicModel relic)
        => (EventOption)RelicOption.Invoke(ancient, [relic.ToMutable(), "INITIAL"])!;
}
