namespace FunnyFriends;

public sealed class PinkIntangiblePower : FriendPower
{
    public override string CustomPackedIconPath => ModelDb.Power<IntangiblePower>().PackedIconPath;
    public override string CustomBigIconPath => CustomPackedIconPath;
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;
    public override List<(string, string)> Localization => new PowerLoc(
        "无实体",
        "当[gold]Pink[/gold]存在时，所有受到的伤害和失去的生命值均降为[blue]1[/blue]，受到的负面效果减半（向上取整）。",
        "当[gold]Pink[/gold]存在时，所有受到的伤害和失去的生命值均降为[blue]1[/blue]，受到的负面效果减半（向上取整）。");

    private bool IsPinkAlive => Owner.CombatState?.Enemies.Any(c => c.Monster is Pink && c.IsAlive) == true;

    public override decimal ModifyDamageCap(Creature? target, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => target == Owner && IsPinkAlive ? 1m : decimal.MaxValue;

    public override decimal ModifyHpLostAfterOsty(Creature target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, DamagePreviewTiming timing)
        => CombatManager.Instance.IsInProgress && target == Owner && IsPinkAlive && amount >= 1m ? 1m : amount;

    public override bool TryModifyPowerAmountReceived(PowerModel canonicalPower, Creature target, decimal amount, Creature? applier, out decimal modifiedAmount)
    {
        modifiedAmount = amount;
        if (target != Owner || !IsPinkAlive || amount == 0m) return false;
        if (canonicalPower.GetTypeForAmount(amount) != PowerType.Debuff || !canonicalPower.IsVisible) return false;
        modifiedAmount = amount > 0m ? Math.Ceiling(amount / 2m) : -Math.Ceiling(-amount / 2m);
        return modifiedAmount != amount;
    }

    public override Task AfterModifyingPowerAmountReceived(PowerModel power)
    {
        Flash();
        return Task.CompletedTask;
    }

    public override Task AfterModifyingDamageAmount(CardModel? cardSource)
    {
        Flash();
        return Task.CompletedTask;
    }

    public override Task AfterModifyingHpLostAfterOsty()
    {
        Flash();
        return Task.CompletedTask;
    }
}

public sealed class PinkStasisPower : FriendPower
{
    private readonly List<CardModel> _stasisedCards = [];
    private bool _returned;

    public override string CustomPackedIconPath => "res://FunnyFriends/pink/pink_idle_00.png";
    public override string CustomBigIconPath => CustomPackedIconPath;
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override List<(string, string)> Localization => new PowerLoc(
        "凝滞",
        "这些牌暂时被移出你的牌库。在你击杀这只怪物后会归还这些牌（到手牌）。",
        "这些牌暂时被移出你的牌库。在你击杀这只怪物后会归还这些牌（到手牌）。");

    public IReadOnlyList<CardModel> StasisedCards => _stasisedCards;

    public bool HasCardsFor(Player player) => _stasisedCards.Any(c => c.Owner == player);

    protected override IEnumerable<IHoverTip> ExtraHoverTips => _stasisedCards.Select(c => (IHoverTip)new StasisCardHoverTip(c));

    public async Task StasisCards(IReadOnlyList<CardModel> cards)
    {
        foreach (var card in cards)
        {
            if (card.Pile == null || !card.Pile.IsCombatPile) continue;
            await CardPileCmd.RemoveFromCombat(card);
            _stasisedCards.Add(card);
        }
        if (_stasisedCards.Count > 0 && Amount != _stasisedCards.Count)
        {
            SetAmount(_stasisedCards.Count);
            InvokeDisplayAmountChanged();
        }
    }

    public override async Task AfterDeath(PlayerChoiceContext context, Creature creature, CardModel? source, bool wasRemovalPrevented, float deathAnimLength)
    {
        if (creature != Owner || wasRemovalPrevented || _returned) return;
        _returned = true;
        var cards = _stasisedCards.ToArray();
        _stasisedCards.Clear();
        foreach (var card in cards)
        {
            if (!card.Owner.Creature.IsAlive || CombatManager.Instance.IsEnding) continue;
            card.HasBeenRemovedFromState = false;
            await CardPileCmd.Add([card], PileType.Hand.GetPile(card.Owner), CardPilePosition.Bottom, null, skipVisuals: false, isChangingOwners: true);
        }
    }
}

internal sealed class StasisCardHoverTip(CardModel card) : CardHoverTip(card), IHoverTip
{
    bool IHoverTip.IsInstanced => true;
}
