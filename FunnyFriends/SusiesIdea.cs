using System.Diagnostics;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;

namespace FunnyFriends;

[Pool(typeof(FoolCardPool))]
public sealed class SusiesIdea() : CustomCardModel(2, CardType.Attack, CardRarity.Rare, TargetType.AnyAlly)
{
    internal const int BaseMaxDamage = 80;
    internal const int UpgradedBonusDamage = 20;

    internal static Func<SusiesIdea, Creature, SusiesIdeaPhysics.ThrowPlan>? TestAimOverride { get; set; }

    internal Creature? ThrownAlly { get; private set; }
    internal bool SuppressAimConsume { get; private set; }
    private ICombatState? ActiveCombatState => CombatState ?? Owner.Creature.CombatState;

    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/susies_idea.tres";
    protected override HashSet<CardTag> CanonicalTags => [CardTag.Shoot];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(BaseMaxDamage, ValueProp.Move | ValueProp.FromArrow)];
    public override List<(string, string)> Localization => new CardLoc(
        "Susie's Idea",
        "造成...{Damage:diff()}点伤害。\n为什么不呢？"
    );

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(UpgradedBonusDamage);

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        Creature? ally = play.Target;
        if (ally == null || !ally.IsAlive || ActiveCombatState == null) return;

        var room = NCombatRoom.Instance;
        var tree = room?.GetTree();
        bool hasVisualRoom = !TestMode.IsOn && room != null && tree != null && GodotObject.IsInstanceValid(room);

        // Stage A in front of all players and B on A's shoulder on EVERY peer so multiplayer visuals match.
        using var stage = hasVisualRoom ? StageActorsAndMarkers(room!, ally) : null;

        var sync = RunManager.Instance?.PlayerChoiceSynchronizer;
        bool useSync = sync != null && !RunManager.Instance!.IsSingleplayerOrFakeMultiplayer;
        uint choiceId = useSync ? sync!.ReserveChoiceId(Owner) : 0;

        // Intentionally do NOT call context.SignalPlayerChoiceBegun / SignalPlayerChoiceEnded:
        // keeping the active PlayCardAction unpaused blocks ActionExecutor on every peer so no other
        // player's queued actions can execute or mutate enemy/ally state during aiming and throwing.
        SusiesIdeaPhysics.ThrowPlan plan;
        if (!useSync || LocalContext.IsMe(Owner))
        {
            bool synced = false;
            try
            {
                plan = await ExecuteLocalAimAsync(ally, play.IsAutoPlay, stage);
                if (useSync)
                {
                    sync!.SyncLocalChoice(Owner, choiceId, PlayerChoiceResult.FromIndexes(SusiesIdeaPhysics.Encode(plan)));
                    synced = true;
                }
            }
            finally
            {
                if (useSync && !synced)
                {
                    var fallback = new SusiesIdeaPhysics.ThrowPlan(-0.45f, 0.70f, []);
                    sync!.SyncLocalChoice(Owner, choiceId, PlayerChoiceResult.FromIndexes(SusiesIdeaPhysics.Encode(fallback)));
                }
            }
        }
        else
        {
            var waitTask = sync!.WaitForRemoteChoice(Owner, choiceId);
            if (stage != null)
                await AnimateRemoteWaitingAsync(stage, waitTask);
            var remote = await waitTask;
            plan = SusiesIdeaPhysics.Decode(remote.AsIndexes());
        }

        await PlayThrowAndApplyDamageAsync(context, play, ally, plan, stage);
    }

    private async Task<SusiesIdeaPhysics.ThrowPlan> ExecuteLocalAimAsync(Creature ally, bool isAutoPlay, ThrowStage? stage)
    {
        if (TestAimOverride != null)
            return TestAimOverride(this, ally);

        int maxBaseDamage = Math.Max(0, (int)Math.Round(DynamicVars.Damage.BaseValue));
        if (stage == null || !GodotObject.IsInstanceValid(stage.Room))
            return BuildAutoThrowPlan(ally, maxBaseDamage);

        if (isAutoPlay)
            return BuildAutoThrowPlanFromGeometry(stage.Origin, stage.ViewportSize, stage.Hitboxes, maxBaseDamage);

        var (angleRad, power01) = await RunAimOverlayAsync(stage);
        return SusiesIdeaPhysics.EvaluateThrow(
            stage.Origin.X,
            stage.Origin.Y,
            angleRad,
            power01,
            stage.Hitboxes,
            stage.ViewportSize.X,
            stage.ViewportSize.Y,
            maxBaseDamage);
    }

    private SusiesIdeaPhysics.ThrowPlan BuildAutoThrowPlan(Creature ally, int maxBaseDamage)
    {
        // Never advance shared RunState.Rng inside a local-only branch (would desync remote peers).
        var enemies = ActiveCombatState?.Enemies;
        if (enemies == null) return new SusiesIdeaPhysics.ThrowPlan(-0.45f, 0.65f, []);
        var hits = new List<SusiesIdeaPhysics.ThrowHit>();
        for (int i = 0; i < enemies.Count; i++)
        {
            if (!enemies[i].IsAlive) continue;
            int dmg = (int)MathF.Round(maxBaseDamage * 0.65f);
            hits.Add(new SusiesIdeaPhysics.ThrowHit(i, Math.Clamp(dmg, 0, maxBaseDamage), 350));
            break;
        }
        return new SusiesIdeaPhysics.ThrowPlan(-0.45f, 0.65f, hits);
    }

    private SusiesIdeaPhysics.ThrowPlan BuildAutoThrowPlanFromGeometry(
        Vector2 origin,
        Vector2 viewportSize,
        IReadOnlyList<SusiesIdeaPhysics.EnemyHitbox> hitboxes,
        int maxBaseDamage)
    {
        // Deterministic auto-play aim (never touches RunState.Rng).
        const float angle = -0.52f;
        const float power = 0.72f;
        return SusiesIdeaPhysics.EvaluateThrow(origin.X, origin.Y, angle, power, hitboxes, viewportSize.X, viewportSize.Y, maxBaseDamage);
    }

    private ThrowStage StageActorsAndMarkers(NCombatRoom room, Creature ally)
    {
        Vector2 viewportSize = room.GetViewportRect().Size;
        if (viewportSize.X <= 1f || viewportSize.Y <= 1f)
            viewportSize = new Vector2(1920f, 1080f);

        // 1. Resolve canonical vanilla enemy hitboxes (immune to skin mods; visuals remain untouched).
        var hitboxes = new List<SusiesIdeaPhysics.EnemyHitbox>();
        float minEnemyLeft = viewportSize.X * 0.65f;
        var enemies = ActiveCombatState?.Enemies;
        if (enemies != null)
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                var enemy = enemies[i];
                if (!enemy.IsAlive) continue;
                var enemyNode = room.GetCreatureNode(enemy);
                if (enemyNode == null || !GodotObject.IsInstanceValid(enemyNode)) continue;
                var box = SusiesIdeaPhysics.ResolveCanonicalEnemyHitbox(i, enemy, enemyNode.GlobalPosition.X, enemyNode.GlobalPosition.Y, enemyNode.Scale.X, enemyNode.Scale.Y);
                hitboxes.Add(box);
                minEnemyLeft = MathF.Min(minEnemyLeft, box.Left);
            }
        }

        // 2. Find front-most player X so attacker A stands in front of all players on every peer.
        var ownerNode = room.GetCreatureNode(Owner.Creature);
        var allyNode = room.GetCreatureNode(ally);
        float frontX = ownerNode != null && GodotObject.IsInstanceValid(ownerNode) ? ownerNode.GlobalPosition.X : viewportSize.X * 0.25f;
        float stageY = ownerNode != null && GodotObject.IsInstanceValid(ownerNode) ? ownerNode.GlobalPosition.Y : viewportSize.Y * 0.72f;

        foreach (var p in Owner.RunState.Players)
        {
            if (!p.Creature.IsAlive) continue;
            var pNode = room.GetCreatureNode(p.Creature);
            if (pNode != null && GodotObject.IsInstanceValid(pNode))
                frontX = MathF.Max(frontX, pNode.GlobalPosition.X);
        }
        frontX = MathF.Min(frontX + 54f, MathF.Max(viewportSize.X * 0.20f, minEnemyLeft - 145f));

        // Canonical shoulder height above A's feet (independent of skin mods).
        float ownerScaleY = ownerNode != null && GodotObject.IsInstanceValid(ownerNode) ? MathF.Max(0.5f, MathF.Abs(ownerNode.Scale.Y)) : 1f;
        Vector2 shoulderOrigin = new(frontX + 6f, stageY - 122f * ownerScaleY);

        var ownerVisuals = ownerNode?.Visuals;
        var allyVisuals = allyNode?.Visuals;
        bool hasOwnerVis = ownerVisuals != null && GodotObject.IsInstanceValid(ownerVisuals);
        bool hasAllyVis = allyVisuals != null && GodotObject.IsInstanceValid(allyVisuals);

        Vector2 savedOwnerPos = hasOwnerVis ? ownerVisuals!.Position : Vector2.Zero;
        int savedOwnerZ = hasOwnerVis ? ownerVisuals!.ZIndex : 0;
        Vector2 savedAllyPos = hasAllyVis ? allyVisuals!.Position : Vector2.Zero;
        float savedAllyRot = hasAllyVis ? allyVisuals!.Rotation : 0f;
        int savedAllyZ = hasAllyVis ? allyVisuals!.ZIndex : 0;

        // Compute visual offset so moving ownerVisuals places A's feet at (frontX, stageY),
        // and moving allyVisuals places B's torso right onto A's shoulder.
        Vector2 ownerVisualOffset = hasOwnerVis && ownerNode != null ? ownerVisuals!.GlobalPosition - ownerNode.GlobalPosition : Vector2.Zero;
        float allyScaleY = allyNode != null && GodotObject.IsInstanceValid(allyNode) ? MathF.Max(0.5f, MathF.Abs(allyNode.Scale.Y)) : 1f;
        Vector2 allyVisualOffsetFromCenter = hasAllyVis && allyNode != null
            ? allyVisuals!.GlobalPosition - (allyNode.GlobalPosition + new Vector2(0f, -68f * allyScaleY))
            : Vector2.Zero;

        if (hasOwnerVis)
        {
            ownerVisuals!.ZIndex = 90;
            ownerVisuals.GlobalPosition = new Vector2(frontX, stageY) + ownerVisualOffset;
        }
        if (hasAllyVis)
        {
            allyVisuals!.ZIndex = 95;
            allyVisuals.GlobalPosition = shoulderOrigin + allyVisualOffsetFromCenter;
        }
        SusiesIdeaSounds.Play(SusiesIdeaSounds.Grab);

        // 3. Spawn persistent enemy center target markers visible to all peers during aiming & throw.
        var markerRoot = new Node2D { Name = "SusiesIdeaCenterMarkers", ZIndex = 98 };
        var markers = new List<EnemyCenterMarker>(hitboxes.Count);
        foreach (var box in hitboxes)
        {
            var marker = CreateEnemyCenterMarker(new Vector2(box.CenterX, box.CenterY));
            markerRoot.AddChild(marker.Root);
            markers.Add(marker);
        }
        room.AddChild(markerRoot);

        return new ThrowStage(
            room,
            room.GetTree()!,
            shoulderOrigin,
            viewportSize,
            hitboxes,
            ownerVisuals,
            savedOwnerPos,
            savedOwnerZ,
            allyVisuals,
            savedAllyPos,
            savedAllyRot,
            savedAllyZ,
            allyVisualOffsetFromCenter,
            markerRoot,
            markers);
    }

    private static async Task AnimateRemoteWaitingAsync(ThrowStage stage, Task waitTask)
    {
        var sw = Stopwatch.StartNew();
        while (!waitTask.IsCompleted && GodotObject.IsInstanceValid(stage.Room))
        {
            float elapsed = (float)sw.Elapsed.TotalSeconds;
            float idleAngle = Mathf.Lerp(-0.65f, -0.20f, SusiesIdeaPhysics.PingPong01(elapsed * 0.9f));
            stage.SetAllyShoulderPose(idleAngle);
            stage.UpdateCenterMarkers(elapsed, null);
            await stage.Room.ToSignal(stage.Tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    private static async Task<(float AngleRad, float Power01)> RunAimOverlayAsync(ThrowStage stage)
    {
        var room = stage.Room;
        var tree = stage.Tree;
        var origin = stage.Origin;
        var viewportSize = stage.ViewportSize;

        // Build trajectory-preview aiming overlay using built-in Godot nodes (no arrow, live parabola preview).
        var overlay = new Control
        {
            Name = "SusiesIdeaAimOverlay",
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 100
        };
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        // Retro prompt box at bottom-center
        float boxW = MathF.Min(680f, viewportSize.X * 0.6f);
        float boxH = 74f;
        var promptBorder = new ColorRect
        {
            Color = Colors.White,
            Position = new Vector2((viewportSize.X - boxW) * 0.5f, viewportSize.Y - boxH - 36f),
            Size = new Vector2(boxW, boxH),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var promptBg = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 0.92f),
            Position = new Vector2(4f, 4f),
            Size = new Vector2(boxW - 8f, boxH - 8f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var promptLabel = new Label
        {
            Text = "* Susie's Idea — 按 [C] 锁定投掷角度",
            Position = new Vector2(16f, 0f),
            Size = new Vector2(boxW - 32f, boxH - 8f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        promptLabel.AddThemeFontSizeOverride("font_size", 26);
        promptLabel.AddThemeColorOverride("font_color", Colors.White);
        promptBg.AddChild(promptLabel);
        promptBorder.AddChild(promptBg);
        overlay.AddChild(promptBorder);

        // Vertical power gauge next to A (shown during Phase 2)
        float gaugeW = 22f;
        float gaugeH = 160f;
        var gaugeFrame = new ColorRect
        {
            Color = new Color(0.55f, 0.05f, 0.05f, 0.95f),
            Position = new Vector2(MathF.Max(20f, origin.X - 110f), origin.Y - gaugeH * 0.35f),
            Size = new Vector2(gaugeW, gaugeH),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var gaugeBg = new ColorRect
        {
            Color = new Color(0.08f, 0.02f, 0.02f, 0.95f),
            Position = new Vector2(3f, 3f),
            Size = new Vector2(gaugeW - 6f, gaugeH - 6f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var gaugeFill = new ColorRect
        {
            Color = new Color(1f, 0.9f, 0.2f, 1f),
            Position = new Vector2(3f, gaugeH - 3f),
            Size = new Vector2(gaugeW - 6f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        gaugeFrame.AddChild(gaugeBg);
        gaugeFrame.AddChild(gaugeFill);
        overlay.AddChild(gaugeFrame);

        // Parabolic trajectory preview curve (smooth dashed line + glowing trajectory dots)
        var curveRoot = new Node2D();
        var curveOutline = new Line2D
        {
            Width = 9f,
            DefaultColor = new Color(0f, 0f, 0f, 0.55f),
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round
        };
        var curveLine = new Line2D
        {
            Width = 4f,
            DefaultColor = new Color(1f, 1f, 1f, 0.85f),
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round
        };
        curveRoot.AddChild(curveOutline);
        curveRoot.AddChild(curveLine);

        const int dotCount = 24;
        var dotOutlines = new Polygon2D[dotCount];
        var dotCores = new Polygon2D[dotCount];
        Vector2[] outerOct = MakeRegularPolygon(8, 7.5f);
        Vector2[] innerOct = MakeRegularPolygon(8, 4.8f);
        for (int i = 0; i < dotCount; i++)
        {
            dotOutlines[i] = new Polygon2D { Polygon = outerOct, Color = new Color(0f, 0f, 0f, 0.75f), Visible = false };
            dotCores[i] = new Polygon2D { Polygon = innerOct, Color = Colors.White, Visible = false };
            curveRoot.AddChild(dotOutlines[i]);
            curveRoot.AddChild(dotCores[i]);
        }
        overlay.AddChild(curveRoot);

        var previewHitMask = new bool[stage.Hitboxes.Count];
        void UpdateTrajectoryPreview(float angleRad, float power01, Color curveColor, bool showFullArc)
        {
            var kin = SusiesIdeaPhysics.ComputeKinematics(origin.X, origin.Y, angleRad, power01, stage.Hitboxes, viewportSize.X);
            float maxPreviewT = showFullArc ? 1.65f : 0.75f;
            float maxX = viewportSize.X + 80f;
            float maxY = viewportSize.Y + 80f;

            var pts = new List<Vector2>(40);
            float actualEndT = 0f;
            for (int step = 0; step <= 48; step++)
            {
                float t = maxPreviewT * step / 48f;
                var (px, py) = kin.PositionAt(t);
                pts.Add(new Vector2(px, py));
                actualEndT = t;
                if (step > 2 && (px > maxX || py > maxY)) break;
            }
            var ptArray = pts.ToArray();
            curveOutline.Points = ptArray;
            curveLine.Points = ptArray;
            curveLine.DefaultColor = new Color(curveColor.R, curveColor.G, curveColor.B, showFullArc ? 0.85f : 0.55f);

            for (int i = 0; i < dotCount; i++)
            {
                float frac = (i + 1f) / (dotCount + 1f);
                float t = actualEndT * frac;
                var (px, py) = kin.PositionAt(t);
                bool visible = px <= maxX && py <= maxY;
                dotOutlines[i].Visible = visible;
                dotCores[i].Visible = visible;
                if (!visible) continue;

                float fade = 1f - frac * 0.45f;
                float scale = Mathf.Lerp(1.1f, 0.65f, frac);
                var p = new Vector2(px, py);
                dotOutlines[i].Position = p;
                dotOutlines[i].Scale = Vector2.One * scale;
                dotOutlines[i].Color = new Color(0f, 0f, 0f, 0.72f * fade);
                dotCores[i].Position = p;
                dotCores[i].Scale = Vector2.One * scale;
                dotCores[i].Color = new Color(curveColor.R, curveColor.G, curveColor.B, fade);
            }

            // Highlight enemy center markers currently intersected by the previewed arc.
            Array.Clear(previewHitMask);
            if (showFullArc && stage.Hitboxes.Count > 0)
            {
                var previewEval = SusiesIdeaPhysics.EvaluateThrow(
                    origin.X, origin.Y, angleRad, power01, stage.Hitboxes, viewportSize.X, viewportSize.Y, 80);
                foreach (var hit in previewEval.Hits)
                {
                    for (int h = 0; h < stage.Hitboxes.Count; h++)
                        if (stage.Hitboxes[h].CombatIndex == hit.CombatIndex)
                            previewHitMask[h] = true;
                }
            }
        }

        room.AddChild(overlay);
        float chosenAngle = -0.45f;
        float chosenPower = 0.70f;

        try
        {
            var sw = Stopwatch.StartNew();
            bool wasKeyDown = Godot.Input.IsKeyPressed(Key.C);

            // Phase 1: Aim angle (first C press) — ally on A's shoulder rotates with angle; preview curve shows arc direction.
            while (GodotObject.IsInstanceValid(overlay) && GodotObject.IsInstanceValid(room))
            {
                float elapsed = (float)sw.Elapsed.TotalSeconds;
                float pingPong = SusiesIdeaPhysics.PingPong01(elapsed * SusiesIdeaPhysics.AngleOscSpeed);
                chosenAngle = Mathf.Lerp(SusiesIdeaPhysics.MinAngleRad, SusiesIdeaPhysics.MaxAngleRad, pingPong);

                stage.SetAllyShoulderPose(chosenAngle);
                UpdateTrajectoryPreview(chosenAngle, 0.72f, new Color(0.92f, 0.96f, 1f, 1f), showFullArc: false);
                stage.UpdateCenterMarkers(elapsed, previewHitMask);

                bool keyDown = Godot.Input.IsKeyPressed(Key.C);
                if (keyDown && !wasKeyDown)
                {
                    wasKeyDown = true;
                    break;
                }
                wasKeyDown = keyDown;
                await room.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }

            // Phase 2: Aim power (second C press) — angle locked, full trajectory preview stretches/shrinks live!
            gaugeFrame.Visible = true;
            promptLabel.Text = "* Susie's Idea — 按 [C] 锁定投掷力度";
            var powerSw = Stopwatch.StartNew();
            while (GodotObject.IsInstanceValid(overlay) && GodotObject.IsInstanceValid(room))
            {
                float elapsed = (float)powerSw.Elapsed.TotalSeconds;
                float pingPong = SusiesIdeaPhysics.PingPong01(elapsed * SusiesIdeaPhysics.PowerOscSpeed);
                chosenPower = Mathf.Lerp(SusiesIdeaPhysics.MinPower, SusiesIdeaPhysics.MaxPower, pingPong);

                Color powerColor = new(1f, Mathf.Lerp(0.95f, 0.35f, chosenPower), Mathf.Lerp(0.45f, 0.15f, chosenPower), 1f);
                stage.SetAllyShoulderPose(chosenAngle);
                UpdateTrajectoryPreview(chosenAngle, chosenPower, powerColor, showFullArc: true);
                stage.UpdateCenterMarkers((float)sw.Elapsed.TotalSeconds, previewHitMask);

                float fillH = (gaugeH - 6f) * chosenPower;
                gaugeFill.Position = new Vector2(3f, gaugeH - 3f - fillH);
                gaugeFill.Size = new Vector2(gaugeW - 6f, fillH);
                gaugeFill.Color = powerColor;

                bool keyDown = Godot.Input.IsKeyPressed(Key.C);
                if (keyDown && !wasKeyDown)
                    break;
                wasKeyDown = keyDown;
                await room.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }
        }
        finally
        {
            if (GodotObject.IsInstanceValid(overlay))
                overlay.QueueFree();
        }

        return (chosenAngle, chosenPower);
    }

    private async Task PlayThrowAndApplyDamageAsync(
        PlayerChoiceContext context,
        CardPlay play,
        Creature ally,
        SusiesIdeaPhysics.ThrowPlan plan,
        ThrowStage? stage)
    {
        if (stage == null || !GodotObject.IsInstanceValid(stage.Room))
        {
            await ApplyHitsImmediatelyAsync(context, play, ally, plan.Hits);
            return;
        }

        var room = stage.Room;
        var tree = stage.Tree;
        var origin = stage.Origin;
        var viewportSize = stage.ViewportSize;
        var physics = SusiesIdeaPhysics.ComputeKinematics(origin.X, origin.Y, plan.AngleRad, plan.Power01, stage.Hitboxes, viewportSize.X);

        stage.SetAllyShoulderPose(plan.AngleRad);
        SusiesIdeaSounds.Play(SusiesIdeaSounds.Throw);

        var vfxRoot = new Node2D { Name = "SusiesIdeaThrowVfx", ZIndex = 100 };
        var trail = new Line2D
        {
            Width = 10f,
            DefaultColor = new Color(1f, 1f, 1f, 0.65f),
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round
        };
        vfxRoot.AddChild(trail);
        room.AddChild(vfxRoot);

        var trailPoints = new Queue<Vector2>();
        var activeFlashes = new List<(Polygon2D Node, float Age)>();

        float lastHitSec = plan.Hits.Count > 0 ? plan.Hits[^1].ImpactTimeMs / 1000f : 0f;
        float maxFlightSec = MathF.Min(1.35f, MathF.Max(0.65f, lastHitSec + 0.30f));
        int nextHitIdx = 0;

        ThrownAlly = ally;
        try
        {
            float simTime = 0f;
            var frameSw = Stopwatch.StartNew();
            while (simTime < maxFlightSec && GodotObject.IsInstanceValid(room) && GodotObject.IsInstanceValid(vfxRoot))
            {
                float dt = MathF.Min(0.05f, (float)frameSw.Elapsed.TotalSeconds);
                frameSw.Restart();
                simTime += dt;

                var (px, py) = physics.PositionAt(simTime);
                var pos = new Vector2(px, py);

                stage.SetAllyFlightPose(pos, plan.AngleRad + simTime * 11.5f);
                stage.UpdateCenterMarkers(simTime, null);

                trailPoints.Enqueue(pos);
                while (trailPoints.Count > 14) trailPoints.Dequeue();
                trail.Points = [.. trailPoints];

                for (int i = activeFlashes.Count - 1; i >= 0; i--)
                {
                    var (flash, age) = activeFlashes[i];
                    age += dt;
                    if (age >= 0.22f || !GodotObject.IsInstanceValid(flash))
                    {
                        if (GodotObject.IsInstanceValid(flash)) flash.QueueFree();
                        activeFlashes.RemoveAt(i);
                    }
                    else
                    {
                        float t = age / 0.22f;
                        flash.Scale = Vector2.One * Mathf.Lerp(0.6f, 2.2f, t);
                        flash.Modulate = new Color(1f, 1f, 1f, 1f - t);
                        activeFlashes[i] = (flash, age);
                    }
                }

                while (nextHitIdx < plan.Hits.Count && simTime * 1000f >= plan.Hits[nextHitIdx].ImpactTimeMs)
                {
                    var hit = plan.Hits[nextHitIdx++];
                    bool hasMoreAliveHits = HasRemainingAliveHits(plan.Hits, nextHitIdx);
                    SusiesIdeaSounds.Play(SusiesIdeaSounds.Hit);
                    var flash = CreateImpactFlash(pos);
                    vfxRoot.AddChild(flash);
                    activeFlashes.Add((flash, 0f));

                    frameSw.Stop();
                    await ApplySingleHitAsync(context, play, room, hit, hasMoreAliveHits);
                    frameSw.Restart();
                }

                if (nextHitIdx >= plan.Hits.Count && (px > viewportSize.X + 140f || py > viewportSize.Y + 140f))
                    break;

                await room.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }

            while (nextHitIdx < plan.Hits.Count)
            {
                var hit = plan.Hits[nextHitIdx++];
                bool hasMoreAliveHits = HasRemainingAliveHits(plan.Hits, nextHitIdx);
                SusiesIdeaSounds.Play(SusiesIdeaSounds.Hit);
                await ApplySingleHitAsync(context, play, room, hit, hasMoreAliveHits);
            }

            // Smoothly return both A and B back to their original combat positions and play landing SFX.
            SusiesIdeaSounds.Play(SusiesIdeaSounds.Land);
            await stage.AnimateReturnAsync();
        }
        finally
        {
            ThrownAlly = null;
            if (GodotObject.IsInstanceValid(vfxRoot))
                vfxRoot.QueueFree();
        }
    }

    private async Task ApplyHitsImmediatelyAsync(
        PlayerChoiceContext context,
        CardPlay play,
        Creature ally,
        IReadOnlyList<SusiesIdeaPhysics.ThrowHit> hits)
    {
        ThrownAlly = ally;
        try
        {
            for (int i = 0; i < hits.Count; i++)
                await ApplySingleHitAsync(context, play, null, hits[i], HasRemainingAliveHits(hits, i + 1));
        }
        finally
        {
            ThrownAlly = null;
            SuppressAimConsume = false;
        }
    }

    private bool HasRemainingAliveHits(IReadOnlyList<SusiesIdeaPhysics.ThrowHit> hits, int startIndex)
    {
        var enemies = ActiveCombatState?.Enemies;
        if (enemies == null) return false;
        for (int i = startIndex; i < hits.Count; i++)
        {
            int idx = hits[i].CombatIndex;
            if (idx >= 0 && idx < enemies.Count && enemies[idx].IsAlive)
                return true;
        }
        return false;
    }

    private async Task ApplySingleHitAsync(
        PlayerChoiceContext context,
        CardPlay play,
        NCombatRoom? room,
        SusiesIdeaPhysics.ThrowHit hit,
        bool hasMoreAliveHits)
    {
        var enemies = ActiveCombatState?.Enemies;
        if (enemies == null || hit.CombatIndex < 0 || hit.CombatIndex >= enemies.Count) return;
        var enemy = enemies[hit.CombatIndex];
        if (!enemy.IsAlive) return;

        if (room != null && GodotObject.IsInstanceValid(room))
            room.GetCreatureNode(enemy)?.AnimShake();

        SuppressAimConsume = hasMoreAliveHits;
        try
        {
            // Counts as an Arrow/Shoot attack (receives AimPower bonus) without consuming any arrows via ArrowCmd.
            await DamageCmd.Attack(hit.BaseDamage)
                .FromCard(this, play)
                .FromArrow()
                .Targeting(enemy)
                .WithNoAttackerAnim()
                .Execute(context);
        }
        finally
        {
            SuppressAimConsume = false;
        }
    }

    private static EnemyCenterMarker CreateEnemyCenterMarker(Vector2 center)
    {
        var root = new Node2D { Position = center };

        // Pulsing rotating crosshair ring (contrast black backing + bright red/gold ring)
        var ringPivot = new Node2D();
        Vector2[] ringPts = MakeClosedRing(16, 22f);
        var ringBg = new Line2D { Points = ringPts, Width = 6f, DefaultColor = new Color(0f, 0f, 0f, 0.7f) };
        var ringFg = new Line2D { Points = ringPts, Width = 3f, DefaultColor = new Color(1f, 0.28f, 0.28f, 0.95f) };
        ringPivot.AddChild(ringBg);
        ringPivot.AddChild(ringFg);

        // 4 crosshair ticks pointing inward
        Vector2[][] ticks =
        [
            [new Vector2(0f, -32f), new Vector2(0f, -13f)],
            [new Vector2(0f, 13f), new Vector2(0f, 32f)],
            [new Vector2(-32f, 0f), new Vector2(-13f, 0f)],
            [new Vector2(13f, 0f), new Vector2(32f, 0f)]
        ];
        var tickLines = new Line2D[4];
        for (int i = 0; i < 4; i++)
        {
            ringPivot.AddChild(new Line2D { Points = ticks[i], Width = 5f, DefaultColor = new Color(0f, 0f, 0f, 0.75f) });
            tickLines[i] = new Line2D { Points = ticks[i], Width = 2.5f, DefaultColor = new Color(1f, 0.28f, 0.28f, 0.95f) };
            ringPivot.AddChild(tickLines[i]);
        }

        // Exact center bullseye diamond
        var coreBg = new Polygon2D { Polygon = MakeRegularPolygon(4, 8.5f), Color = new Color(0f, 0f, 0f, 0.85f) };
        var coreFg = new Polygon2D { Polygon = MakeRegularPolygon(4, 6f), Color = new Color(1f, 0.92f, 0.25f, 1f) };
        var coreWhite = new Polygon2D { Polygon = MakeRegularPolygon(4, 2.5f), Color = Colors.White };

        root.AddChild(ringPivot);
        root.AddChild(coreBg);
        root.AddChild(coreFg);
        root.AddChild(coreWhite);

        return new EnemyCenterMarker(root, ringPivot, ringFg, tickLines, coreFg);
    }

    private static Vector2[] MakeRegularPolygon(int sides, float radius)
    {
        var pts = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = MathF.Tau * i / sides;
            pts[i] = new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
        }
        return pts;
    }

    private static Vector2[] MakeClosedRing(int sides, float radius)
    {
        var pts = new Vector2[sides + 1];
        for (int i = 0; i <= sides; i++)
        {
            float a = MathF.Tau * (i % sides) / sides;
            pts[i] = new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
        }
        return pts;
    }

    private static Polygon2D CreateImpactFlash(Vector2 pos) => new()
    {
        Position = pos,
        Color = new Color(1f, 0.96f, 0.65f, 1f),
        Polygon =
        [
            new Vector2(0f, -26f),
            new Vector2(8f, -8f),
            new Vector2(26f, 0f),
            new Vector2(8f, 8f),
            new Vector2(0f, 26f),
            new Vector2(-8f, 8f),
            new Vector2(-26f, 0f),
            new Vector2(-8f, -8f)
        ]
    };

    private sealed class EnemyCenterMarker(Node2D root, Node2D ringPivot, Line2D ringFg, Line2D[] tickLines, Polygon2D coreFg)
    {
        public Node2D Root { get; } = root;

        public void Update(float timeSec, bool highlighted)
        {
            if (!GodotObject.IsInstanceValid(Root)) return;
            float pulse = 1f + (highlighted ? 0.16f : 0.08f) * MathF.Sin(timeSec * (highlighted ? 10f : 5.5f));
            ringPivot.Scale = Vector2.One * pulse;
            ringPivot.Rotation = timeSec * (highlighted ? 2.2f : 0.9f);
            Color ringColor = highlighted ? new Color(1f, 0.92f, 0.22f, 1f) : new Color(1f, 0.28f, 0.28f, 0.92f);
            ringFg.DefaultColor = ringColor;
            foreach (var tick in tickLines) tick.DefaultColor = ringColor;
            coreFg.Color = highlighted ? new Color(0.55f, 1f, 0.35f, 1f) : new Color(1f, 0.92f, 0.25f, 1f);
        }
    }

    private sealed class ThrowStage(
        NCombatRoom room,
        SceneTree tree,
        Vector2 origin,
        Vector2 viewportSize,
        List<SusiesIdeaPhysics.EnemyHitbox> hitboxes,
        NCreatureVisuals? ownerVisuals,
        Vector2 savedOwnerPos,
        int savedOwnerZ,
        NCreatureVisuals? allyVisuals,
        Vector2 savedAllyPos,
        float savedAllyRot,
        int savedAllyZ,
        Vector2 allyVisualOffsetFromCenter,
        Node2D markerRoot,
        List<EnemyCenterMarker> markers) : IDisposable
    {
        public NCombatRoom Room { get; } = room;
        public SceneTree Tree { get; } = tree;
        public Vector2 Origin { get; } = origin;
        public Vector2 ViewportSize { get; } = viewportSize;
        public List<SusiesIdeaPhysics.EnemyHitbox> Hitboxes { get; } = hitboxes;

        public void SetAllyShoulderPose(float aimAngleRad)
        {
            if (allyVisuals == null || !GodotObject.IsInstanceValid(allyVisuals)) return;
            allyVisuals.GlobalPosition = Origin + allyVisualOffsetFromCenter;
            allyVisuals.Rotation = savedAllyRot + aimAngleRad;
        }

        public void SetAllyFlightPose(Vector2 centerPos, float rotationRad)
        {
            if (allyVisuals == null || !GodotObject.IsInstanceValid(allyVisuals)) return;
            allyVisuals.GlobalPosition = centerPos + allyVisualOffsetFromCenter;
            allyVisuals.Rotation = savedAllyRot + rotationRad;
        }

        public void UpdateCenterMarkers(float timeSec, bool[]? highlightMask)
        {
            for (int i = 0; i < markers.Count; i++)
                markers[i].Update(timeSec, highlightMask != null && i < highlightMask.Length && highlightMask[i]);
        }

        public async Task AnimateReturnAsync()
        {
            bool hasOwner = ownerVisuals != null && GodotObject.IsInstanceValid(ownerVisuals);
            bool hasAlly = allyVisuals != null && GodotObject.IsInstanceValid(allyVisuals);
            if ((!hasOwner && !hasAlly) || !GodotObject.IsInstanceValid(Room)) return;

            Vector2 startOwnerPos = hasOwner ? ownerVisuals!.Position : Vector2.Zero;
            Vector2 startAllyPos = hasAlly ? allyVisuals!.Position : Vector2.Zero;
            float startAllyRot = hasAlly ? allyVisuals!.Rotation : 0f;
            const float dur = 0.18f;
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < dur && GodotObject.IsInstanceValid(Room))
            {
                float t = Math.Clamp((float)sw.Elapsed.TotalSeconds / dur, 0f, 1f);
                float ease = 1f - (1f - t) * (1f - t);
                if (hasOwner && GodotObject.IsInstanceValid(ownerVisuals!))
                    ownerVisuals!.Position = startOwnerPos.Lerp(savedOwnerPos, ease);
                if (hasAlly && GodotObject.IsInstanceValid(allyVisuals!))
                {
                    allyVisuals!.Position = startAllyPos.Lerp(savedAllyPos, ease);
                    allyVisuals.Rotation = Mathf.Lerp(startAllyRot, savedAllyRot, ease);
                }
                await Room.ToSignal(Tree, SceneTree.SignalName.ProcessFrame);
            }
        }

        public void Dispose()
        {
            if (ownerVisuals != null && GodotObject.IsInstanceValid(ownerVisuals))
            {
                ownerVisuals.Position = savedOwnerPos;
                ownerVisuals.ZIndex = savedOwnerZ;
            }
            if (allyVisuals != null && GodotObject.IsInstanceValid(allyVisuals))
            {
                allyVisuals.Position = savedAllyPos;
                allyVisuals.Rotation = savedAllyRot;
                allyVisuals.ZIndex = savedAllyZ;
            }
            if (GodotObject.IsInstanceValid(markerRoot))
                markerRoot.QueueFree();
        }
    }
}

[HarmonyPatch(typeof(ThornsPower), nameof(ThornsPower.BeforeDamageReceived))]
internal static class SusiesIdeaThornsPatch
{
    private static void Prefix(ref Creature? dealer, CardModel? cardSource)
    {
        if (cardSource is SusiesIdea { ThrownAlly: { } ally })
            dealer = ally;
    }
}

[HarmonyPatch(typeof(AimPower), nameof(AimPower.AfterAttack))]
internal static class SusiesIdeaAimPiercePatch
{
    private static readonly System.Reflection.MethodInfo? GetInternalDataMethod =
        AccessTools.Method(typeof(PowerModel), "GetInternalData")?.MakeGenericMethod(typeof(AimPower).GetNestedType("Data", System.Reflection.BindingFlags.NonPublic)!);
    private static readonly System.Reflection.FieldInfo? CommandToModifyField =
        typeof(AimPower).GetNestedType("Data", System.Reflection.BindingFlags.NonPublic)?.GetField("commandToModify", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    private static readonly System.Reflection.FieldInfo? AmountWhenStartedField =
        typeof(AimPower).GetNestedType("Data", System.Reflection.BindingFlags.NonPublic)?.GetField("amountWhenAttackStarted", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    private static bool Prefix(AimPower __instance, MegaCrit.Sts2.Core.Commands.Builders.AttackCommand command, ref Task __result)
    {
        if (command.ModelSource is SusiesIdea { SuppressAimConsume: true })
        {
            // Clear AimPower's active command slot without consuming Aim so the next pierced hit binds cleanly,
            // and the final hit consumes Aim natively.
            var data = GetInternalDataMethod?.Invoke(__instance, null);
            if (data != null)
            {
                CommandToModifyField?.SetValue(data, null);
                AmountWhenStartedField?.SetValue(data, 0);
            }
            __result = Task.CompletedTask;
            return false;
        }
        return true;
    }
}

internal static class SusiesIdeaSounds
{
    internal const string Grab = "susies_grab.wav";
    internal const string Hit = "susies_hit.wav";
    internal const string Land = "susies_land.wav";
    internal const string Throw = "susies_throw.wav";

    private static readonly Dictionary<string, AudioStreamWav> Streams = [];
    private static readonly HashSet<string> Failed = [];

    internal static void Play(string cue)
    {
        if (TestMode.IsOn || Failed.Contains(cue) || NCombatRoom.Instance is not { } room || !GodotObject.IsInstanceValid(room)) return;
        // Audio is local presentation only: never await it, advance RNG, or interrupt synchronized combat actions.
        try
        {
            string nodeName = "FunnyFriends_" + cue.Replace('.', '_');
            var player = room.GetNodeOrNull<AudioStreamPlayer>(nodeName);
            if (player == null)
            {
                if (!Streams.TryGetValue(cue, out var stream))
                {
                    stream = AudioStreamWav.LoadFromBuffer(Godot.FileAccess.GetFileAsBytes("res://FunnyFriends/susies_idea/audio/" + cue));
                    stream.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
                    Streams.Add(cue, stream);
                }
                player = new AudioStreamPlayer { Name = nodeName, Stream = stream, MaxPolyphony = 8 };
                room.AddChild(player);
                var tree = room.GetTree();
                var audio = player;
                tree.ProcessFrame += UpdateVolume;
                audio.TreeExiting += () => tree.ProcessFrame -= UpdateVolume;
                void UpdateVolume()
                {
                    if (GodotObject.IsInstanceValid(audio)) SetVolume(audio);
                }
            }
            SetVolume(player);
            player.Play();
        }
        catch (Exception error)
        {
            Failed.Add(cue);
            Main.Log.Warn($"SusiesIdea sound unavailable ({cue}): {error.Message}");
        }
    }

    private static void SetVolume(AudioStreamPlayer player)
    {
        var settings = SaveManager.Instance.SettingsSave;
        player.VolumeLinear = settings.VolumeMaster * settings.VolumeSfx;
    }
}

public static class SusiesIdeaPhysics
{
    public const float MinAngleRad = -72f * MathF.PI / 180f;
    public const float MaxAngleRad = 10f * MathF.PI / 180f;
    public const float AngleOscSpeed = 1.35f;
    public const float PowerOscSpeed = 1.65f;
    public const float MinPower = 0.15f;
    public const float MaxPower = 1.0f;

    // Canonical vanilla sprite bounding dimensions (width, height) anchored at the creature's slot base.
    // Hardcoded by monster ID / HP tier so skin mods cannot distort hitboxes or centers while still rendering visually.
    private static readonly Dictionary<string, (float Width, float Height)> CanonicalMonsterSizes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Custom FunnyFriends bosses
        ["FUNNYFRIENDS-PINK"] = (240f, 260f),
        // Small / minion enemies
        ["LOUSE"] = (125f, 115f),
        ["SLIME_S"] = (115f, 105f),
        ["ACID_SLIME_S"] = (115f, 105f),
        ["SPIKE_SLIME_S"] = (115f, 105f),
        ["BYRD"] = (140f, 150f),
        ["NIBBIT"] = (135f, 145f),
        ["CUBEX_CONSTRUCT"] = (145f, 155f),
        // Large elites & bosses
        ["BIG_DUMMY"] = (220f, 240f),
        ["CEREMONIAL_BEAST"] = (280f, 290f),
        ["THE_KIN"] = (240f, 260f),
        ["VANTOM"] = (260f, 280f),
        ["QUEEN"] = (260f, 280f),
        ["KNOWLEDGE_DEMON"] = (270f, 290f),
        ["WATERFALL_GIANT"] = (290f, 310f),
        ["SOUL_FYSH"] = (260f, 250f),
        ["TEST_SUBJECT"] = (260f, 280f)
    };

    public readonly record struct EnemyHitbox(int CombatIndex, float Left, float Top, float Width, float Height)
    {
        public float Right => Left + Width;
        public float Bottom => Top + Height;
        public float CenterX => Left + Width * 0.5f;
        public float CenterY => Top + Height * 0.5f;
        public float HalfW => Width * 0.5f;
        public float HalfH => Height * 0.5f;
    }

    public readonly record struct ThrowHit(int CombatIndex, int BaseDamage, int ImpactTimeMs);

    public readonly record struct ThrowPlan(float AngleRad, float Power01, List<ThrowHit> Hits);

    public readonly record struct Kinematics(float OriginX, float OriginY, float Vx, float Vy, float Gravity)
    {
        public (float X, float Y) PositionAt(float t) => (OriginX + Vx * t, OriginY + Vy * t + 0.5f * Gravity * t * t);
        public (float Vx, float Vy) VelocityAt(float t) => (Vx, Vy + Gravity * t);
    }

    public static EnemyHitbox ResolveCanonicalEnemyHitbox(
        int combatIndex,
        Creature enemy,
        float anchorX,
        float anchorY,
        float nodeScaleX = 1f,
        float nodeScaleY = 1f)
    {
        var (baseW, baseH) = GetCanonicalMonsterDimensions(enemy);
        float sx = Math.Clamp(MathF.Abs(nodeScaleX), 0.65f, 1.5f);
        float sy = Math.Clamp(MathF.Abs(nodeScaleY), 0.65f, 1.5f);
        float w = baseW * sx;
        float h = baseH * sy;
        // NCreature.GlobalPosition is the canonical bottom-center ground anchor.
        return new EnemyHitbox(combatIndex, anchorX - w * 0.5f, anchorY - h, w, h);
    }

    public static (float Width, float Height) GetCanonicalMonsterDimensions(Creature enemy)
    {
        string? entry = enemy.Monster?.Id.Entry;
        if (!string.IsNullOrEmpty(entry) && CanonicalMonsterSizes.TryGetValue(entry, out var known))
            return known;

        // Deterministic canonical tier fallback based on vanilla MaxHp (completely independent of skin mods).
        int maxHp = enemy.MaxHp;
        if (maxHp >= 220) return (255f, 275f);
        if (maxHp >= 110) return (205f, 225f);
        if (maxHp <= 32) return (135f, 140f);
        return (170f, 195f);
    }

    public static float PingPong01(float t)
    {
        float mod = t % 2f;
        if (mod < 0f) mod += 2f;
        return mod <= 1f ? mod : 2f - mod;
    }

    public static Kinematics ComputeKinematics(
        float originX,
        float originY,
        float angleRad,
        float power01,
        IReadOnlyList<EnemyHitbox> hitboxes,
        float viewportWidth)
    {
        float farthestDx = 0f;
        for (int i = 0; i < hitboxes.Count; i++)
            farthestDx = MathF.Max(farthestDx, hitboxes[i].CenterX - originX);

        if (farthestDx <= 100f)
            farthestDx = Math.Clamp(viewportWidth * 0.55f, 450f, 1400f);
        else
            farthestDx = Math.Clamp(farthestDx, 400f, 1800f);

        float gravity = MathF.Max(1400f, farthestDx * 1.9f);
        float maxSpeed = MathF.Sqrt(1.30f * farthestDx * gravity);
        float speed = maxSpeed * (0.25f + 0.75f * Math.Clamp(power01, 0f, 1f));
        return new Kinematics(originX, originY, speed * MathF.Cos(angleRad), speed * MathF.Sin(angleRad), gravity);
    }

    public static ThrowPlan EvaluateThrow(
        float originX,
        float originY,
        float angleRad,
        float power01,
        IReadOnlyList<EnemyHitbox> hitboxes,
        float viewportWidth,
        float viewportHeight,
        int maxBaseDamage)
    {
        var kin = ComputeKinematics(originX, originY, angleRad, power01, hitboxes, viewportWidth);
        var hits = new List<ThrowHit>();
        if (hitboxes.Count == 0 || maxBaseDamage < 0)
            return new ThrowPlan(angleRad, power01, hits);

        const float dt = 0.004f;
        const float maxTime = 3.0f;
        float maxBoundX = MathF.Max(viewportWidth + 200f, hitboxes.Max(h => h.Right) + 200f);
        float maxBoundY = MathF.Max(viewportHeight + 200f, hitboxes.Max(h => h.Bottom) + 200f);

        var tEnter = new float[hitboxes.Count];
        var tExit = new float[hitboxes.Count];
        var hitFlags = new bool[hitboxes.Count];

        var (prevX, prevY) = kin.PositionAt(0f);
        for (float t = dt; t <= maxTime; t += dt)
        {
            var (curX, curY) = kin.PositionAt(t);
            for (int i = 0; i < hitboxes.Count; i++)
            {
                if (TryClipSegmentToRect(prevX, prevY, curX, curY, hitboxes[i], out float segEnter, out float segExit))
                {
                    float e = (t - dt) + segEnter * dt;
                    float x = (t - dt) + segExit * dt;
                    if (!hitFlags[i])
                    {
                        hitFlags[i] = true;
                        tEnter[i] = e;
                        tExit[i] = x;
                    }
                    else
                    {
                        if (e < tEnter[i]) tEnter[i] = e;
                        if (x > tExit[i]) tExit[i] = x;
                    }
                }
            }
            prevX = curX;
            prevY = curY;
            if (curX > maxBoundX || curY > maxBoundY) break;
        }

        for (int i = 0; i < hitboxes.Count; i++)
        {
            if (!hitFlags[i]) continue;
            var box = hitboxes[i];
            float tStar = MinimizeDistanceTime(kin, box.CenterX, box.CenterY, tEnter[i], tExit[i]);
            var (px, py) = kin.PositionAt(tStar);
            int damage = ComputeDamageFromPointInBox(px, py, box, maxBaseDamage);
            hits.Add(new ThrowHit(box.CombatIndex, damage, (int)MathF.Round(tStar * 1000f)));
        }

        hits.Sort((a, b) =>
        {
            int cmp = a.ImpactTimeMs.CompareTo(b.ImpactTimeMs);
            return cmp != 0 ? cmp : a.CombatIndex.CompareTo(b.CombatIndex);
        });
        return new ThrowPlan(angleRad, power01, hits);
    }

    public static int ComputeDamageFromPointInBox(float px, float py, EnemyHitbox box, int maxBaseDamage)
    {
        float dx = MathF.Abs(px - box.CenterX);
        float dy = MathF.Abs(py - box.CenterY);
        float dist = MathF.Sqrt(dx * dx + dy * dy);
        if (dist <= 1e-4f) return maxBaseDamage;

        float ux = dx / dist;
        float uy = dy / dist;
        float edgeX = ux > 1e-6f ? box.HalfW / ux : float.MaxValue;
        float edgeY = uy > 1e-6f ? box.HalfH / uy : float.MaxValue;
        float rEdge = MathF.Min(edgeX, edgeY);
        if (rEdge <= 1e-4f) return 0;

        float ratio = Math.Clamp(dist / rEdge, 0f, 1f);
        return (int)MathF.Round(maxBaseDamage * (1f - ratio));
    }

    public static List<int> Encode(ThrowPlan plan)
    {
        var data = new List<int>(3 + plan.Hits.Count * 3)
        {
            (int)MathF.Round(plan.AngleRad * 1000f),
            (int)MathF.Round(plan.Power01 * 1000f),
            plan.Hits.Count
        };
        foreach (var hit in plan.Hits)
        {
            data.Add(hit.CombatIndex);
            data.Add(hit.BaseDamage);
            data.Add(hit.ImpactTimeMs);
        }
        return data;
    }

    public static ThrowPlan Decode(IReadOnlyList<int> data)
    {
        if (data == null || data.Count < 3)
            return new ThrowPlan(-0.45f, 0.70f, []);

        float angle = data[0] / 1000f;
        float power = data[1] / 1000f;
        int count = Math.Max(0, data[2]);
        var hits = new List<ThrowHit>(count);
        for (int i = 0; i < count && 3 + i * 3 + 2 < data.Count; i++)
        {
            int idx = 3 + i * 3;
            hits.Add(new ThrowHit(data[idx], Math.Max(0, data[idx + 1]), Math.Max(0, data[idx + 2])));
        }
        return new ThrowPlan(angle, power, hits);
    }

    private static float MinimizeDistanceTime(Kinematics kin, float cx, float cy, float lo, float hi)
    {
        if (hi - lo <= 1e-5f) return (lo + hi) * 0.5f;
        const float invPhi = 0.61803398875f;
        float a = lo;
        float b = hi;
        float c = b - (b - a) * invPhi;
        float d = a + (b - a) * invPhi;
        float fc = DistSq(kin, cx, cy, c);
        float fd = DistSq(kin, cx, cy, d);
        for (int iter = 0; iter < 22; iter++)
        {
            if (fc < fd)
            {
                b = d;
                d = c;
                fd = fc;
                c = b - (b - a) * invPhi;
                fc = DistSq(kin, cx, cy, c);
            }
            else
            {
                a = c;
                c = d;
                fc = fd;
                d = a + (b - a) * invPhi;
                fd = DistSq(kin, cx, cy, d);
            }
        }
        return (a + b) * 0.5f;
    }

    private static float DistSq(Kinematics kin, float cx, float cy, float t)
    {
        var (x, y) = kin.PositionAt(t);
        float dx = x - cx;
        float dy = y - cy;
        return dx * dx + dy * dy;
    }

    private static bool TryClipSegmentToRect(
        float x0,
        float y0,
        float x1,
        float y1,
        EnemyHitbox box,
        out float tEnter,
        out float tExit)
    {
        float dx = x1 - x0;
        float dy = y1 - y0;
        tEnter = 0f;
        tExit = 1f;

        if (!ClipAxis(-dx, x0 - box.Left, ref tEnter, ref tExit)) return false;
        if (!ClipAxis(dx, box.Right - x0, ref tEnter, ref tExit)) return false;
        if (!ClipAxis(-dy, y0 - box.Top, ref tEnter, ref tExit)) return false;
        if (!ClipAxis(dy, box.Bottom - y0, ref tEnter, ref tExit)) return false;
        return tEnter <= tExit;
    }

    private static bool ClipAxis(float p, float q, ref float tEnter, ref float tExit)
    {
        if (MathF.Abs(p) < 1e-8f) return q >= 0f;
        float r = q / p;
        if (p < 0f)
        {
            if (r > tExit) return false;
            if (r > tEnter) tEnter = r;
        }
        else
        {
            if (r < tEnter) return false;
            if (r < tExit) tExit = r;
        }
        return true;
    }
}
