using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;

namespace FunnyFriends;

[Pool(typeof(EventRelicPool))]
public sealed class Piggy : PigRelic
{
    protected override string Art => "piggy";
    public override List<(string, string)> Localization => new RelicLoc(
        "猪猪",
        "哼哼！",
        "它用充满着爱意的忠诚之心蹭了蹭你。");
}

public sealed class StrandedPiggy : CustomEventModel
{
    private const string PiggyPortraitPath = "res://FunnyFriends/images/piggy.png";
    private const string PiggyMusicPath = "res://FunnyFriends/audio/piggy.ogg";
    private const string MusicNodeName = "FunnyFriendsPiggyMusic";

    private static readonly float[] PiggyScales = [0.65f, 1.0f, 1.45f, 2.1f];
    private static readonly System.Reflection.FieldInfo? PortraitField =
        AccessTools.Field(typeof(NEventLayout), "_portrait");

    private int _ignoreStage;

    public override ActModel[] Acts => [ModelDb.Act<Underdocks>()];

    public override string CustomInitialPortraitPath => "res://FunnyFriends/images/stranded-piggy.png";

    public override List<(string, string)> Localization => new EventLoc(
        "落难猪猪",
        new EventPageLoc(
            "INITIAL",
            "“哼唧——哼唧哼唧！”\n从一堆电珊瑚群中传来一阵尖锐的哀鸣声。\n看来是一只孤零零的猪猪被珊瑚困住了，正遭受着电击！",
            new EventOptionLoc("SAVE", "拯救猪猪！", "获得[gold]猪猪[/gold]。"),
            new EventOptionLoc("IGNORE", "无视", "获得[gold]999[/gold]金币。")),
        new EventPageLoc(
            "RESCUED",
            "这只猪猪亟待救援！！你无视了危险，一头[jitter]撞进[/jitter]了珊瑚群中！\n在大约一分钟的疯狂撕扯后，你救出了瓦皮，它用充满着爱意的忠诚之心蹭了蹭你。\n你们愿意为彼此献出生命。"),
        new EventPageLoc(
            "IGNORE_1",
            "可是你真的忍心让猪猪去死吗？"),
        new EventPageLoc(
            "IGNORE_2",
            "你转过身刚迈出一步，背后的哼唧声突然停了。\n空气安静得有点吓人。它那双黑豆一样的眼睛正隔着珊瑚死死盯着你的后脑勺。\n你确定这999金币花得安生吗？"),
        new EventPageLoc(
            "IGNORE_3",
            "别装没看见了，你刚才明明回头瞄了一眼。\n不过是999块钱而已，高塔里随便打打就回来了，但错过这只猪猪，你今晚闭上眼全是它可怜巴巴的哼哼声。\n真的不救一下吗？"),
        new EventPageLoc(
            "IGNORE_4",
            "行，算我求你了。\n根本没有什么999金币，那是我骗你的。\n现在乖乖伸出手，把猪猪抱走吧。"));

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        _ignoreStage = 0;
        return [MakeSaveOption("SAVE"), MakeIgnoreOption("IGNORE")];
    }

    private EventOption MakeSaveOption(string optionKey)
    {
        string locBase = $"{Id.Entry}.pages.INITIAL.options.SAVE";
        return new EventOption(
            this,
            RescuePiggy,
            new LocString(LocTable, $"{locBase}.title"),
            new LocString(LocTable, $"{locBase}.description"),
            optionKey,
            HoverTipFactory.FromRelic<Piggy>());
    }

    private EventOption MakeIgnoreOption(string optionKey)
    {
        string locBase = $"{Id.Entry}.pages.INITIAL.options.IGNORE";
        return new EventOption(
            this,
            IgnorePiggy,
            new LocString(LocTable, $"{locBase}.title"),
            new LocString(LocTable, $"{locBase}.description"),
            optionKey,
            []);
    }

    private async Task RescuePiggy()
    {
        if (Owner is not null && LocalContext.IsMe(Owner))
            StopPiggyMusic(resumeNativeMusic: true);
        await RelicCmd.Obtain<Piggy>(Owner!);
        SetEventFinished(PageDescription("RESCUED"));
    }

    private Task IgnorePiggy()
    {
        _ignoreStage++;
        int stageIndex = Math.Clamp(_ignoreStage - 1, 0, PiggyScales.Length - 1);
        ApplyPiggyPresentation(PiggyScales[stageIndex]);

        IReadOnlyList<EventOption> nextOptions = _ignoreStage switch
        {
            1 => [MakeIgnoreOption("IGNORE_1"), MakeSaveOption("SAVE_1")],
            2 => [MakeSaveOption("SAVE_2"), MakeIgnoreOption("IGNORE_2")],
            3 => [MakeIgnoreOption("IGNORE_3"), MakeSaveOption("SAVE_3")],
            _ => [MakeSaveOption("SAVE_FINAL_A"), MakeSaveOption("SAVE_FINAL_B")]
        };

        string pageKey = _ignoreStage switch
        {
            1 => "IGNORE_1",
            2 => "IGNORE_2",
            3 => "IGNORE_3",
            _ => "IGNORE_4"
        };

        SetEventState(PageDescription(pageKey), nextOptions);
        return Task.CompletedTask;
    }

    private void ApplyPiggyPresentation(float scale)
    {
        if (TestMode.IsOn || Owner is null || !LocalContext.IsMe(Owner))
            return;

        try
        {
            StartPiggyMusic();
            if (NEventRoom.Instance is not { } room)
                return;

            Texture2D? tex = ResourceLoader.Exists(PiggyPortraitPath)
                ? ResourceLoader.Load<Texture2D>(PiggyPortraitPath)
                : null;

            if (tex != null)
                room.SetPortrait(tex);

            if (room.Layout is { } layout && PortraitField?.GetValue(layout) is TextureRect portrait)
            {
                portrait.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
                // Anchor zoom pivot onto the midpoint between the piggy's eyes in piggy.png (norm: 0.294, 0.493).
                float side = MathF.Min(portrait.Size.X, portrait.Size.Y);
                float drawX = (portrait.Size.X - side) * 0.5f;
                float drawY = (portrait.Size.Y - side) * 0.5f;
                portrait.PivotOffset = new Vector2(drawX + side * 0.294f, drawY + side * 0.493f);
                var tween = portrait.CreateTween();
                tween.TweenProperty(portrait, "scale", new Vector2(scale, scale), 0.35)
                    .SetTrans(Tween.TransitionType.Back)
                    .SetEase(Tween.EaseType.Out);
            }
        }
        catch (Exception ex)
        {
            Main.Log.Warn($"StrandedPiggy presentation failed: {ex.Message}");
        }
    }

    private static void StartPiggyMusic()
    {
        if (TestMode.IsOn || NEventRoom.Instance is not { } room)
            return;

        if (room.GetNodeOrNull<AudioStreamPlayer>(MusicNodeName) is { } existing)
        {
            if (!existing.Playing)
                existing.Play();
            return;
        }

        try
        {
            // Pause Act FMOD music without calling StopMusic() (which unloads Act FMOD banks and crashes on next room transition).
            PinkPresentation.PauseNativeMusic(NRunMusicController.Instance);
            var bytes = Godot.FileAccess.GetFileAsBytes(PiggyMusicPath);
            if (bytes.Length == 0)
                return;

            var stream = AudioStreamOggVorbis.LoadFromBuffer(bytes);
            stream.Loop = true;
            var settings = SaveManager.Instance.SettingsSave;
            var audio = new AudioStreamPlayer
            {
                Name = MusicNodeName,
                Stream = stream,
                VolumeLinear = settings.VolumeMaster * settings.VolumeBgm * 1.5f
            };
            room.AddChild(audio);

            var tree = room.GetTree();
            void UpdateVolume()
            {
                if (GodotObject.IsInstanceValid(audio))
                    audio.VolumeLinear = settings.VolumeMaster * settings.VolumeBgm * 1.5f;
            }
            tree.ProcessFrame += UpdateVolume;
            audio.TreeExiting += () => tree.ProcessFrame -= UpdateVolume;
            audio.Play();
        }
        catch (Exception ex)
        {
            Main.Log.Warn($"StrandedPiggy music unavailable: {ex.Message}");
        }
    }

    private static void StopPiggyMusic(bool resumeNativeMusic = false)
    {
        if (TestMode.IsOn || NEventRoom.Instance is not { } room)
            return;

        if (room.GetNodeOrNull<AudioStreamPlayer>(MusicNodeName) is not { } audio)
            return;

        audio.Stop();
        room.RemoveChild(audio);
        audio.QueueFree();

        if (resumeNativeMusic && NRunMusicController.Instance is { } music && GodotObject.IsInstanceValid(music))
        {
            music.StopCustomMusic();
            music.UpdateTrack();
        }
    }
}

