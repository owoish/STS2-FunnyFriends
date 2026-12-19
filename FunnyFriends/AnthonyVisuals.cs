using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Relics;

namespace FunnyFriends;

internal static class AnthonyVisuals
{
    private const string ShaderPath = "res://FunnyFriends/shaders/anthony_shimmer.gdshader";
    private static readonly Color SpiritColor = new(0.25f, 1.0f, 0.42f);
    private static readonly Color DivineColor = new(1.0f, 0.72f, 0.18f);
    private static readonly Color CurseColor = new(0.67f, 0.28f, 1.0f);
    private static readonly ConditionalWeakTable<NCard, ColorRect> CardLayers = new();
    private static readonly ConditionalWeakTable<NRelic, TextureRect> RelicLayers = new();
    private static Shader? _cachedShader;

    private static ShaderMaterial? CreateMaterial(Color tint, bool maskToIcon)
    {
        if (_cachedShader == null || !GodotObject.IsInstanceValid(_cachedShader))
            _cachedShader = ResourceLoader.Load<Shader>(ShaderPath);
        if (_cachedShader is null) return null;

        var material = new ShaderMaterial { Shader = _cachedShader };
        material.SetShaderParameter("tint", tint);
        material.SetShaderParameter("mask_to_icon", maskToIcon);
        // This phase belongs to the local UI and never consumes the game's RNG.
        material.SetShaderParameter("phase", Random.Shared.NextSingle() * 128f);
        return material;
    }

    [HarmonyPatch(typeof(NCard), "UpdatePortrait")]
    private static class CardPortraitPatch
    {
        private static void Postfix(NCard __instance)
        {
            if (__instance.Model is AnthonyCurse || CardLayers.TryGetValue(__instance, out _))
                Callable.From(() => RefreshCard(__instance)).CallDeferred();
        }
    }

    private static void RefreshCard(NCard card)
    {
        if (!GodotObject.IsInstanceValid(card) || !card.IsInsideTree()) return;
        CardLayers.TryGetValue(card, out var layer);
        bool visible = card.Model is AnthonyCurse && card.Visibility == ModelVisibility.Visible;
        if (layer is not null)
        {
            if (GodotObject.IsInstanceValid(layer))
            {
                layer.Visible = visible;
                return;
            }
            CardLayers.Remove(card);
        }

        if (!visible || card.GetNodeOrNull<TextureRect>("%Portrait") is not { } portrait
            || CreateMaterial(CurseColor, false) is not { } material) return;

        layer = new ColorRect { Material = material, MouseFilter = Control.MouseFilterEnum.Ignore };
        portrait.AddChild(layer);
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        CardLayers.Add(card, layer);
    }

    [HarmonyPatch(typeof(NRelic), "Reload")]
    private static class RelicIconPatch
    {
        private static void Postfix(NRelic __instance, RelicModel? ____model)
        {
            if (____model is SpiritAnthony or DivineAnthony || RelicLayers.TryGetValue(__instance, out _))
                Callable.From(() => RefreshRelic(__instance)).CallDeferred();
        }
    }

    private static void RefreshRelic(NRelic relic)
    {
        if (!GodotObject.IsInstanceValid(relic) || !relic.IsInsideTree() || !relic.IsNodeReady()) return;

        Color? tint = relic.Model switch
        {
            SpiritAnthony when !relic.Model.IsWax => SpiritColor,
            DivineAnthony when !relic.Model.IsWax => DivineColor,
            _ => null,
        };
        RelicLayers.TryGetValue(relic, out var layer);
        if (tint is null || relic.Icon.Texture is null)
        {
            if (layer is not null) layer.Hide();
            return;
        }

        if (layer is null)
        {
            if (CreateMaterial(tint.Value, true) is not { } material) return;
            layer = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                Material = material,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            relic.Icon.AddChild(layer);
            layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            RelicLayers.Add(relic, layer);
        }

        ((ShaderMaterial)layer.Material).SetShaderParameter("tint", tint.Value);
        layer.Texture = relic.Icon.Texture;
        layer.StretchMode = relic.Icon.StretchMode;
        layer.Show();
    }
}
