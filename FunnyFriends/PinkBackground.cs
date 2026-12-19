using Godot;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace FunnyFriends;

[HarmonyPatch(typeof(NCombatRoom), nameof(NCombatRoom.SetUpBackground))]
internal static class PinkBackgroundPatch
{
    internal static (float Scale, Vector2 Offset) Fit(Vector2 viewport)
    {
        float scale = Math.Min(viewport.X / 1920f, viewport.Y / 1080f);
        return (scale, (viewport - new Vector2(1920, 1080) * scale) / 2);
    }

    private static void Postfix(NCombatRoom __instance)
    {
        if (TestMode.IsOn || __instance.Background is not { } background
            || background.GetNodeOrNull<Node2D>("StageCanvas") is not { } canvas) return;
        // The vanilla BgContainer is centered, not top-left. The stage is top-level so camera,
        // parent origin and parent scale cannot magnify/offset the screen-space composition.
        var viewport = background.GetViewport();
        void Resize()
        {
            if (!GodotObject.IsInstanceValid(background) || !GodotObject.IsInstanceValid(canvas)) return;
            Vector2 size = viewport.GetVisibleRect().Size;
            var fit = Fit(size);
            background.Position = Vector2.Zero;
            background.Size = size;
            canvas.Scale = Vector2.One * fit.Scale;
            canvas.Position = fit.Offset;
        }
        Resize();
        viewport.SizeChanged += Resize;
        background.TreeExiting += () => viewport.SizeChanged -= Resize;
    }
}
