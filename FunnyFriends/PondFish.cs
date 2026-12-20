using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.TestSupport;

namespace FunnyFriends;

public sealed class PondFish : FriendRelic
{
    private static readonly FieldInfo CharacterField =
        AccessTools.Field(typeof(Player), "<Character>k__BackingField")
        ?? throw new MissingFieldException(typeof(Player).FullName, "<Character>k__BackingField");

    private static readonly PropertyInfo RefinementUpgradesProp =
        AccessTools.Property(typeof(TouchOfOrobas), "RefinementUpgrades")
        ?? throw new MissingMemberException(typeof(TouchOfOrobas).FullName, "RefinementUpgrades");

    private static readonly FieldInfo GrabBagDequesField =
        AccessTools.Field(typeof(RelicGrabBag), "_deques")
        ?? throw new MissingFieldException(typeof(RelicGrabBag).FullName, "_deques");

    private static readonly FieldInfo GrabBagOriginalRelicsField =
        AccessTools.Field(typeof(RelicGrabBag), "_originalRelics")
        ?? throw new MissingFieldException(typeof(RelicGrabBag).FullName, "_originalRelics");

    private static readonly FieldInfo MpCharacterIconField = AccessTools.Field(typeof(NMultiplayerPlayerState), "_characterIcon");
    private static readonly FieldInfo MpCharacterOutlineField = AccessTools.Field(typeof(NMultiplayerPlayerState), "_characterOutline");
    private static readonly FieldInfo MpEnergyImageField = AccessTools.Field(typeof(NMultiplayerPlayerState), "_energyImage");
    private static readonly FieldInfo MpCardImageField = AccessTools.Field(typeof(NMultiplayerPlayerState), "_cardImage");

    private static readonly (CardRarity Rarity, CardType Type)[] CompensationBuckets =
    [
        (CardRarity.Common, CardType.Attack),
        (CardRarity.Common, CardType.Skill),
        (CardRarity.Uncommon, CardType.Attack),
        (CardRarity.Uncommon, CardType.Skill),
        (CardRarity.Uncommon, CardType.Power),
        (CardRarity.Rare, CardType.Attack),
        (CardRarity.Rare, CardType.Skill),
        (CardRarity.Rare, CardType.Power)
    ];

    protected override string Art => "pondfish";
    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool HasUponPickupEffect => true;

    public override List<(string, string)> Localization => new RelicLoc(
        "池鱼",
        "拾起后，将你变为[gold]亡灵契约师[/gold]；初始遗物变为[gold]亡灵契约师[/gold]的初始遗物（若已经过[gold]欧罗巴斯之触[/gold]升级，则变为升级版）；你的打击与防御变为亡灵契约师的打击与防御，其余本角色卡牌变化为亡灵契约师卡池中同索引的牌（超出索引则变为[gold]出击[/gold]），并保留最多[blue]1[/blue]层升级与附魔；再将[blue]1[/blue]张已升级的[gold]护卫[/gold]与[blue]1[/blue]张已升级的[gold]出击[/gold]加入你的[gold]牌组[/gold]。\n作为补偿，获得[blue]2[/blue]次删牌奖励与[blue]8[/blue]份亡灵契约师分类型卡牌奖励。",
        "既然来了，就一起玩亡灵契约师吧。");

    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
    [
        ModelDb.Relic<BoundPhylactery>().HoverTip,
        ModelDb.Relic<PhylacteryUnbound>().HoverTip,
        HoverTipFactory.FromCard<Bodyguard>(true),
        HoverTipFactory.FromCard<Unleash>(true)
    ];

