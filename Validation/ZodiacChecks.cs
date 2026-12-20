using System.Runtime.CompilerServices;
using FunnyFriends;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.ValueProps;

internal static class ZodiacChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        await CheckLibra(check);
        await CheckCapricorn(check);
        await CheckWheel(check);
        await CheckAquarius(check);
        CheckVirgo(check);
        await CheckCancer(check);
        await CheckLeo(check);
        CheckZodiacTreasure(check);
    }

    private static RunState NewRun(int players = 1) => RunState.CreateForTest(
        players: Enumerable.Range(1, players)
            .Select(id => Player.CreateForNewRun<Deprived>(UnlockState.all, (ulong)id)).ToArray(),
        seed: "ZODIAC");

    private static T AddRelic<T>(Player player) where T : RelicModel
    {
        var relic = (T)ModelDb.Relic<T>().ToMutable();
        player.AddRelicInternal(relic);
        return relic;
    }

    private static async Task CheckLibra(Action<bool, string> check)
    {
        var run = NewRun();
        var player = run.Players[0];
        await CardPileCmd.RemoveFromDeck(player.Deck.Cards.ToArray(), false);
        var plain = run.CreateCard<StrikeIronclad>(player);
        var upgraded = run.CreateCard<StrikeIronclad>(player);
        var enchanted = run.CreateCard<StrikeIronclad>(player);
        var defend = run.CreateCard<DefendIronclad>(player);
        var other = run.CreateCard<Bash>(player);
        await CardPileCmd.Add([plain, upgraded, enchanted, defend, other], PileType.Deck);
        CardCmd.Upgrade(upgraded);
        CardCmd.Enchant<Swift>(enchanted, 1);
        CardCmd.Upgrade(defend);
        CardCmd.Enchant<Imbued>(defend, 1);

        run.AppendToMapPointHistory(MapPointType.Monster, RoomType.Monster, null);
        await AddRelic<Libra>(player).AfterObtained();
        var removed = run.CurrentMapPointHistoryEntry!.GetEntry(player.NetId).CardsRemoved;
        check(player.Deck.Cards.SequenceEqual([enchanted, defend, other])
            && removed.Select(card => card.CurrentUpgradeLevel).SequenceEqual([0, 1]),
            "Libra removes unenchanted Strikes before the enchanted one, and unupgraded before upgraded");
        check(defend.CurrentUpgradeLevel == 1 && new CardModel[] { enchanted, defend }.All(card =>
                card.Enchantment is LibraEnchantment && card.Keywords.Contains(CardKeyword.Eternal))
            && other.Enchantment is null, "Libra preserves upgrades and gives only remaining Strikes and Defends Eternal");
        var restored = CardModel.FromSerializable(defend.ToSerializable());
        check(restored.Enchantment is LibraEnchantment && !restored.IsRemovable && restored.CurrentUpgradeLevel == 1,
            "Libra's enchantment, Eternal, and upgrade survive serialization");
    }

    private static async Task CheckCapricorn(Action<bool, string> check)
    {
        var alternatives = AccessTools.Method(typeof(CardRewardAlternative), nameof(CardRewardAlternative.Generate));
        var harness = new Harmony("FunnyFriends.Validation.Capricorn");
        harness.Patch(alternatives, prefix: new HarmonyMethod(typeof(ZodiacChecks), nameof(SkipRewardActionButtons)));
        var offer = AccessTools.Method(typeof(RewardsSet), nameof(RewardsSet.Offer));
        harness.Patch(offer, prefix: new HarmonyMethod(typeof(ZodiacChecks), nameof(SetLocalRewardPlayer)));
        var manager = RunManager.Instance;
        var rewardsProperty = AccessTools.Property(typeof(RunManager), nameof(RunManager.RewardsSetSynchronizer));
        var choicesProperty = AccessTools.Property(typeof(RunManager), nameof(RunManager.PlayerChoiceSynchronizer));
        var previousRewards = rewardsProperty.GetValue(manager);
        var previousChoices = choicesProperty.GetValue(manager);
        var stackProperty = AccessTools.Property(typeof(RunManager), nameof(RunManager.CardSelectorStack));
        var previousStack = stackProperty.GetValue(manager);
        var previousNetId = LocalContext.NetId;
        var previousSelector = RewardsSet.testSelector;
        try
        {
            foreach (bool skip in new[] { false, true })
            {
                var run = NewRun();
                run.AppendToMapPointHistory(MapPointType.Monster, RoomType.Monster, null);
                var player = run.Players[0];
                var virgo = skip ? null : AddRelic<Virgo>(player);
                var anthony = AddRelic<DivineAnthony>(player);
                if (skip)
                    await CardPileCmd.Add(run.CreateCard<StrikeIronclad>(player), PileType.Deck);
                int hp = player.Creature.MaxHp;
                int gold = player.Gold;
                int cards = player.Deck.Cards.Count;

                var net = (NetSingleplayerGameService)RuntimeHelpers.GetUninitializedObject(typeof(NetSingleplayerGameService));
                using var choices = new PlayerChoiceSynchronizer(net, run);
                using var rewards = new RewardsSetSynchronizer(new RunLocationTargetedMessageBuffer(net), net, run, player.NetId);
                rewardsProperty.SetValue(manager, rewards);
                choicesProperty.SetValue(manager, choices);
                var selector = new TestCardSelector();
                selector.PrepareToSelectCardRewardAtIndex(2);
                stackProperty.SetValue(manager, new CardSelectorStack(run));
                using var selection = CardSelectorStack.SetTestSelector(selector);

                CardModel? selectedCard = null;
                RewardsSet.testSelector = async set =>
                {
                    var reward = (CardReward)set.Rewards.Single();
                    check(reward.CanSkip && reward.Cards.Count() == 3 && player.Deck.Cards.Count == cards
                        && player.Deck.Cards.All(card => !card.IsUpgraded),
                        "Capricorn offers one skippable three-card reward before adding or upgrading cards");
                    if (skip)
                    {
                        selector.PrepareToSelectCardReward((_, _) => default);
                        await rewards.SelectLocalReward(reward);
                        check(!reward.SuccessfullySelected && anthony.RewardScore == 0,
                            "Backing out of card selection does not count as skipping the reward");
                        rewards.SkipLocalRewardsSet();
                    }
                    else
                    {
                        check(virgo!.RewardsModified == 1 && reward.Cards.Where(card => card.Type != CardType.Status)
                            .All(card => card.Enchantment is not null), "Capricorn's reward activates Virgo exactly once");
                        selectedCard = reward.Cards.ElementAt(2);
                        await rewards.SelectLocalReward(reward);
                    }
                };

                await AddRelic<Capricorn>(player).AfterObtained();
                check(player.Creature.MaxHp == hp + 5 && player.Gold == gold + 50
                    && player.Potions.Count() == 1 && player.Deck.Cards.Count(card => card.IsUpgraded) == 1,
                    "Capricorn grants max HP, gold, a potion and an upgrade after resolving the reward");
                check(skip ? player.Deck.Cards.Count == cards : ReferenceEquals(player.Deck.Cards.Single(), selectedCard),
                    skip ? "Skipping Capricorn's reward adds no card and still upgrades the deck"
                         : "Capricorn adds the selected card, which can immediately receive the upgrade");
                check(anthony.RewardScore == (skip ? -1 : 1),
                    "Divine Anthony records the final reward outcome exactly once");
                LocalContext.NetId = previousNetId;
            }
        }
        finally
        {
            LocalContext.NetId = previousNetId;
            RewardsSet.testSelector = previousSelector;
            rewardsProperty.SetValue(manager, previousRewards);
            choicesProperty.SetValue(manager, previousChoices);
            stackProperty.SetValue(manager, previousStack);
            harness.Unpatch(alternatives, HarmonyPatchType.Prefix, harness.Id);
            harness.Unpatch(offer, HarmonyPatchType.Prefix, harness.Id);
        }
    }

    // The headless fixture has no save manager for the potion pickup.
    private static void SetLocalRewardPlayer(RewardsSet __instance) => LocalContext.NetId = __instance.Player.NetId;

    private static bool SkipRewardActionButtons(ref IReadOnlyList<CardRewardAlternative> __result)
    {
        __result = [];
        return false;
    }

    private static async Task CheckWheel(Action<bool, string> check)
    {
        var run = NewRun();
        var player = run.Players[0];
        var wheel = AddRelic<ZodiacWheel>(player);
        await wheel.AfterObtained();
        await wheel.AfterActEntered();
        check(!wheel.Spent && !player.Relics.OfType<ZodiacRelic>().Any(), "Zodiac Wheel waits for the next act");
        run.CurrentActIndex = 1;
        await wheel.AfterActEntered();
        run.CurrentActIndex = 2;
        await wheel.AfterActEntered();
        check(player.Relics.OfType<ZodiacRelic>().Select(relic => relic.Id).Distinct().Count() == 2
            && wheel.Status == RelicStatus.Disabled, "Zodiac Wheel grants two distinct signs once");
        var serialized = (ZodiacWheel)RelicModel.FromSerializable(wheel.ToSerializable());
        check(serialized.Spent && serialized.Status == RelicStatus.Disabled,
            "Zodiac Wheel stays disabled after save/load");

        var third = NewRun();
        third.CurrentActIndex = 2;
        var immediate = AddRelic<ZodiacWheel>(third.Players[0]);
        await immediate.AfterObtained();
        await immediate.AfterObtained();
        var signs = third.Players[0].Relics.OfType<ZodiacRelic>().Select(relic => relic.Id).ToArray();
        var peer = NewRun();
        peer.CurrentActIndex = 2;
        var replicated = (ZodiacWheel)RelicModel.FromSerializable(immediate.ToSerializable());
        peer.Players[0].AddRelicInternal(replicated);
        await replicated.AfterObtained();
        check(immediate.Spent && signs.Length == 1
            && signs.SequenceEqual(peer.Players[0].Relics.OfType<ZodiacRelic>().Select(relic => relic.Id)),
            "Act three Zodiac Wheel immediately grants one sign and reproduces it on remote pickup");
    }

    private static async Task CheckAquarius(Action<bool, string> check)
    {
        var run = NewRun(2);
        var player = run.Players[0];
        var ally = run.Players[1];
        var aquarius = AddRelic<Aquarius>(player);
        var allyPotion = (await PotionCmd.TryToProcure<FlexPotion>(ally)).potion;
        allyPotion.RemoveBeforeUse();
        await aquarius.AfterPotionUsed(allyPotion, null);
        check(aquarius.RollIndex == 0, "Aquarius ignores a teammate's potion");

        int replacements = 0;
        for (int i = 0; i < 64; i++)
        {
            var potion = (await PotionCmd.TryToProcure<FlexPotion>(player)).potion;
            potion.RemoveBeforeUse();
            await aquarius.AfterPotionUsed(potion, null);
            var replacement = player.Potions.SingleOrDefault();
            if (replacement is null) continue;
            replacements++;
            await PotionCmd.Discard(replacement);
        }
        check(aquarius.RollIndex == 64 && replacements is > 16 and < 48,
            "Aquarius rolls once per potion and can refill the freed slot");
    }

    public static async Task CheckCombat(Action<bool, string> check)
    {
        var run = NewRun(2);
        var player = run.Players[0];
        var ally = run.Players[1];
        var combat = new CombatState(runState: run);
        foreach (var participant in run.Players)
        {
            participant.ResetCombatState();
            combat.AddPlayer(participant);
            participant.PlayerCombatState!.Phase = PlayerTurnPhase.Play;
        }
        var attack = combat.CreateCard<StrikeIronclad>(player);
        var attackPlay = new CardPlay
        {
            Card = attack, Player = player, Target = null, ResultPile = PileType.Discard, Resources = new() { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 },
            IsAutoPlay = false, PlayIndex = 0, PlayCount = 1
        };
        var context = new ThrowingPlayerChoiceContext();
        var pisces = AddRelic<Pisces>(player);
        var taurus = AddRelic<Taurus>(player);
        await taurus.BeforeCombatStart();
        await taurus.AfterSideTurnStart(CombatSide.Player, [player.Creature, ally.Creature], combat);
        decimal Multiplier(Player dealer, ValueProp props) =>
            taurus.ModifyDamageMultiplicative(null, 10, props, dealer.Creature, attack, attackPlay);
        check(Multiplier(player, ValueProp.Move) == 1, "Taurus does not double damage on the first turn");
        await taurus.AfterSideTurnEnd(context, CombatSide.Player, [player.Creature, ally.Creature]);
        await taurus.AfterSideTurnStart(CombatSide.Player, [ally.Creature], combat);
        check(Multiplier(player, ValueProp.Move) == 1, "An ally's extra turn does not activate Taurus");
        await taurus.AfterSideTurnStart(CombatSide.Player, [player.Creature, ally.Creature], combat);
        check(Multiplier(player, ValueProp.Move) == 2 && Multiplier(ally, ValueProp.Move) == 1
            && Multiplier(player, ValueProp.Unpowered) == 1, "Taurus doubles only the owner's attack damage after skipping attacks");

        await pisces.AfterCardPlayed(context, attackPlay);
        await pisces.AfterCardPlayed(context, attackPlay);
        await taurus.AfterCardPlayed(context, attackPlay);
        var temporary = player.Creature.GetPower<PiscesStrengthPower>();
        check(temporary?.Amount == 2 && player.Creature.GetPower<StrengthPower>()?.Amount == 2,
            "Pisces grants one stacking point of temporary Strength per attack");
        player.PlayerCombatState!.Phase = PlayerTurnPhase.None;
        await pisces.AfterCardPlayed(context, attackPlay);
        check(temporary!.Amount == 2, "Pisces ignores attacks outside the owner's turn");
        await temporary.AfterSideTurnEnd(context, CombatSide.Player, [player.Creature]);
        check((player.Creature.GetPower<StrengthPower>()?.Amount ?? 0) == 0,
            "Pisces Strength expires at the owner's turn end");
        await taurus.AfterSideTurnEnd(context, CombatSide.Player, [player.Creature, ally.Creature]);
        await taurus.AfterSideTurnStart(CombatSide.Player, [player.Creature], combat);
        check(Multiplier(player, ValueProp.Move) == 1, "Playing an attack prevents Taurus on the next turn");

        var aries = AddRelic<Aries>(player);
        var blocked = new MegaCrit.Sts2.Core.Entities.Creatures.DamageResult(player.Creature, ValueProp.Move) { BlockedDamage = 6, UnblockedDamage = 0 };
        var hit = new MegaCrit.Sts2.Core.Entities.Creatures.DamageResult(player.Creature, ValueProp.Move) { UnblockedDamage = 7 };
        var selfLoss = new MegaCrit.Sts2.Core.Entities.Creatures.DamageResult(player.Creature, ValueProp.Unblockable | ValueProp.Unpowered) { UnblockedDamage = 4 };
        var allyHit = new MegaCrit.Sts2.Core.Entities.Creatures.DamageResult(ally.Creature, ValueProp.Move) { UnblockedDamage = 9 };
        await aries.AfterDamageReceived(context, player.Creature, blocked, ValueProp.Move, null, null);
        await aries.AfterDamageReceived(context, ally.Creature, allyHit, ValueProp.Move, null, null);
        check(player.Creature.GetPower<RoyaltiesPower>() is null && ally.Creature.GetPower<RoyaltiesPower>() is null,
            "Aries ignores blocked damage and teammate HP loss");
        await aries.AfterDamageReceived(context, player.Creature, hit, ValueProp.Move, null, null);
        await aries.AfterDamageReceived(context, player.Creature, selfLoss, ValueProp.Unblockable | ValueProp.Unpowered, null, null);
        var royalties = player.Creature.GetPower<RoyaltiesPower>();
        check(royalties?.Amount == 11, "Aries applies stacking Royalties equal to unblocked HP lost in combat");
        var combatRoom = new CombatRoom(combat);
        await royalties!.AfterCombatEnd(combatRoom);
        check(combatRoom.ExtraRewards[player].OfType<GoldReward>().Single().Amount == 11,
            "Aries Royalties grants matching end-of-combat Gold reward");
    }

    public static async Task CheckNewCombat(Action<bool, string> check)
    {
        var run = NewRun(2);
        var player = run.Players[0];
        var combat = new CombatState(runState: run);
        foreach (var participant in run.Players)
        {
            participant.ResetCombatState();
            combat.AddPlayer(participant);
            participant.PlayerCombatState!.Phase = PlayerTurnPhase.Play;
        }
        var attack = combat.CreateCard<StrikeIronclad>(player);
        var attackPlay = new CardPlay
        {
            Card = attack, Player = player, Target = null, ResultPile = PileType.Discard,
            Resources = new() { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 },
            IsAutoPlay = false, PlayIndex = 0, PlayCount = 1
        };
        var context = new ThrowingPlayerChoiceContext();

        // Gemini: playing two cards of the same cost consecutively draws 1 card, once per turn.
        var gemini = AddRelic<Gemini>(player);
        await gemini.BeforeCombatStart();
        await gemini.AfterSideTurnStart(CombatSide.Player, [player.Creature], combat);
        for (int i = 0; i < 4; i++)
            await CardPileCmd.Add(combat.CreateCard<DefendIronclad>(player), PileType.Draw);
        int geminiHand0 = PileType.Hand.GetPile(player).Cards.Count;
        await gemini.AfterCardPlayed(context, attackPlay);
        check(PileType.Hand.GetPile(player).Cards.Count == geminiHand0, "Gemini does not draw on first card played");
        await gemini.AfterCardPlayed(context, attackPlay);
        check(PileType.Hand.GetPile(player).Cards.Count == geminiHand0 + 1, "Gemini draws 1 card on two consecutive same-cost plays");
        await gemini.AfterCardPlayed(context, attackPlay);
        check(PileType.Hand.GetPile(player).Cards.Count == geminiHand0 + 1, "Gemini triggers only once per turn");
        await gemini.AfterSideTurnStart(CombatSide.Player, [player.Creature], combat);
        await gemini.AfterCardPlayed(context, attackPlay);
        await gemini.AfterCardPlayed(context, attackPlay);
        check(PileType.Hand.GetPile(player).Cards.Count == geminiHand0 + 2, "Gemini resets on next player turn");

        // Scorpio: applies 4 Poison to attacking enemies.
        var scorpio = AddRelic<Scorpio>(player);
        var enemy1 = combat.CreateCreature((MonsterModel)ModelDb.Monster<BigDummy>().ToMutable(), CombatSide.Enemy, null);
        combat.AddCreature(enemy1);
        enemy1.SetMaxHpInternal(100);
        enemy1.SetCurrentHpInternal(50);
        var enemy2 = combat.CreateCreature((MonsterModel)ModelDb.Monster<BigDummy>().ToMutable(), CombatSide.Enemy, null);
        combat.AddCreature(enemy2);
        enemy2.SetMaxHpInternal(100);
        enemy2.SetCurrentHpInternal(80);
        var enemyAttackHit = new DamageResult(player.Creature, ValueProp.Move) { UnblockedDamage = 5 };
        await scorpio.AfterDamageReceived(context, player.Creature, enemyAttackHit, ValueProp.Move, enemy1, null);
        check(enemy1.GetPower<PoisonPower>()?.Amount == 4, "Scorpio applies 4 Poison to attacking enemy");
        await scorpio.AfterDamageReceived(context, player.Creature, enemyAttackHit, ValueProp.Unpowered, enemy1, null);
        check(enemy1.GetPower<PoisonPower>()?.Amount == 4, "Scorpio ignores non-attack damage");

        // Sagittarius + 4 shooters: 60 HP, independent damage, turn-end / Fool tarot effects.
        Creature SpawnPet<T>() where T : MonsterModel
        {
            var pet = combat.CreateCreature((T)ModelDb.Monster<T>().ToMutable(), player.Creature.Side, null);
            player.PlayerCombatState!.AddPetInternal(pet);
            combat.AddCreature(pet);
            return pet;
        }
        var tarotIds = TarotCards.All.Select(c => c.Id).ToHashSet();
        var foolCreature = SpawnPet<FoolShooter>();
        var fool = (FoolShooter)foolCreature.Monster!;
        await fool.ApplyDisplayPower(context);
        check(foolCreature.MaxHp == 60 && foolCreature.CurrentHp == 60 && foolCreature.PetOwner == player
            && foolCreature.GetPower<FoolShooterPower>()?.Amount == 2,
            "FoolShooter spawns as 60-HP pet with display buff");
        int handBeforeTarot = PileType.Hand.GetPile(player).Cards.Count;
        await fool.AfterPlayerTurnStart(context, player);
        check(PileType.Hand.GetPile(player).Cards.Count == handBeforeTarot
            && foolCreature.GetPower<FoolShooterPower>()?.Amount == 1,
            "FoolShooter does not grant Tarot on turn 1 and counts down buff");
        await fool.AfterPlayerTurnStart(context, player);
        check(PileType.Hand.GetPile(player).Cards.Count == handBeforeTarot + 1
            && tarotIds.Contains(PileType.Hand.GetPile(player).Cards.Last().Id)
            && foolCreature.GetPower<FoolShooterPower>()?.Amount == 2,
            "FoolShooter grants a random Tarot card every 2 turns and resets buff");
        await CreatureCmd.GainBlock(player.Creature, 50m, ValueProp.Unpowered, null);
        int ownerBlockBefore = player.Creature.Block;
        await fool.BeforeDamageReceived(context, player.Creature, 10m, ValueProp.Move, enemy1, null);
        check(foolCreature.CurrentHp == 50 && player.Creature.Block == ownerBlockBefore,
            "Sagittarius shooter takes unblockable independent damage without consuming or being reduced by owner's Block");
        int handBeforeDeath = PileType.Hand.GetPile(player).Cards.Count;
        await fool.AfterDeath(context, foolCreature, null, false, 0f);
        check(PileType.Hand.GetPile(player).Cards.Count == handBeforeDeath + 1
            && tarotIds.Contains(PileType.Hand.GetPile(player).Cards.Last().Id),
            "FoolShooter grants a random Tarot card on death");

        var peaCreature = SpawnPet<PeaShooter>();
        var pea = (PeaShooter)peaCreature.Monster!;
        await pea.ApplyDisplayPower(context);
        int enemy1Hp = enemy1.CurrentHp;
        await pea.BeforeSideTurnEnd(context, CombatSide.Player, [player.Creature]);
        check(enemy1.CurrentHp == enemy1Hp - 8 && enemy2.CurrentHp == 80
            && peaCreature.GetPower<PeaShooterPower>()?.Amount == 8,
            "PeaShooter deals 8 damage to the lowest-HP enemy at turn end and shows buff");

        var snowCreature = SpawnPet<SnowPeaShooter>();
        var snow = (SnowPeaShooter)snowCreature.Monster!;
        await snow.ApplyDisplayPower(context);
        enemy1Hp = enemy1.CurrentHp;
        await snow.BeforeSideTurnEnd(context, CombatSide.Player, [player.Creature]);
        check(enemy1.CurrentHp == enemy1Hp - 4 && (enemy1.GetPower<WeakPower>()?.Amount ?? 0) >= 1
            && snowCreature.GetPower<SnowPeaShooterPower>()?.Amount == 4,
            "SnowPeaShooter deals 4 damage and applies Weak to the lowest-HP enemy and shows buff");

        var repCreature = SpawnPet<RepeaterShooter>();
        var rep = (RepeaterShooter)repCreature.Monster!;
        await rep.ApplyDisplayPower(context);
        enemy1Hp = enemy1.CurrentHp;
        await rep.BeforeSideTurnEnd(context, CombatSide.Player, [player.Creature]);
        check(enemy1.CurrentHp == enemy1Hp - 12
            && repCreature.GetPower<RepeaterShooterPower>()?.Amount == 6,
            "RepeaterShooter deals 6 damage twice to the lowest-HP enemy and shows buff");
    }

    private static async Task CheckCancer(Action<bool, string> check)
    {
        var run = NewRun(2);
        var player = run.Players[0];
        var ally = run.Players[1];
        AddRelic<Cancer>(player);

        int baseMax = player.Creature.MaxHp;
        player.Creature.SetCurrentHpInternal(baseMax - 10);
        await CreatureCmd.Heal(player.Creature, 5m);
        check(player.Creature.MaxHp == baseMax + 1 && player.Creature.CurrentHp == baseMax - 4,
            "Cancer grants one max HP on healing without recursing");

        await CreatureCmd.GainMaxHp(player.Creature, 5m);
        check(player.Creature.MaxHp == baseMax + 6,
            "Cancer does not trigger on max HP gains");

        player.Creature.SetCurrentHpInternal(player.Creature.MaxHp);
        await CreatureCmd.Heal(player.Creature, 3m);
        check(player.Creature.MaxHp == baseMax + 7 && player.Creature.CurrentHp == baseMax + 7,
            "Cancer triggers on positive heal attempts even at full HP");

        await CreatureCmd.Heal(player.Creature, 0m);
        check(player.Creature.MaxHp == baseMax + 7,
            "Cancer ignores zero-amount heals");

        int allyMax = ally.Creature.MaxHp;
        ally.Creature.SetCurrentHpInternal(allyMax - 5);
        await CreatureCmd.Heal(ally.Creature, 5m);
        check(ally.Creature.MaxHp == allyMax && player.Creature.MaxHp == baseMax + 7,
            "Cancer ignores teammate healing");
    }

    private static void CheckVirgo(Action<bool, string> check)
    {
        var run = NewRun(2);
        run.AppendToMapPointHistory(MapPointType.Monster, RoomType.Monster, null);
        var player = run.Players[0];
        var ally = run.Players[1];
        var virgo = AddRelic<Virgo>(player);
        var options = CardCreationOptions.ForNonCombatWithUniformOdds([player.Character.CardPool]);
        CardReward CreateReward(Player recipient) => new(
            [run.CreateCard<StrikeIronclad>(recipient), run.CreateCard<DefendIronclad>(recipient)],
            CardCreationSource.Other, recipient, options.WithFlags(CardCreationFlags.IsCardReward)) { CanSkip = false };

        var allyReward = CreateReward(ally);
        allyReward.Populate();
        check(allyReward.Cards.All(card => card.Enchantment is null) && virgo.DisplayAmount == 3,
            "Virgo ignores another player's card reward");
        var first = CreateReward(player);
        first.Populate();
        first.Populate();
        check(first.Cards.All(card => card.Enchantment is not null) && virgo.DisplayAmount == 2,
            "Virgo enchants eligible cards and charges a repeated population only once");
        for (int i = 0; i < 2; i++) CreateReward(player).Populate();
        first.Reroll();
        var fourth = CreateReward(player);
        fourth.Populate();
        check(virgo.IsUsedUp && first.Cards.All(card => card.Enchantment is not null)
            && fourth.Cards.All(card => card.Enchantment is null),
            "Virgo covers exactly three rewards and still enchants a reroll after the final charge");
        var restored = (Virgo)RelicModel.FromSerializable(virgo.ToSerializable());
        check(restored.RewardsModified == 3 && restored.Status == RelicStatus.Disabled,
            "Virgo reward count and disabled state survive serialization");
    }

    private static async Task CheckLeo(Action<bool, string> check)
    {
        var run = NewRun(2);
        var player = run.Players[0];
        var ally = run.Players[1];
        var leo = AddRelic<Leo>(player);
        check(leo.ModifyGoldGained(player, 50m) == 0m && leo.ModifyGoldGained(ally, 50m) == 50m,
            "Leo prevents only its owner from gaining Gold");

        var potions = Enumerable.Range(0, 5)
            .Select(_ =>
            {
                var e = (MerchantPotionEntry)RuntimeHelpers.GetUninitializedObject(typeof(MerchantPotionEntry));
                AccessTools.Field(typeof(MerchantEntry), "_player").SetValue(e, player);
                AccessTools.Property(typeof(MerchantPotionEntry), "Model").SetValue(e, ModelDb.Potion<FlexPotion>().ToMutable());
                return e;
            })
            .ToList();
        var inv = new MerchantInventory(player, [], [], [], potions, null, []);
        inv.Setup();
        leo.InitFreeEntriesForInventory(inv);
        var freeEntries = inv.AllEntries.Where(e => leo.ModifyMerchantPrice(player, e, 100m) == 0m).ToList();
        check(freeEntries.Count == 3, "Leo makes 3 random shop entries free");
        var bought = freeEntries[0];
        await leo.AfterItemPurchased(player, bought, 0);
        check(leo.ModifyMerchantPrice(player, bought, 100m) == 100m,
            "Leo consumes the free slot on purchase so restocked items are not free");
    }

    private static void CheckZodiacTreasure(Action<bool, string> check)
    {
        var run = NewRun(2);
        var bag = run.SharedRelicGrabBag;
        bag.Populate(run.Players[0], run.Rng.UpFront);

        check(!ZodiacTreasureScope.Begin(run, bag, rollOverride: 0.50f),
            "Treasure chest zodiac override does not trigger above 5%");

        bool active = ZodiacTreasureScope.Begin(run, bag, rollOverride: 0.01f);
        var r1 = bag.PullFromFront(RelicRarity.Common, run);
        var r2 = bag.PullFromFront(RelicRarity.Uncommon, run);
        ZodiacTreasureScope.End();
        check(active && r1 is ZodiacRelic && r2 is ZodiacRelic && r1.Id != r2.Id,
            "Triggered zodiac treasure chest fills all slots with distinct available Zodiac relics");

        // Remove all but one zodiac relic to verify normal fallback fills remaining slots.
        var remainingZodiacs = ModelDb.RelicPool<SharedRelicPool>().AllRelics
            .OfType<ZodiacRelic>()
            .Where(r => bag.Contains(r))
            .ToList();
        for (int i = 1; i < remainingZodiacs.Count; i++)
            bag.Remove(remainingZodiacs[i]);

        bool partialActive = ZodiacTreasureScope.Begin(run, bag, rollOverride: 0.01f);
        var p1 = bag.PullFromFront(RelicRarity.Common, run);
        var p2 = bag.PullFromFront(RelicRarity.Common, run);
        ZodiacTreasureScope.End();
        check(partialActive && p1 is ZodiacRelic && p2 is not null && p2 is not ZodiacRelic,
            "Zodiac treasure chest falls back to normal relics when zodiac relics run out");
    }
}
