using FunnyFriends;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.ValueProps;

static class ActiveRelicChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }

    public static async Task Run(Harmony harness)
    {
        ActionTypes.Initialize();
        Check(ActionTypes.TryGetActionType(ActionTypes.TypeToId<NetActivateFriendRelic>(), out var actionType)
            && actionType == typeof(NetActivateFriendRelic), "game registers the custom relic network action");
        var getter = AccessTools.PropertyGetter(typeof(CombatManager), "IsInProgress");
        harness.Patch(getter, prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Yes)));
        ulong? oldLocal = LocalContext.NetId;
        try
        {
            foreach (ulong local in new ulong[] { 1, 2 })
            {
                LocalContext.NetId = local;
                var run = RunState.CreateForTest(players: [
                    Player.CreateForNewRun<Deprived>(UnlockState.all, 1),
                    Player.CreateForNewRun<Deprived>(UnlockState.all, 2)], seed: "SCOUTTEST");
                var state = new CombatState(runState: run) { CurrentSide = CombatSide.Player };
                foreach (var player in run.Players)
                {
                    player.ResetCombatState();
                    state.AddPlayer(player);
                    player.PlayerCombatState!.Phase = PlayerTurnPhase.Play;
                }

                var owner = run.Players[0];
                var abigail = (Abigail)ModelDb.Relic<Abigail>().ToMutable();
                owner.AddRelicInternal(abigail);
                var enemy = state.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, null);
                state.AddCreature(enemy);
                int hp = enemy.CurrentHp;
                await CreatureCmd.GainBlock(enemy, 20, ValueProp.Unpowered, null);
                await Activate(abigail, owner, owner.PlayerCombatState!.TurnNumber + 1);
                Check(enemy.CurrentHp == hp && abigail.Status == RelicStatus.Normal, "a relic request from another turn does not apply");
                await Activate(abigail, owner);
                await Activate(abigail, owner);
                Check(enemy.CurrentHp == hp - 10 && enemy.Block == 20 && enemy.GetPower<VulnerablePower>()?.Amount == 1,
                    "Abigail bypasses block and resolves only once per combat");
                await abigail.BeforeCombatStart();
                Check(abigail.Status == RelicStatus.Normal, "Abigail can be used again in the next combat");

                Abigail AddCircletWithAbigail()
                {
                    var hidden = ModelDb.Relic<Abigail>().ToMutable();
                    var original = (GoldenCirclet)ModelDb.Relic<GoldenCirclet>().ToMutable();
                    original.HiddenRelicSave = System.Text.Json.JsonSerializer.Serialize(hidden.ToSerializable(),
                        new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
                    var circlet = (Abigail)RelicModel.FromSerializable(original.ToSerializable());
                    owner.AddRelicInternal(circlet);
                    return circlet;
                }

                var first = AddCircletWithAbigail();
                var second = AddCircletWithAbigail();
                int firstFlashes = 0;
                int secondFlashes = 0;
                first.Flashed += (_, _) => firstFlashes++;
                second.Flashed += (displayed, targets) =>
                {
                    Check(displayed == second && targets.Contains(owner.Creature), "The disguised Abigail keeps its native flash sender and targets");
                    secondFlashes++;
                };
                hp = enemy.CurrentHp;
                await Activate(second, owner);
                await Activate(second, owner);
                Check(enemy.CurrentHp == hp - 10 && firstFlashes == 0 && secondFlashes == 1,
                    "the second disguised Abigail activates once through the native relic slot after loading");

            }
        }
        finally
        {
            LocalContext.NetId = oldLocal;
            harness.Unpatch(getter, HarmonyPatchType.Prefix, harness.Id);
        }
    }

    private static async Task Activate(RelicModel relic, Player player, int? turn = null)
    {
        var sent = new NetActivateFriendRelic(relic.Id, turn ?? player.PlayerCombatState!.TurnNumber, player.Relics.IndexOf(relic));
        var writer = new PacketWriter();
        sent.Serialize(writer);
        var reader = new PacketReader();
        reader.Reset(writer.Buffer);
        var received = new NetActivateFriendRelic();
        received.Deserialize(reader);
        GameAction action = received.ToGameAction(player);
        await (Task)AccessTools.Method(action.GetType(), "ExecuteAction").Invoke(action, null)!;
    }
}