[HarmonyPatch(typeof(ActModel), nameof(ActModel.GenerateRooms),
    [typeof(Rng), typeof(MegaCrit.Sts2.Core.Unlocks.UnlockState), typeof(bool), typeof(bool)])]
internal static class StrandedPiggyDoubleWeightPatch
{
    private static readonly System.Reflection.FieldInfo? RoomsField =
        AccessTools.Field(typeof(ActModel), "_rooms");
    private static readonly System.Reflection.FieldInfo? EventsField =
        AccessTools.Field(typeof(MegaCrit.Sts2.Core.Rooms.RoomSet), "events");

    private static void Postfix(ActModel __instance, Rng rng)
    {
        if (RoomsField?.GetValue(__instance) is not MegaCrit.Sts2.Core.Rooms.RoomSet roomSet
            || EventsField?.GetValue(roomSet) is not List<EventModel> events)
            return;

        var piggy = ModelDb.Event<StrandedPiggy>();
        if (!events.Contains(piggy))
            return;

        // Double StrandedPiggy's encounter weight in Underdocks via a deterministic side RNG stream
        // (without advancing the Act's UpFront RNG). RoomSet.EnsureNextEventIsValid skips the second
        // copy automatically once StrandedPiggy has been visited.
        var saved = rng.ToSerializable();
        ulong seed = saved.state0 ^ saved.state1 ^ (saved.state2 << 13) ^ (saved.state3 >> 7) ^ (ulong)saved.counter;
        var piggyRng = new Rng(seed, "FunnyFriends.StrandedPiggyWeight");
        int insertIndex = piggyRng.NextInt(events.Count + 1);
        events.Insert(insertIndex, piggy);
    }
}