    public override async Task AfterObtained()
    {
        var owner = Owner;
        var oldCharacter = owner.Character;
        var necro = ModelDb.Character<Necrobinder>();

        // 1. Switch character identity and orb slots deterministically on every peer.
        if (oldCharacter is not Necrobinder)
        {
            CharacterField.SetValue(owner, necro);
            if (owner.BaseOrbSlotCount != necro.BaseOrbSlotCount)
                owner.BaseOrbSlotCount = necro.BaseOrbSlotCount;
            SwapCharacterRelicsInGrabBag(owner, oldCharacter, necro);
            RefreshCharacterUi(owner, necro);
        }

        // 2. Replace starter relic (or Touch of Orobas upgraded starter relic).
        await ReplaceStarterRelic(owner);

        // 3. Transform all old-character cards by index into NecrobinderCardPool (overflow -> Unleash).
        if (oldCharacter is not Necrobinder)
            await TransformCharacterCards(owner, oldCharacter, necro);

        // 4. Add an upgraded Bodyguard and an upgraded Unleash to deck via standard pipeline.
        var bodyguard = owner.RunState.CreateCard<Bodyguard>(owner);
        bodyguard.UpgradeInternal();
        var unleash = owner.RunState.CreateCard<Unleash>(owner);
        unleash.UpgradeInternal();
        CardAddPreview.Show(await CardPileCmd.Add([bodyguard, unleash], PileType.Deck), 2f);

        // 5. Offer compensation rewards: 2 card removals + 8 (Rarity, Type) 3-choice card rewards.
        var rewards = BuildCompensationRewards(owner, necro);
        if (TestMode.IsOff)
            await RewardsCmd.OfferCustom(owner, rewards);
    }

    public List<Reward> BuildCompensationRewards(Player owner, CharacterModel necro)
    {
        List<Reward> rewards =
        [
            new CardRemovalReward(owner),
            new CardRemovalReward(owner)
        ];

        for (int i = 0; i < CompensationBuckets.Length; i++)
        {
            var (rarity, type) = CompensationBuckets[i];
            var options = new CardCreationOptions(
                    [necro.CardPool],
                    CardCreationSource.Other,
                    CardRarityOddsType.Uniform,
                    card => card.Rarity == rarity && card.Type == type)
                .WithRngOverride(new Rng(owner, Id, (ulong)owner.RunState.TotalFloor * 100UL + (ulong)(i + 10)));
            rewards.Add(new CardReward(options, 3, owner));
        }

        return rewards;
    }

    private static async Task ReplaceStarterRelic(Player owner)
    {
        var upgradedIds = ((Dictionary<ModelId, RelicModel>)RefinementUpgradesProp.GetValue(null)!)
            .Values.Select(r => r.Id).ToHashSet();

        var starter = owner.Relics.FirstOrDefault(r => upgradedIds.Contains(r.Id) || r.Rarity == RelicRarity.Starter);
        if (starter == null)
            return;

        bool isUpgraded = upgradedIds.Contains(starter.Id);
        if (isUpgraded && starter is PhylacteryUnbound)
            return;
        if (!isUpgraded && starter is BoundPhylactery)
            return;

        RelicModel replacement = isUpgraded
            ? ModelDb.Relic<PhylacteryUnbound>().ToMutable()
            : ModelDb.Relic<BoundPhylactery>().ToMutable();
        await RelicCmd.Replace(starter, replacement);
    }

    private static async Task TransformCharacterCards(Player owner, CharacterModel oldCharacter, CharacterModel necro)
    {
        var oldPoolCards = oldCharacter.CardPool.AllCards.ToArray();
        var oldIndexById = new Dictionary<ModelId, int>(oldPoolCards.Length);
        for (int i = 0; i < oldPoolCards.Length; i++)
            oldIndexById.TryAdd(oldPoolCards[i].Id, i);

        var necroPoolCards = necro.CardPool.AllCards.ToArray();
        var strikeNecro = ModelDb.Card<StrikeNecrobinder>();
        var defendNecro = ModelDb.Card<DefendNecrobinder>();
        var unleash = ModelDb.Card<Unleash>();

        var transformations = new List<CardTransformation>();
        foreach (var card in owner.Deck.Cards.ToArray())
        {
            if (!oldIndexById.TryGetValue(card.Id, out int idx))
                continue;

            CardModel targetCanonical;
            if (card.Rarity == CardRarity.Basic && card.Tags.Contains(CardTag.Strike))
                targetCanonical = strikeNecro;
            else if (card.Rarity == CardRarity.Basic && card.Tags.Contains(CardTag.Defend))
                targetCanonical = defendNecro;
            else
                targetCanonical = idx < necroPoolCards.Length ? necroPoolCards[idx] : unleash;

            var replacement = owner.RunState.CreateCard(targetCanonical, owner);
            if (card.IsUpgraded && replacement.IsUpgradable)
                replacement.UpgradeInternal();
            if (card.Enchantment is { } enchant)
            {
                var freshEnchant = enchant.CanonicalInstance.ToMutable();
                if (freshEnchant.CanEnchant(replacement))
                    CardCmd.Enchant(freshEnchant, replacement, enchant.Amount);
            }
            transformations.Add(new CardTransformation(card, replacement));
        }

        if (transformations.Count > 0)
            await CardCmd.Transform(transformations, null, CardPreviewStyle.GridLayout);
    }

    private void SwapCharacterRelicsInGrabBag(Player owner, CharacterModel oldCharacter, CharacterModel necro)
    {
        var grabBag = owner.RelicGrabBag;
        if (grabBag == null || !grabBag.IsPopulated)
            return;

        if (GrabBagDequesField.GetValue(grabBag) is not Dictionary<RelicRarity, List<RelicModel>> deques)
            return;

        var oldPoolIds = oldCharacter.RelicPool.AllRelics.Select(r => r.Id).ToHashSet();
        var ownedIds = owner.Relics.Select(r => r.Id).ToHashSet();
        var rng = new Rng(owner, Id, (ulong)owner.RunState.TotalFloor * 100UL + 1UL);

        foreach (var list in deques.Values)
            list.RemoveAll(r => oldPoolIds.Contains(r.Id));

        var touchedRarities = new HashSet<RelicRarity>();
        foreach (var relic in necro.RelicPool.AllRelics.OrderBy(r => r.Id.ToString(), StringComparer.Ordinal))
        {
            if (ownedIds.Contains(relic.Id))
                continue;
            if (!deques.TryGetValue(relic.Rarity, out var list))
                continue;
            if (list.Any(existing => existing.Id == relic.Id))
                continue;

            list.Add(relic);
            touchedRarities.Add(relic.Rarity);
        }

        foreach (var rarity in touchedRarities.OrderBy(r => (int)r))
            deques[rarity].UnstableShuffle(rng);

        if (GrabBagOriginalRelicsField.GetValue(grabBag) is List<RelicModel> originals)
        {
            originals.RemoveAll(r => oldPoolIds.Contains(r.Id));
            foreach (var relic in necro.RelicPool.AllRelics.OrderBy(r => r.Id.ToString(), StringComparer.Ordinal))
            {
                if (!ownedIds.Contains(relic.Id) && deques.ContainsKey(relic.Rarity)
                    && !originals.Any(existing => existing.Id == relic.Id))
                {
                    originals.Add(relic);
                }
            }
        }
    }

    private static void RefreshCharacterUi(Player owner, CharacterModel necro)
    {
        if (TestMode.IsOn)
            return;

        var nRun = NRun.Instance;
        if (nRun == null || !GodotObject.IsInstanceValid(nRun))
            return;

        try
        {
            if (LocalContext.IsMe(owner))
            {
                nRun.GlobalUi.TopBar.Portrait.Initialize(owner);
                nRun.GlobalUi.TopBar.PortraitTip.Initialize(owner.RunState);
            }

            RefreshMultiplayerStates(nRun.GlobalUi.MultiplayerPlayerContainer, owner, necro);
        }
        catch (Exception ex)
        {
            Main.Log.Warn($"PondFish UI refresh skipped: {ex.Message}");
        }
    }

    private static void RefreshMultiplayerStates(Node? container, Player owner, CharacterModel necro)
    {
        if (container == null || !GodotObject.IsInstanceValid(container))
            return;

        foreach (var child in container.GetChildren())
        {
            if (child is NMultiplayerPlayerState state && state.Player == owner)
            {
                if (MpCharacterIconField?.GetValue(state) is TextureRect icon)
                    icon.Texture = necro.IconTexture;
                if (MpCharacterOutlineField?.GetValue(state) is TextureRect outline)
                    outline.Texture = necro.IconOutlineTexture;
                if (MpEnergyImageField?.GetValue(state) is TextureRect energy)
                    energy.Texture = ResourceLoader.Load<Texture2D>(necro.CardPool.EnergyIconPath, null, ResourceLoader.CacheMode.Reuse);
                if (MpCardImageField?.GetValue(state) is NTinyCard tinyCard)
                    tinyCard.Set(necro.CardPool, CardType.Attack, CardRarity.Common);
            }
            else
            {
                RefreshMultiplayerStates(child, owner, necro);
            }
        }
    }
}
